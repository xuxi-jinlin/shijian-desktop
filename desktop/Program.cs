using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("时笺 · 办公提醒")]
[assembly: AssemblyProduct("时笺")]
[assembly: AssemblyVersion("1.2.1.0")]

internal static class Program
{
    [STAThread]
    private static void Main()
    {
#if CHECK_PREVIEW
        string trace=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"trace.log");
        File.WriteAllText(trace,"Start\n");
        Application.ThreadException+=(s,a)=>{File.AppendAllText(trace,a.Exception.ToString());Application.Exit();};
        AppDomain.CurrentDomain.UnhandledException+=(s,a)=>File.AppendAllText(trace,a.ExceptionObject.ToString());
#endif
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool fresh;
#if CHECK_PREVIEW
        string name = @"Local\ShijianCheckV1";
#else
        string name = @"Local\ShijianDesktopV1";
#endif
        using (var activate = new EventWaitHandle(false, EventResetMode.AutoReset, name+"Activate"))
        using (var instance = new Mutex(true, name, out fresh))
        {
            if (!fresh)
            {
#if CHECK_PREVIEW
                File.AppendAllText(trace,"second instance");return;
#else
                activate.Set();
                return;
#endif
            }
            using (var window = new OfficeWindow(activate)) Application.Run(window);
        }
    }
}

internal class Reminder
{
    public string id { get; set; }
    public string title { get; set; }
    public long dueAt { get; set; }
    public string detail { get; set; }
    public bool plan { get; set; }
    public string phase { get; set; }
    public long endAt { get; set; }
    public bool allowSnooze { get; set; }
    public bool Ended(long now) { return endAt > 0 && endAt <= now; }
    public string PhaseAt(long now) { return phase=="end" || Ended(now) ? "结束" : phase=="start" ? "开始" : "提醒"; }
    public string Key { get { return id + "_" + dueAt; } }
}
internal class PageMessage
{
    public string type { get; set; }
    public bool desktop { get; set; }
    public bool sound { get; set; }
    public Reminder[] items { get; set; }
    public string token { get; set; }
    public string content { get; set; }
    public bool floating { get; set; }
    public string petName { get; set; }
    public string pose { get; set; }
    public string say { get; set; }
}

internal sealed partial class OfficeWindow : Form
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    private const string Home = "https://shijian.example/index.html";
    private readonly string folder = AppDomain.CurrentDomain.BaseDirectory;
    private readonly WebView2 view = new WebView2();
    private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 16777216 };
    private readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 200 };
    private readonly SoundPlayer melody = new SoundPlayer(Assembly.GetExecutingAssembly().GetManifestResourceStream("alert.wav"));
    private readonly SoundPlayer sample = new SoundPlayer(Assembly.GetExecutingAssembly().GetManifestResourceStream("sample.wav"));
    private SoundPlayer spokenAlert;
    private readonly FollowUpAlert followUp=new FollowUpAlert();
    private List<Reminder> tasks = new List<Reminder>();
    private readonly WindowWatcher watcher = new WindowWatcher();
    private NotifyIcon tray=null;
    private ToolStripMenuItem trayPet=null;
    private readonly PetClient pet;
    private string watchToken, petName, pose, say;
    private bool ready, quitting;
    private bool desktop, sound;
    private ReminderCard card;
    private string activeKey;
    private bool stopping;

    internal OfficeWindow(EventWaitHandle activate)
    {
        Text = "时笺 · 办公提醒";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Color.FromArgb(245,247,246);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        using (Graphics g = CreateGraphics())
        {
            float scale = g.DpiX / 96;
            MinimumSize = new Size(Math.Min((int)(410*scale),work.Width), Math.Min((int)(475*scale),work.Height));
            Size = new Size(Math.Min((int)(1100*scale), work.Width-30), Math.Min((int)(825*scale), work.Height-24));
        }
        view.DefaultBackgroundColor = BackColor;
        view.Dock = DockStyle.Fill;
        Controls.Add(view);
        pet=new PetClient(Reveal,Quit,SetFloating,text=>Post(new {type="info",message=text}));
        clock.Tick += delegate { if(activate.WaitOne(0)) Reveal(); Advance(); };
        Activated += delegate { if(ready) Post(new {type="wake"}); };
#if CHECK_PREVIEW
        ShowInTaskbar=false;
        Opacity=0;
        File.AppendAllText(Path.Combine(folder,"trace.log"),"Form created\n");
#else
        var menu = new ContextMenuStrip { ShowImageMargin=false };
        menu.Items.Add("打开时笺",null,delegate { Reveal(); });
        trayPet=new ToolStripMenuItem("显示桌宠",null,delegate { SetFloating(!pet.Wanted); });
        menu.Items.Add(trayPet);
        menu.Items.Add("小铃 · 应用连接",null,delegate { pet.ShowPanel(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出时笺",null,delegate { Quit(); });
        tray = new NotifyIcon { Text="时笺 · 办公提醒", Icon=Icon, ContextMenuStrip=menu, Visible=true };
        tray.DoubleClick += delegate { Reveal(); };
#endif
    }

    private void Reveal()
    {
        if (stopping) return;
        if (!Visible) Show();
        if (WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal;
        Activate();
        view.Focus();
        HideCard();
        if (ready) Post(new {type="wake"});
    }
    private void Quit() { quitting=true; Close(); }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (ready && !quitting && e.CloseReason==CloseReason.UserClosing)
        {
            e.Cancel=true;
            Hide();
        }
        base.OnFormClosing(e);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
#if CHECK_PREVIEW
            File.AppendAllText(Path.Combine(folder,"trace.log"),"OnShown\n");
#endif
            melody.Load();
            sample.Load();
#if CHECK_PREVIEW
            string data = Path.Combine(folder,"test-profile");
#else
            string data = Path.Combine(folder,"本地数据");
#endif
            var env = await CoreWebView2Environment.CreateAsync(null, data);
#if CHECK_PREVIEW
            File.AppendAllText(Path.Combine(folder,"trace.log"),"Environment\n");
#endif
            if (stopping) return;
            await view.EnsureCoreWebView2Async(env);
            if (stopping) return;
            var core = view.CoreWebView2;
            // Keep a stable local storage origin. No page resources come from the network.
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (s,args) => {
                args.Response = args.Request.Uri==Home
                    ? env.CreateWebResourceResponse(Assembly.GetExecutingAssembly().GetManifestResourceStream("interface.html"),
                        200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store")
                    : env.CreateWebResourceResponse(null,403,"Forbidden","");
            };
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsWebMessageEnabled = true;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.NewWindowRequested += (s,args) => args.Handled = true;
            core.NavigationStarting += (s,args) => args.Cancel = args.Uri != Home;
            core.WebMessageReceived += Receive;
            core.NavigationCompleted += (s,args) => {
                if (!args.IsSuccess && !stopping) Failed("本地界面加载失败。"+args.WebErrorStatus);
            };
            await core.AddScriptToExecuteOnDocumentCreatedAsync("window.shijianDesktop=true;");
            if (stopping) return;
            core.Navigate(Home);
            clock.Start();
#if CHECK_PREVIEW
            await CheckPreview();
#endif
        }
        catch(Exception ex) { if (!stopping) Failed(ex.ToString()); }
    }

    private void Failed(string text)
    {
#if CHECK_PREVIEW
        File.WriteAllText(Path.Combine(folder, "check.log"),"FAILED: "+text);
        PetProtocol.Exchange(new PetRequest{type="testExit"},550);
        Environment.ExitCode=1;
#else
        MessageBox.Show(this,"无法打开时笺。请确认文件夹完整、可写，且已安装 Microsoft Edge WebView2 运行时。\n\n"+text, "时笺");
#endif
        Quit();
    }

    private void Post(object data)
    {
        if (!stopping && view.CoreWebView2!=null) view.CoreWebView2.PostWebMessageAsJson(json.Serialize(data));
    }
    private void SetFloating(bool show) { Post(new {type="floating",show=show}); }
    private void WatchEnded(string token)
    {
        if(watchToken!=token || stopping) return;
        watchToken=null;
        Post(new {type="ended",token=token});
    }
    private void Pick(string token)
    {
        if(stopping) return;
        if(watcher.Active) {Post(new {type="picked",token=token,ok=false,message="已有窗口正在检测。"});return;}
        try
        {
#if CHECK_PREVIEW
            string title=CheckPick(()=>WatchEnded(token));
#else
            string title=watcher.Pick(this,()=>WatchEnded(token),
                unavailable=>{if(watchToken==token)Post(new {type="watchState",token=token,unavailable=unavailable});});
#endif
            bool chosen=title!=null && watcher.Active;
            if (chosen) watchToken=token;
            Post(new {type="picked",token=token,ok=chosen,kind=watcher.IsTab?"tab":"window",title=title,shared=watcher.UsesHelper});
        }
        catch(Exception ex) {watcher.Stop();Post(new {type="picked",token=token,ok=false,message="无法选择监视对象。"+ex.Message});}
    }
    private void Export(string content)
    {
        if(stopping || String.IsNullOrEmpty(content))return;
        using(var dialog=new SaveFileDialog{
            Title="备份时笺",InitialDirectory=folder,Filter="时笺备份 (*.json)|*.json",
            FileName="时笺备份-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".json",DefaultExt="json",RestoreDirectory=true})
        {
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try {File.WriteAllText(dialog.FileName,content,new System.Text.UTF8Encoding(false));Post(new {type="info",message="备份已保存"});}
            catch(Exception ex) {MessageBox.Show(this,"无法写入备份文件。\n"+ex.Message,"时笺");}
        }
    }

    private void Receive(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (stopping || e.Source != Home) return;
        PageMessage msg;
        try { msg = json.Deserialize<PageMessage>(e.WebMessageAsJson); }
        catch { return; }
        if (msg == null) return;
        // Leave the WebView callback before opening a modal window.
        switch(msg.type)
        {
            case "sample": if(sound) Play(sample); return;
            case "petPanel": pet.ShowPanel();return;
            case "quit": BeginInvoke(new Action(Quit)); return;
            case "export": BeginInvoke(new Action(()=>Export(msg.content))); return;
            case "pick": if(!String.IsNullOrEmpty(msg.token))BeginInvoke(new Action(()=>Pick(msg.token)));return;
            case "unwatch": if(msg.token==watchToken){watchToken=null;watcher.Stop();}return;
            case "schedule": if(msg.items==null)return; break;
            default: return;
        }
        ready=true;
        if (!msg.sound && sound) StopAudio();
        sound = msg.sound;
        desktop = msg.desktop;
        petName=String.IsNullOrWhiteSpace(msg.petName)?null:msg.petName;
        pose=msg.pose;
        say=msg.say;
        pet.Configure(msg.floating,petName);
        if(trayPet!=null)trayPet.Text=pet.Wanted?"隐藏桌宠":"显示桌宠";
        tasks = msg.items.Where(t=>t!=null && !String.IsNullOrEmpty(t.id) &&
            !String.IsNullOrWhiteSpace(t.title) && t.dueAt>0 && t.dueAt<=253402300799999L)
            .OrderBy(t=>t.dueAt).ToList();
        Advance();
    }

    private void Play(SoundPlayer player)
    {
#if CHECK_PREVIEW
        if (player==melody) played++;
#else
        try {player.Play();}
        catch { SystemSounds.Exclamation.Play(); }
#endif
    }
    private void StopAudio()
    {
        followUp.Cancel();
#if !CHECK_PREVIEW
        melody.Stop(); sample.Stop();if(spokenAlert!=null)spokenAlert.Stop();
#endif
    }
    private void HideCard()
    {
        if (card==null) return;
        var old=card;
        card=null;
        old.Close();
    }
    private void Advance()
    {
        if (stopping) return;
        long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var next=tasks.FirstOrDefault(t=>t.dueAt<=now);
        var batch=next==null ? new Reminder[0] : !next.plan ? new[]{next} :
            tasks.Where(t=>t.plan && t.dueAt<=now)
            .OrderBy(t=>t.Ended(now)?t.endAt:t.dueAt)
            .ThenBy(t=>t.PhaseAt(now)=="结束"?0:1).ToArray();
        string key=next==null?null:String.Join("|",batch.Select(t=>t.Key+(t.Ended(now)?"E":"")));
        if (activeKey != key)
        {
            if (activeKey != null) {HideCard();StopAudio();}
            activeKey=key;
            if (next!=null) {if(sound){Play(melody);followUp.Arm(Environment.TickCount);}Post(new {type="wake"});}
        }
        if(followUp.Take(Environment.TickCount, next!=null && sound && desktop && petName!=null && pet.Wanted && pet.Visible)){
#if !CHECK_PREVIEW
            try{
                string path=Path.Combine(folder,@"voice\studio\alarm.wav");
                if(File.Exists(path)){
                    if(spokenAlert==null)spokenAlert=new SoundPlayer(path);
                    spokenAlert.Play();
                }
            }catch(IOException){}catch(InvalidOperationException){}catch(TimeoutException){}
#endif
        }
        if(next!=null && desktop)pet.SetMood("ring",batch.Length>1?batch.Length+" 项行程到时间啦！":next.title);
        else pet.SetMood(pose,say);
        if (next==null) return;
        if (!desktop) { HideCard(); return; }
        if (Visible && WindowState!=FormWindowState.Minimized && GetForegroundWindow()==Handle) {HideCard();return;}
        if (card!=null) return;
        string title=next.title;
        string detail=DateTimeOffset.FromUnixTimeMilliseconds(next.Ended(now)?next.endAt:next.dueAt).ToLocalTime().ToString("HH:mm")
            +"   ·   "+(next.Ended(now)?"行程结束":next.detail);
        if (batch.Length>1)
        {
            title=batch.Length+" 项行程到时间了";
            detail=String.Join("\n",batch.Select(t=>t.PhaseAt(now)+" · "+t.title));
        }
        int more=tasks.Count(t=>t.dueAt<=now)-batch.Length;
        if(more>0) detail+="   ·   另有 "+more+" 项到时";
        bool laterAllowed=batch.Length==1 && next.allowSnooze && (next.endAt==0 || next.endAt>now+300000);
        card = new ReminderCard(title, detail, later=>Decide(key,batch,later),petName,laterAllowed);
#if CHECK_PREVIEW
        card.Opacity=0;
#endif
        card.Show();
        if (pet.Visible && card.Bounds.IntersectsWith(pet.Bounds)) {
            var work=Screen.FromControl(card).WorkingArea;
            if(pet.Bounds.Left-card.Width-12>=work.Left) card.Left=pet.Bounds.Left-card.Width-12;
            else if(pet.Bounds.Top-card.Height-12>=work.Top) card.Top=pet.Bounds.Top-card.Height-12;
        }
    }
    private void Decide(string key,Reminder[] batch, bool later)
    {
        if (stopping || activeKey!=key) return;
        var keys=new HashSet<string>(batch.Select(t=>t.Key));
        tasks.RemoveAll(item=>keys.Contains(item.Key));
        HideCard();
        StopAudio();
        activeKey=null;
        // The page owns persistence. Its response also updates the host's schedule.
        Post(new {type="decision",items=batch.Select(t=>new {t.id,t.dueAt}).ToArray(),later=later});
        Advance();
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        stopping=true;
        clock.Stop();
        clock.Dispose();
        watcher.Dispose();
        if(tray!=null){tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();}
        pet.Dispose();
        HideCard();
        StopAudio();
        melody.Dispose();
        sample.Dispose();if(spokenAlert!=null)spokenAlert.Dispose();
        base.OnFormClosed(e);
    }
}

// The chime lasts 5.7 s. A dismissed or muted reminder must never speak later.
internal sealed class FollowUpAlert {
    private bool armed;
    private int started;
    internal void Arm(int ticks){started=ticks;armed=true;}
    internal void Cancel(){armed=false;}
    internal bool Take(int ticks,bool allowed){
        if(!armed)return false;
        uint elapsed=unchecked((uint)(ticks-started));
        if(elapsed<5800)return false;
        armed=false;
        return allowed && elapsed<12000;
    }
}
