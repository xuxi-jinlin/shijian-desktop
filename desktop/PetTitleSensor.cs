using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Choice=System.Collections.Generic.KeyValuePair<string,string>;
using Window=WindowWatcher.Candidate;

// Worker-thread only. A native tab is identified by the original HWND, PID, TID
// and its opaque accessibility ID. Its name is read only for the user's picker.
internal sealed class PetTitleSensor : IDisposable
{
    // A browser share can be requested only by consuming an option from a
    // recent picker. Replaying a saved rule must never reopen a browser.
    private static readonly Dictionary<string,DateTime> pickerKeys=new Dictionary<string,DateTime>();
    private static string Issue(string value)
    {
        lock(pickerKeys){
            DateTime now=DateTime.UtcNow;
            foreach(var old in pickerKeys.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())pickerKeys.Remove(old);
            string key="helper|"+value+Guid.NewGuid().ToString("N");
            pickerKeys[key]=now.AddMinutes(30);
            return key;
        }
    }
    private static bool UseOnce(string value)
    {
        lock(pickerKeys){
            DateTime until;
            return pickerKeys.TryGetValue(value,out until)&&pickerKeys.Remove(value)&&until>DateTime.UtcNow;
        }
    }
    private static string Clean(string value,int length)
    {
        value=(value??"").Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').Trim();
        if(value.Length<=length)return value;
        return value.Substring(0,Char.IsHighSurrogate(value[length-2])?length-2:length-1)+"…";
    }

    internal static List<Choice> ListTargets(string kind)
    {
        if(kind=="music")return Players();
        var list=new List<Choice>();
        if(kind!="tab")return list;
        var helpers=new List<Choice>();
        var seen=new HashSet<string>();
        int number=0;
        foreach(var window in WindowWatcher.Candidates().Where(w=>w.Browser!=null)){
            ++number;
            string key=window.Handle.ToInt64()+"|"+window.Pid+"|"+window.Tid+"|"+window.Browser+"|";
            if(BrowserLink.Supported(window)&&seen.Add(window.Browser))
                helpers.Add(new Choice(Issue(key),
                    window.Browser+" · 保存后在浏览器里选标签页（需共享该标签）"));
            List<BrowserTab> tabs=null;
            for(int attempt=0;attempt<3;attempt++){
                if(attempt>0)Thread.Sleep(200);
                try{tabs=BrowserTabs.Read(window.Handle,true);}
                catch(Exception){continue;}
                if(tabs.Count>0)break;
            }
            if(tabs==null)continue;
            if(!window.Matches())continue;
            foreach(var tab in tabs){
                string title=Clean(tab.Title,160);
                string name=window.Browser+" 窗口 "+number+" · 第 "+tab.Index+" 页";
                list.Add(new Choice("native|"+key+tab.Id,name+(title==""?"":" · "+title)));
            }
        }
        list.AddRange(helpers);
        return list;
    }

    private Window window;
    private string selectedId,previousTarget;
    private BrowserLink helper;
    private int missing,selectedIndex;
    private bool confirmed,done,disposed,attempted;
    private string lastSong;
    private HashSet<string> knownTabs;
    internal string Poll(string kind,string target,out string status)
    {
        status="请重新选择";
        if(disposed||String.IsNullOrEmpty(target))return null;
        if(previousTarget!=kind+"|"+target){
            Release();
            previousTarget=kind+"|"+target;
        }
        if(kind=="music"){
            try{return Music(target,out status);}
            catch(Exception){status="暂时无法读取系统媒体";return null;}
        }
        if(kind!="tab")return null;
        if(done){status="已结束";return null;}
        string[] fields=target.Split('|');
        if(fields.Length!=6||fields[5].Length==0)return null;
        if(window==null){
            long handle;
            uint pid,tid;
            if(!Int64.TryParse(fields[1],out handle)||!UInt32.TryParse(fields[2],out pid)||
                !UInt32.TryParse(fields[3],out tid)||pid==0||tid==0||handle==0)return null;
            window=new Window{Handle=new IntPtr(handle),Pid=pid,Tid=tid,Browser=fields[4]};
            selectedId=fields[5];
        }
        if(fields[0]=="helper")return BrowserPicker(target,out status);
        if(fields[0]!="native")return null;
        bool alive=window.Matches();
        List<BrowserTab> tabs=null;
        if(alive){
            try{tabs=BrowserTabs.Read(window.Handle,false);}
            catch(Exception){/* Browser busy or accessibility provider offline. */}
        }
        return ObserveTab(alive,tabs,out status);
    }

    private string ObserveTab(bool alive,List<BrowserTab> tabs,out string status)
    {
        if(alive){
            if(tabs==null||tabs.Count==0){
                missing=0;status="标签暂不可读，正在重试";return null;
            }
            var found=tabs.FirstOrDefault(t=>t.Id==selectedId);
            if(found!=null){
                confirmed=true;selectedIndex=found.Index;missing=0;
                knownTabs=new HashSet<string>(tabs.Select(t=>t.Id));
                status="正在监视标签页";return null;
            }
            if(confirmed&&!tabs.Any(t=>knownTabs.Contains(t.Id))){
                // A reset of the accessibility provider can replace every ID.
                // Do not interpret that as a definite close of the selected tab.
                missing=0;status="标签标识已改变，请重选";return null;
            }
        }
        if(!confirmed){status="标签已失效，请重选";return null;}
        if(++missing<2){status="正在确认关闭";return null;}
        done=true;status="已关闭";
        return window.Browser+" 第 "+selectedIndex+" 个标签";
    }

    private string BrowserPicker(string target,out string status)
    {
        status="请重新选择浏览器";
        if(helper==null){
            if(attempted||!BrowserLink.Supported(window)||!window.Matches()||!UseOnce(target))return null;
            attempted=true;
            helper=new BrowserLink();
            try{helper.Open(window);}
            catch(Exception){helper.Dispose();helper=null;status="无法打开选择页，请重试";return null;}
        }
        if(helper.Ended){
            done=true;status="共享已结束";return window.Browser+" 所选标签页";
        }
        if(helper.Lost){
            helper.Dispose();helper=null;status="辅助页已断开，请重选";return null;
        }
        status=helper.WaitAsync().IsCompleted?"监视中，请保留辅助页":"请在浏览器里选标签页";
        return null;
    }

    // Request only the metadata exposed in the Windows media controls. No audio
    // capture, title scraping or remote lookups are needed, even for web players.
    private const string Current="media:current",Specific="media:app:";
    private static T Read<T>(IAsyncOperation<T> operation)
    {
        var timer=Stopwatch.StartNew();
        try{
            while(operation.Status==AsyncStatus.Started){
                if(timer.ElapsedMilliseconds>=1800){operation.Cancel();throw new TimeoutException();}
                Thread.Sleep(20);
            }
            if(operation.Status!=AsyncStatus.Completed)throw new InvalidOperationException();
            return operation.GetResults();
        }finally{operation.Close();}
    }
    private static string AppName(string id)
    {
        string app=id.Split('!')[0].Split('_')[0];
        if(app.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))app=app.Substring(0,app.Length-4);
        switch(app.ToLowerInvariant()){
            case "cloudmusic":return "网易云音乐";
            case "qqmusic":return "QQ 音乐";
            case "kugou":return "酷狗音乐";
            case "chrome":return "Chrome";
            case "msedge":return "Edge";
            case "microsoft.zunemusic":return "Windows 媒体播放器";
            case "spotifyab.spotifymusic":return "Spotify";
        }
        return Clean(String.IsNullOrEmpty(app)?id:app,70);
    }
    private static List<Choice> Players()
    {
        var choices=new List<Choice>();
        try{
            var m=Read(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            choices.Add(new Choice(Current,"系统当前播放器"));
            var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var session in m.GetSessions()){
                string id=session.SourceAppUserModelId;
                if(!String.IsNullOrWhiteSpace(id)&&ids.Add(id))choices.Add(new Choice(Specific+id,AppName(id)));
            }
        }catch(Exception){/* Media service unavailable. Leave unavailable choices out. */}
        return choices;
    }

    private string Music(string target,out string status)
    {
        status="请选择播放器";
        if(target!=Current&&!target.StartsWith(Specific,StringComparison.Ordinal))return null;
        var manager=Read(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
        var session=manager.GetCurrentSession();
        string id=target==Current?null:target.Substring(Specific.Length);
        if(id!=null&&(session==null||!String.Equals(id,session.SourceAppUserModelId,StringComparison.OrdinalIgnoreCase))){
            session=null;
            foreach(var player in manager.GetSessions()){
                if(!String.Equals(id,player.SourceAppUserModelId,StringComparison.OrdinalIgnoreCase))continue;
                session=player;
                if(player.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)break;
            }
        }
        if(session==null){status="等待播放器";return null;}
        var info=session.GetPlaybackInfo();
        if(info==null||info.PlaybackStatus!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing){
            status="等待播放";return null;
        }
        var media=Read(session.TryGetMediaPropertiesAsync());
        return ObserveMusic(session.SourceAppUserModelId,media.Title,media.Artist,out status);
    }
    internal string ObserveMusic(string id,string song,string artist,out string status)
    {
        song=Clean(song,110);artist=Clean(artist,46);
        if(String.IsNullOrWhiteSpace(song)){status="等待曲目信息";return null;}
        string detail=artist==""?song:song+" · "+artist;
        status="播放中 · "+Clean(detail,26);
        string key=id+"\n"+detail;
        bool changed=lastSong!=null&&lastSong!=key;
        lastSong=key;
        return changed?detail:null;
    }
    private void Release()
    {
        if(helper!=null){helper.Dispose();helper=null;}
        window=null;knownTabs=null;lastSong=null;
        missing=0;confirmed=done=attempted=false;
    }
    public void Dispose(){disposed=true;Release();}
}
