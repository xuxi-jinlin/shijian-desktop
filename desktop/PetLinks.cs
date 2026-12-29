using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class PetRule
{
    public string Id {get;set;}
    public string Kind {get;set;}
    public string Target {get;set;}
    public string Name {get;set;}
    public string Template {get;set;}
    public string Pose {get;set;}
    public int Seconds {get;set;}
    public bool Enabled {get;set;}
    internal string Status="",Last="",LastText="";
    internal bool Done;

    internal static readonly string[] Kinds={"exit","start","file","tab","music","flash","battery","break"};
    internal static readonly string[] Names={"程序退出","程序启动","新文件完成","标签页关闭","切换歌曲","任务栏闪烁","电量不足","连续使用"};
    internal static readonly string[] Samples={"已经退出啦，起来走走吧！","已启动，记得安排时间哦。","文件已就绪 · {详情}","网页关掉啦，接下来做什么？","正在播放 · {详情}","有新动静，去看一下吧。","电量只剩 {详情}，快充电吧。","已连续使用 {详情}，休息一下吧。"};
    internal static string DefaultText(string kind){return Samples[Array.IndexOf(Kinds,kind)];}
    internal static string ActionName(string kind){return Names[Array.IndexOf(Kinds,kind)];}
    internal static string DefaultPose(string kind){return kind=="music"?"music":kind=="break"?"tea":kind=="battery"?"ring":kind=="file"?"star":"wave";}
    internal PetRule Copy(){return (PetRule)MemberwiseClone();}
    internal string Source {
        get {
            switch(Kind){
                case "file":return "文件";
                case "tab":return "浏览器";
                case "music":return "音乐";
                case "battery":case "break":return "电脑";
                default:return PetProtocol.Clean(Name,12);
            }
        }
    }
    internal string Summary {get{return ActionName(Kind)+"  ·  "+Name;}}
    internal PetRequest Notice(string detail,bool preview){
        var result=new PetRequest{type=preview?"demo":"rule",source=Source,pose=Pose,seconds=Seconds,
            text=PetProtocol.Clean(Template.Replace("{详情}",detail??""),160)};
        return result;
    }
    internal bool Valid(){
        if(Array.IndexOf(Kinds,Kind)<0||Array.IndexOf(PetArt.Poses,Pose)<0||String.IsNullOrWhiteSpace(Id)||
           String.IsNullOrWhiteSpace(Target)||String.IsNullOrWhiteSpace(Name)||String.IsNullOrWhiteSpace(Template)||
           Target.Length>4096||Template.Length>120||Name.Length>512||Seconds<2||Seconds>30)return false;
        int n;
        if(Kind=="battery")return int.TryParse(Target,out n)&&n>=1&&n<=99;
        if(Kind=="break")return int.TryParse(Target,out n)&&n>=1&&n<=360;
        if(Kind=="tab"||Kind=="music")return true;
        if(Target.Length<3||!Char.IsLetter(Target[0])||Target[1]!=':'||Target[2]!='\\')return false;
        return Kind=="file"||Target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
    }
}

// Rules are owned by the UI thread. Each active sensor has one worker at most.
// Editing or removing a rule detaches its old worker before a new result can arrive.
internal sealed class PetLinks : IDisposable
{
    private sealed class Slot : IDisposable
    {
        internal readonly PetRule Rule;
        internal bool Busy,Retired;
        private readonly PetAppSensor app;
        private readonly PetTitleSensor title;
        private readonly PetSystemSensor system;
        internal Slot(PetRule rule){
            Rule=rule;
            switch(rule.Kind){
                case "tab":case "music":title=new PetTitleSensor();break;
                case "flash":case "break":case "battery":system=new PetSystemSensor();break;
                default:app=new PetAppSensor();break;
            }
        }
        internal string Poll(out string status){
            if(title!=null)return title.Poll(Rule.Kind,Rule.Target,out status);
            if(system!=null)return system.Poll(Rule.Kind,Rule.Target,out status);
            return app.Poll(Rule.Kind,Rule.Target,out status);
        }
        public void Dispose(){
            Retired=true;
            if(Busy)return;
            if(title!=null)title.Dispose();
            if(system!=null)system.Dispose();
            if(app!=null)app.Dispose();
        }
    }
    private readonly List<PetRule> items=new List<PetRule>();
    private readonly Dictionary<string,Slot> active=new Dictionary<string,Slot>();
    private readonly Timer timer=new Timer{Interval=1500};
    private readonly string file;
    private readonly Func<PetRequest,bool> notify;
    private bool closed;
    private PetFlashListener listener;
    internal event Action Changed;
    internal IList<PetRule> Items {get{return items.AsReadOnly();}}
    internal string LoadError {get;private set;}
    internal PetLinks(string data,Func<PetRequest,bool> send){
        file=Path.Combine(data,"pet-links.json");notify=send;
        if(File.Exists(file))try{
            var stored=new JavaScriptSerializer().Deserialize<List<PetRule>>(File.ReadAllText(file));
            if(stored==null||stored.Any(x=>x==null||!x.Valid())||stored.Select(x=>x.Id).Distinct().Count()!=stored.Count)
                throw new InvalidDataException();
            items.AddRange(stored.Where(x=>x.Kind!="tab"));
        }catch(Exception){LoadError="联动文件读取失败，已保留原文件。";}
        timer.Tick+=delegate{foreach(var s in active.Values.ToArray())Check(s);};
    }
    internal void Start(){
        foreach(var item in items)Attach(item);
    }
    private void Attach(PetRule item){
        Slot old;
        if(active.TryGetValue(item.Id,out old)){active.Remove(item.Id);old.Dispose();}
        if(item.Enabled){
#if !CHECK_PREVIEW
            if((item.Kind=="flash"||item.Kind=="break")&&listener==null)listener=new PetFlashListener();
#endif
            item.Status="正在连接";
            var slot=new Slot(item);
            active.Add(item.Id,slot);Check(slot);
        } else item.Status=item.Done?"已完成，重新选择标签页可再用":"已暂停";
        timer.Enabled=active.Count!=0;
        if(listener!=null&&!active.Values.Any(s=>s.Rule.Kind=="flash"||s.Rule.Kind=="break")){listener.Dispose();listener=null;}
    }
    private async void Check(Slot slot){
        if(closed||slot.Retired||slot.Busy)return;
        slot.Busy=true;
        string status=null,detail=null;
        try {detail=await Task.Run(()=>slot.Poll(out status));}
        catch(Exception){status="暂时读不到，正在重试";}
        finally {slot.Busy=false;if(slot.Retired)slot.Dispose();}
        if(closed||slot.Retired)return;
        var item=slot.Rule;
        status=PetProtocol.Clean(status,42);
        if(detail==null && status==item.Status)return;
        item.Status=status;
        if(detail!=null){
            var notice=item.Notice(detail,false);
            item.LastText=notice.text;
            bool sent=notify(notice);
            item.Last=DateTime.Now.ToString("HH:mm:ss")+(sent?" 已触发":" 队列已满");
            if(item.Kind=="tab"){item.Enabled=false;item.Done=true;Attach(item);}
        }
        Raise();
    }
    private void Raise(){if(Changed!=null)Changed();}
    private void Persist(List<PetRule> next){
        if(LoadError!=null)throw new IOException(LoadError);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp=file+".next";
        File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(next.Where(r=>r.Kind!="tab").ToList()));
        if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
    }
    internal string Save(PetRule rule){
        if(!rule.Valid())return "请检查所选目标、提醒文字和时长。";
        if(items.Any(x=>x.Id!=rule.Id&&x.Kind==rule.Kind&&String.Equals(x.Target,rule.Target,StringComparison.OrdinalIgnoreCase)))
            return "已添加相同的联动，请在「我的联动」里修改。";
        var next=new List<PetRule>(items);
        int i=next.FindIndex(x=>x.Id==rule.Id);
        if(i<0)next.Insert(0,rule);else next[i]=rule;
        if(rule.Kind!="tab")try{Persist(next);}catch(Exception){return LoadError??"保存失败，请检查本地数据文件夹的写入权限。";}
        items.Clear();items.AddRange(next);
        Attach(rule);Raise();return null;
    }
    internal string Delete(PetRule rule){
        var next=items.Where(x=>x.Id!=rule.Id).ToList();
        if(rule.Kind!="tab")try{Persist(next);}catch(Exception){return "未能更新联动文件，原规则仍保留。";}
        items.Clear();items.AddRange(next);
        Slot s;
        if(active.TryGetValue(rule.Id,out s)){active.Remove(rule.Id);s.Dispose();}
        timer.Enabled=active.Count>0;
        if(listener!=null&&!active.Values.Any(x=>x.Rule.Kind=="flash"||x.Rule.Kind=="break")){listener.Dispose();listener=null;}
        Raise();return null;
    }
    internal bool Preview(PetRule rule){
        string example=rule.Kind=="file"?"方案.pdf":rule.Kind=="music"?"星光小夜曲":
            rule.Kind=="battery"?rule.Target+"%":rule.Kind=="break"?rule.Target+" 分钟":rule.Name;
        return notify(rule.Notice(example,true));
    }
    internal bool Speak(string name,string line){
        return notify(new PetRequest{type="demo",pose="wave",source=name,text=PetProtocol.Clean(line,160),seconds=9});
    }
    public void Dispose(){
        closed=true;timer.Dispose();
        foreach(var s in active.Values)s.Dispose();
        active.Clear();if(listener!=null)listener.Dispose();
    }
}
