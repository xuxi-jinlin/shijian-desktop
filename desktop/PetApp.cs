using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

[assembly:System.Reflection.AssemblyTitle("小铃 · 桌面伙伴")]
[assembly:System.Reflection.AssemblyProduct("小铃")]
[assembly:System.Reflection.AssemblyVersion("1.11.0.0")]

internal static class PetApp
{
    private static PetRequest Parse(string[] args)
    {
        if(args.Length==0)return new PetRequest{type="show"};
        if(args.Length==1 && args[0]=="--background")return new PetRequest{type="auto"};
        if(args.Length==1 && args[0]=="--panel")return new PetRequest{type="panel"};
        if(args.Length==1 && args[0]=="--together")return new PetRequest{type="together"};
        if(args.Length%2!=0)return null;
        var q=new PetRequest{type="message",pose="wave",source="本机应用",seconds=6};
        for(int i=0;i<args.Length;i+=2) {
            var v=args[i+1];
            switch(args[i]) {
                case "--from": q.source=PetProtocol.Clean(v,20);break;
                case "--say": q.text=PetProtocol.Clean(v,160);break;
                case "--pose": if(!PetProtocol.ValidPose(v))return null;q.pose=v;break;
                case "--seconds":
                    int sec;if(!Int32.TryParse(v,out sec)||sec<2||sec>30)return null;
                    q.seconds=sec;break;
                default:return null;
            }
        }
        if(String.IsNullOrWhiteSpace(q.source)||String.IsNullOrWhiteSpace(q.text))return null;
        return q;
    }
    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var q=Parse(args);
        if(q==null)return 2;
        bool fresh;
        using(var single=new Mutex(true,PetWire.InstanceName,out fresh)) {
            if(!fresh) {
                if(q.type=="auto")return 0;
                PetReply response=null;
                for(int i=0;i<5 && response==null;i++) {
                    response=PetProtocol.Exchange(q,650);
                    if(response==null)Thread.Sleep(130);
                }
#if !CHECK_PREVIEW
                if(response==null && q.type!="message") MessageBox.Show("另一份小铃正在运行，请从系统托盘打开它。","小铃");
#endif
                return response==null?3:response.ok?0:4;
            }
            try {
                using(var host=new PetHost()) {
                    if(!host.Start(q))return 4;
                    Application.Run(host);
                    return 0;
                }
            } catch(Exception ex) {
#if CHECK_PREVIEW
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pet-failure.log"),ex.ToString());
#else
                if(q.type=="show"||q.type=="panel")MessageBox.Show("小铃无法启动。\n"+ex.Message,"小铃");
#endif
                return 1;
            }
        }
    }
}

internal sealed class PetHost : ApplicationContext
{
    private readonly string folder=AppDomain.CurrentDomain.BaseDirectory;
    private readonly Stopwatch time=Stopwatch.StartNew();
    private readonly Control dispatcher=new Control();
    private readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=160};
    private readonly Queue<PetRequest> queue=new Queue<PetRequest>();
    private readonly PetWindow pet;
    private readonly string data;
    private PetPanel panel;
    private readonly PetLinks links;
    private PetTogether together;
    private ToolStripMenuItem askView,pauseView,stopView,muteView;
    private PetCue ambient;
    private long ambientUntil;
    private PetChat chat;
    private NotifyIcon tray;
    private ToolStripItem toggle;
    private IDisposable server;
    private string session="", command, nickname="小铃", officePose="idle", officeText="", lastSource="";
    private bool linked, enabled, accepts=true, closing, disposed;
    private long heartbeat, noticeEnd;
    private PetRequest current;
    private int zoom=100;
    private bool resting;
    private long nextGesture=36000;
    private int quietIndex;
    private readonly int[] quietPoses={5,6,3,5,3,6};
    private readonly PetPlay play=new PetPlay();
    private string actualPose,actualText;
    private bool Alarm {get {return linked && enabled && officePose=="ring";}}

    internal PetHost()
    {
#if CHECK_PREVIEW
        data=Path.Combine(folder,"test-pet");
#else
        data=Path.Combine(folder,"本地数据");
#endif
        ReadPrefs();
        var handle=dispatcher.Handle;
        links=new PetLinks(data,Enqueue);
        pet=new PetWindow(OpenOffice,()=>ShowPet(false),Quit,()=>ShowPanel(true),()=>{if(linked)command="quit";},()=>ShowPanel(),Interact,Chat);
        pet.SetZoom(zoom);
        SetupTogether();
        pet.FormClosing+=(s,e)=>{if(!closing && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;ShowPet(false);}};
#if !CHECK_PREVIEW
        var menu=new ContextMenuStrip {ShowImageMargin=false};
        menu.Items.Add("小铃之家",null,delegate{ShowPanel();});
        menu.Items.Add("应用连接",null,delegate{ShowPanel(true);});
        menu.Items.Add("一起看屏幕",null,delegate{Together();});
        menu.Items.Add("AI 聊天",null,delegate{Chat();});
        toggle=menu.Items.Add("隐藏桌宠",null,delegate{Toggle();});
        menu.Items.Add("打开时笺",null,delegate{OpenOffice();});
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出小铃",null,delegate{Quit();});
        tray=new NotifyIcon {Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath),Text="小铃 · 桌面伙伴",ContextMenuStrip=menu,Visible=true};
        tray.DoubleClick+=delegate{ShowPanel();};
#else
        toggle=null;
        tray=null;
#endif
        clock.Tick+=delegate{
            if(linked && time.ElapsedMilliseconds-heartbeat>5500)Unlink();
            if(current!=null && time.ElapsedMilliseconds>=noticeEnd){current=null;Render();}
            if(ambient!=null&&time.ElapsedMilliseconds>=ambientUntil){ambient=null;Render();}
            if(play.Expired){play.Stop();Render();}
            if(time.ElapsedMilliseconds>=nextGesture)IdleGesture();
        };
    }
    private void IdleGesture()
    {
        // Only change the drawing. A quiet moment never posts a notification or starts audio.
        if(pet.QuietFrame==0 && pet.Visible && actualPose=="idle" && current==null) {
            pet.QuietFrame=quietPoses[quietIndex++%quietPoses.Length];
            nextGesture=time.ElapsedMilliseconds+4300;
        } else {
            pet.QuietFrame=0;
            nextGesture=time.ElapsedMilliseconds+47000;
        }
        UpdateScene();
    }
    private void ReadPrefs()
    {
        try {
            var pref=File.ReadAllLines(Path.Combine(data,"xiaoling.settings"));
            if(pref.Length>=1)accepts=pref[0]!="off";
            if(pref.Length>1&&!String.IsNullOrWhiteSpace(pref[1]))nickname=PetProtocol.Clean(pref[1],12);
            int value;
            if(pref.Length>2&&Int32.TryParse(pref[2],out value)&&value>=70&&value<=160)zoom=value;
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private void WritePrefs()
    {
        try{
            Directory.CreateDirectory(data);
            File.WriteAllLines(Path.Combine(data,"xiaoling.settings"),new[]{accepts?"on":"off",nickname,zoom.ToString()});
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal bool Start(PetRequest q)
    {
        if(q.type=="message" && !accepts)return false;
        ShowPet(true);
        if(q.type=="message")Enqueue(q);
        server=PetWire.Listen((office,raw)=>{
            var request=PetProtocol.Decode<PetRequest>(raw);
            if(request==null || closing)return "{}";
            return (string)dispatcher.Invoke(new Func<string>(()=>Handle(office,request)));
        });
        clock.Start();
        links.Start();
        if(q.type=="panel"||q.type=="show")ShowPanel(q.type=="panel");
        if(q.type=="together")Together();
        return true;
    }
    private void ShowPet(bool value)
    {
        if(value!=pet.Visible) {
            if(value) pet.Show();
            else {if(together!=null&&together.Active)together.TogglePause();ambient=null;pet.Hide();queue.Clear();current=null;play.Stop();}
        }
        UpdateStatus();
        Render();
    }
    private void Toggle(){ ShowPet(!pet.Visible); }
    private void Allow(bool value)
    {
        accepts=value;
        if(!value){
            int count=queue.Count;
            for(int i=0;i<count;i++){var item=queue.Dequeue();if(item.type!="message")queue.Enqueue(item);}
            if(current!=null&&current.type=="message")current=null;
            Render();
        }
        WritePrefs();UpdateStatus();
    }
    private void UpdateStatus()
    {
        if(toggle!=null)toggle.Text=pet.Visible?"隐藏桌宠":"显示桌宠";
        pet.SetLinked(linked);
        if(panel!=null&&!panel.IsDisposed)panel.RefreshStatus(nickname,linked,pet.Visible,accepts,lastSource,zoom,resting);
        if(tray!=null)tray.Text="小铃 · "+(linked?"时笺已连接":"独立运行");
    }
    private void UpdateScene()
    {
        if(panel==null || panel.IsDisposed)return;
        string pose=pet.Visible?actualPose:"idle";
        bool active=Alarm||current!=null||play.Active||ambient!=null;
        string line=pet.Visible && (active || (linked&&enabled&&!resting&&officeText!="我来帮你看时间～"))?actualText:"";
        panel.ShowPose(pose,line,Alarm,pet.Visible&&pose=="idle"&&!active?pet.QuietFrame:0);
    }
    private void Interact(string pose)
    {
        if(!pet.Visible)ShowPet(true);
        if(Alarm||current!=null||queue.Count!=0){UpdateScene();return;}
        ambient=null;
        if(pose=="rest"){
            if(!resting&&together!=null&&together.Active)together.TogglePause();
            play.Stop();resting=!resting;UpdateStatus();Render();return;
        }
        if(resting){resting=false;UpdateStatus();}
        if(play.Start(pose))Render();
    }
    private void SetZoom(int percent)
    {
        int next=Math.Min(160,Math.Max(70,percent));
        if(next==zoom)return;
        zoom=next;pet.SetZoom(zoom);WritePrefs();UpdateStatus();
    }
    private void Recenter(){ShowPet(true);pet.Recenter();}
    private void ShowPanel(bool connections=false)
    {
        if(panel==null||panel.IsDisposed) {
            panel=new PetPanel(OpenOffice,Toggle,()=>{
                ShowPet(true);
                Enqueue(new PetRequest{type="demo",source="小铃",pose="wave",text="消息收到啦！",seconds=5});
            },Allow,Interact,SetZoom,Recenter,links,Chat,Together);
#if CHECK_PREVIEW
            panel.Opacity=0;panel.ShowInTaskbar=false;
#endif
        }
        UpdateStatus();
        panel.SelectPage(connections);
        UpdateScene();
        panel.Show();
        if(panel.WindowState==FormWindowState.Minimized)panel.WindowState=FormWindowState.Normal;
#if !CHECK_PREVIEW
        panel.Activate();
#endif
    }
    private void SetupTogether(){
        var actions=pet.ContextMenuStrip.Items;
        actions.Insert(2,new ToolStripMenuItem("一起看屏幕",null,delegate{Together();}));
        askView=new ToolStripMenuItem("说说这一幕",null,delegate{if(together!=null)together.Ask();});
        pauseView=new ToolStripMenuItem("暂停陪伴",null,delegate{if(together!=null)together.TogglePause();});
        stopView=new ToolStripMenuItem("停止共享",null,delegate{if(together!=null)together.Stop();});
        actions.Insert(3,askView);actions.Insert(4,pauseView);actions.Insert(5,stopView);
        var tell=new ToolStripMenuItem("我想告诉你");
        string[] lines={"这局赢啦！","这局有点难","这段太好笑了","刚才吓我一跳","陪我休息一下"};
        var reactions=new[]{
            new[]{"star","赢啦！击掌！这颗星星你收好～","好耶！今天的高光时刻，记你一功。"},
            new[]{"tea","先松一松手腕，我陪你缓缓。","这局难打也没关系，我一直给你加油。"},
            new[]{"music","等一下，我的笑声还没追上来！","你一笑，我也跟着晃起来了～"},
            new[]{"pat","往我这边靠靠，咱们一起深呼吸。","我把小角借你抓一下。缓过来了吗？"},
            new[]{"tea","好呀，肩膀放松，慢慢喝口水。","我来陪你发会儿呆。"}
        };
        for(int i=0;i<lines.Length;i++){
            var words=reactions[i];string told=lines[i];int turn=0;
            tell.DropDownItems.Add(lines[i],null,delegate{
                if(together!=null&&together.Tell(told))return;
                ReactToScreen(new PetCue(words[0],words[1+turn++%2]));
            });
        }
        actions.Insert(6,tell);
        muteView=new ToolStripMenuItem("关闭麦克风",null,delegate{if(together!=null)together.MuteMic();});
        muteView.Visible=false;actions.Insert(6,muteView);
        askView.Visible=pauseView.Visible=stopView.Visible=false;
    }
    private void Together(){
        if(together==null||together.IsDisposed){
            together=new PetTogether(nickname,ReactToScreen,ScreenStatus,()=>closing||Alarm||current!=null||queue.Count!=0);
            together.FormClosed+=delegate{together=null;ScreenStatus();};
        }
        together.Show();together.WindowState=FormWindowState.Normal;together.Activate();
    }
    private void ScreenStatus(){
        if(closing)return;
        bool active=together!=null&&together.Active;
        bool paused=together!=null&&together.Paused;
        askView.Visible=active;pauseView.Visible=stopView.Visible=active||paused;
        pauseView.Text=paused?"继续陪伴":"暂停陪伴";
        muteView.Visible=active&&together.MicEnabled;
        pet.Sharing(active,paused,active?together.Badge:"");
        if(active){
            resting=false;
            if(!pet.Visible)ShowPet(true);
        }else ambient=null;
        UpdateStatus();Render();
    }
    private void ReactToScreen(PetCue cue){
        if(closing||Alarm||current!=null||queue.Count!=0)return;
        if(!pet.Visible)ShowPet(true);
        if(resting){resting=false;UpdateStatus();}
        play.Stop();ambient=cue;ambientUntil=time.ElapsedMilliseconds+7800;Render();
    }
    private void Chat()
    {
        if(chat==null||chat.IsDisposed)chat=new PetChat(links,nickname);
        chat.Show();chat.WindowState=FormWindowState.Normal;chat.Activate();
    }
    private void OpenOffice()
    {
        if(linked){command="open";return;}
#if !CHECK_PREVIEW
        string app=Path.Combine(folder,"时笺.exe");
        if(File.Exists(app)){
            try {using(var p=Process.Start(new ProcessStartInfo(app){WorkingDirectory=folder,UseShellExecute=false})){}return;}
            catch(System.ComponentModel.Win32Exception){}
        }
        ShowPanel();
#endif
    }
    private void Unlink()
    {
        linked=enabled=false;session="";command=null;officePose="idle";officeText="";
        UpdateStatus();Render();
    }
    private bool Enqueue(PetRequest q)
    {
        if(q.type=="message" && !accepts)return false;
        q.text=PetProtocol.Clean(q.text,160);q.source=PetProtocol.Clean(q.source,20);
        if(q.text.Length==0||q.source.Length==0||Array.IndexOf(PetArt.Poses,q.pose)<0||q.seconds<2||q.seconds>30)return false;
        if(queue.Count>=12)return false;
        if(q.type=="message")lastSource=q.source;
        if(!pet.Visible)ShowPet(true);
        queue.Enqueue(q);
        Render();UpdateStatus();
        return true;
    }
    private void Render()
    {
        if(!pet.Visible){UpdateScene();return;}
        int duration=0;
        if(Alarm || current!=null || queue.Count!=0){play.Stop();ambient=null;}
        if(together!=null&&together.Active)together.Notice(Alarm||current!=null||queue.Count!=0);
        if(Alarm) {
            if(current!=null) { if(queue.Count<12)queue.Enqueue(current);current=null; }
            actualPose="ring";actualText=officeText;
        } else {
            if(current!=null){UpdateScene();return;}
            if(queue.Count!=0) {
                current=queue.Dequeue();
                duration=current.seconds*1000;
                noticeEnd=time.ElapsedMilliseconds+duration;
                actualPose=current.pose;actualText=current.source+" · "+current.text;
            } else if(ambient!=null) {
                actualPose=ambient.Pose;actualText=ambient.Text;duration=(int)Math.Max(1,ambientUntil-time.ElapsedMilliseconds);
            } else if(play.Active) {
                actualPose=play.Pose;actualText=play.Line;
            } else {
                actualPose=resting?"sleep":linked&&enabled?officePose:"idle";
                actualText=resting?"我眯一会儿，提醒照常哦。":linked&&enabled?officeText:"我在这里陪你～";
            }
        }
        if(actualPose!="idle" || current!=null) {
            pet.QuietFrame=0;
            nextGesture=time.ElapsedMilliseconds+47000;
        }
        pet.SetMood(actualPose,actualText,duration);
        UpdateScene();
    }
#if CHECK_PREVIEW
    internal PetReply InjectForCheck(PetRequest request)
    {
        if(request.type=="rule"){
            ShowPet(true);
            if(!Enqueue(request))throw new InvalidOperationException("Test notification rejected");
            request=new PetRequest{type="probe"};
        }
        return PetProtocol.Decode<PetReply>(Handle(true,request));
    }
    private void Capture(Form target,string output)
    {
        using(var image=new Bitmap(target.Width,target.Height)){
            target.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));
            var start=target.PointToScreen(Point.Empty);
            using(var client=image.Clone(new Rectangle(start.X-target.Left,start.Y-target.Top,target.ClientSize.Width,target.ClientSize.Height),image.PixelFormat))
                client.Save(Path.Combine(folder,output+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
#endif
    private string Handle(bool office,PetRequest q)
    {
        var response=new PetReply();
        if(closing)return PetProtocol.Encode(response);
        if(office && q.type=="sync" && !String.IsNullOrEmpty(q.session)) {
            bool changed=!linked||session!=q.session;
            if(changed)command=null;
            session=q.session;linked=true;heartbeat=time.ElapsedMilliseconds;
            enabled=q.enabled;
            var name=PetProtocol.Clean(q.nickname,12);
            if(enabled && name!="" && name!=nickname){nickname=name;WritePrefs();changed=true;}
            officePose=PetProtocol.ValidPose(q.pose)?q.pose:"idle";
            officeText=PetProtocol.Clean(q.text,210);
            if(q.visible.HasValue)ShowPet(q.visible.Value);
            if(changed)UpdateStatus();
            if(q.panel)ShowPanel(true);
            Render();
            response.action=command;
            command=null;
            response.ok=true;
        } else if(office && q.type=="detach" && session==q.session) {
            Unlink();response.ok=true;
        } else if(!office) {
            switch(q.type) {
                case "show": ShowPet(true);ShowPanel();response.ok=true;break;
                case "panel": ShowPanel(true);response.ok=true;break;
                case "together": Together();response.ok=true;break;
                case "message":response.ok=Enqueue(q);break;
            }
        }
#if CHECK_PREVIEW
        if(office && q.type=="probe")response.ok=true;
        if(office && q.type=="testLinks"){
            ShowPanel(true);
            string input=Path.Combine(data,"downloads");
            Directory.CreateDirectory(input);
            foreach(var old in new List<PetRule>(links.Items))links.Delete(old);
            using(var editor=new PetEditor(links,"file",null){Opacity=0,ShowInTaskbar=false}){
                editor.Show();editor.TestFolder(input);
                Capture(editor,"pet-editor");editor.TestSave();
            }
            if(links.Items.Count!=1)throw new Exception("Editor did not create a rule");
            panel.TestSection(2);panel.TestRow(2);
            if(links.Items[0].Enabled)throw new Exception("Pause rule failed");
            using(var restored=new PetLinks(data,Enqueue)){
                if(restored.Items.Count!=1||restored.Items[0].Enabled)throw new Exception("Persist rule failed");
            }
            panel.TestRow(2);
            Capture(panel,"pet-saved");panel.TestSection(3);Capture(panel,"pet-advanced");
            using(var local=new PetChat(links,"小铃"){Opacity=0,ShowInTaskbar=false}){
                local.Show();Capture(local,"pet-chat");local.Close();
            }
            using(var editor=new PetEditor(links,"break",null){Opacity=0,ShowInTaskbar=false}){
                editor.Show();Capture(editor,"pet-break");editor.Close();
            }
            response.ok=links.Items[0].Enabled;
            panel.Close();
        }
        if(office && q.type=="testListening"){
            response.ok=links.Items.Count==1&&links.Items[0].Status=="监视中";
        }
        if(office && q.type=="testRemove"){
            response.ok=links.Items.Count==1 && links.Delete(links.Items[0])==null && links.Items.Count==0;
        }
        if(office && (q.type=="snapshot"||q.type=="snapshotApps"||q.type=="testPlay")) {
            bool action=q.type=="testPlay";
            ShowPanel(q.type=="snapshotApps");
            if(action)panel.TryGesture(q.seconds);
            string suffix=action?"-"+q.seconds:q.type=="snapshotApps"?"-apps":"";
            if(pet.Visible)using(var image=pet.Snapshot())image.Save(Path.Combine(folder,"companion"+suffix+".png"),System.Drawing.Imaging.ImageFormat.Png);
            Capture(panel,"pet-panel"+suffix);
            panel.Close();response.ok=true;
        }
        if(office && q.type=="testZoom"){SetZoom(q.seconds);response.ok=true;}
        if(office && q.type=="testRecenter"){Recenter();response.ok=true;}
        if(office && q.type=="testPat"){Interact("pat");response.ok=true;}
        if(office && q.type=="testMusic"){Interact("music");response.ok=true;}
        if(office && q.type=="testRest"){Interact("rest");response.ok=true;}
        if(office && q.type=="testAllow") {Allow(q.enabled);response.ok=true;}
        if(office && q.type=="testToggle"){Toggle();response.ok=true;}
        if(office && q.type=="testReveal"){OpenOffice();response.ok=true;}
        if(office && q.type=="testExit") {
            var end=new System.Windows.Forms.Timer{Interval=250};
            end.Tick+=delegate{end.Stop();end.Dispose();Quit();};end.Start();response.ok=true;
        }
        response.pose=actualPose;response.text=actualText;response.rendered=pet.TopMost&&pet.LastPresentSucceeded;
        response.process=Process.GetCurrentProcess().Id;response.connected=linked;response.accepts=accepts;
#endif
        response.visible=pet.Visible;
        response.x=pet.Left;response.y=pet.Top;response.width=pet.Width;response.height=pet.Height;
        return PetProtocol.Encode(response);
    }
    private void Quit(){if(!closing){closing=true;ExitThread();}}
    protected override void Dispose(bool disposing)
    {
        // Application.Run and the enclosing using block can both dispose the host.
        if(disposing && !disposed) {
            disposed=closing=true;
            clock.Dispose();
            if(server!=null)server.Dispose();
            if(tray!=null){tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Icon.Dispose();tray.Dispose();}
            if(panel!=null&&!panel.IsDisposed)panel.Dispose();
            if(chat!=null&&!chat.IsDisposed)chat.Dispose();
            if(together!=null&&!together.IsDisposed)together.Dispose();
            links.Dispose();
            play.Dispose();pet.Dispose();dispatcher.Dispose();
        }
        base.Dispose(disposing);
    }
}
