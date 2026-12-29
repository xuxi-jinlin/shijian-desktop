using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

// All public methods run on the WinForms thread. Never block reminder delivery
// on a pet launch, a slow peer or an absent executable.
internal sealed class PetClient : IDisposable
{
#if CHECK_PREVIEW
    internal const string FileName="PetCheck.exe";
#else
    internal const string FileName="小铃.exe";
#endif
    private readonly string folder=AppDomain.CurrentDomain.BaseDirectory;
    private readonly string session=Guid.NewGuid().ToString("N");
    private readonly Stopwatch time=Stopwatch.StartNew();
    private readonly Action reveal,quit;
    private readonly Action<bool> changed;
    private readonly Action<string> advise;
    private long next,launchDeadline;
    private bool disposed,initialized,enabled,starting,launch,dirty,busy,panel;
    private bool? setVisibility;
    private int failures,revision;
    private string name="",pose="idle",message="";
    internal bool Connected {get;private set;}
    internal bool Wanted {get;private set;}
    internal bool Visible {get;private set;}
    internal Rectangle Bounds {get;private set;}
    internal PetReply Last {get;private set;}
    internal PetClient(Action reveal,Action quit,Action<bool> changed,Action<string> advise)
    {
        this.reveal=reveal;this.quit=quit;this.changed=changed;this.advise=advise;
    }
    internal void Configure(bool show,string nickname)
    {
        bool first=!initialized;
        initialized=true;
        bool allow=!String.IsNullOrEmpty(nickname);
        bool toggle=show!=Wanted;
        if(first || toggle || allow!=enabled || name!=nickname)
        {
            if(toggle || (first && show)) {
                setVisibility=show;
                if(show&&!Connected)launch=true;
                if(!show){launch=false;starting=false;}
            }
            enabled=allow;
            Wanted=show;
            name=nickname;
            revision++;dirty=true;
        }
    }
    internal void ShowPanel()
    {
        panel=true;
        if(!Connected)launch=true;
        revision++;dirty=true;
        Pulse();
    }
    internal void SetMood(string mood,string text)
    {
        if(mood!=pose || text!=message) {pose=mood;message=text;dirty=true;}
        Pulse();
    }
    private static bool Running()
    {
        Mutex mutex;
        try {if(!Mutex.TryOpenExisting(PetWire.InstanceName,out mutex))return false;
            mutex.Dispose();return true;}
        catch(UnauthorizedAccessException){return true;}
    }
    private bool Launch()
    {
        string file=Path.Combine(folder,FileName);
        if(!File.Exists(file))return false;
        try {
            using(var proc=Process.Start(new ProcessStartInfo(file,"--background"){
                UseShellExecute=false,WorkingDirectory=folder,CreateNoWindow=true,
                WindowStyle=ProcessWindowStyle.Hidden
            }))return proc!=null;
        }catch(Exception){return false;}
    }
    private void Offline(bool missing)
    {
        if(disposed)return;
        starting=launch=panel=false;
        setVisibility=null;
        Connected=Visible=false;
        Last=null;Bounds=Rectangle.Empty;
        if(Wanted){Wanted=false;changed(false);}
        if(missing)advise("没有连上小铃。请把小铃.exe 放在时笺旁边，仍可正常计时和提醒。");
    }
    private async void Pulse()
    {
        if(disposed || !initialized || busy || (!dirty && time.ElapsedMilliseconds<next))return;
        busy=true;dirty=false;
        var seq=revision;
        bool shouldLaunch=launch;
        launch=false;
        var req=new PetRequest {type="sync",session=session,nickname=name,pose=enabled?pose:"idle",
            text=enabled?PetProtocol.Clean(message,210):"",enabled=enabled,visible=setVisibility,panel=panel};
        try {
            var reply=await Task.Run(()=>{
                if(!Running()) {
                    if(!shouldLaunch)return null;
                    if(!Launch())return new PetReply{ok=false};
                }
                return PetProtocol.Exchange(req,850);
            });
            if(disposed)return;
            if(shouldLaunch){starting=true;launchDeadline=time.ElapsedMilliseconds+16000;}
            if(reply==null || !reply.ok) {
                failures++;
                if(seq==revision && ((reply!=null && !reply.ok)||(starting && time.ElapsedMilliseconds>launchDeadline)))
                    Offline(true);
                else if(Connected && !starting && failures>=3 && seq==revision)Offline(false);
                return;
            }
            failures=0;starting=false;Connected=true;
            Visible=reply.visible;
            Last=reply;
            Bounds=reply.visible?new Rectangle(reply.x,reply.y,reply.width,reply.height):Rectangle.Empty;
            if(seq==revision) {
                setVisibility=null;panel=false;
                if(enabled && reply.visible!=Wanted){Wanted=reply.visible;changed(Wanted);}
            }
            if(reply.action=="open")reveal();
            if(reply.action=="quit")quit();
        } catch(Exception) {
            if(!disposed && seq==revision && ++failures>=3)Offline(true);
        } finally {
            busy=false;
            next=time.ElapsedMilliseconds+(starting?300:Connected?740:1500);
        }
    }
    public void Dispose()
    {
        if (disposed)return;
        disposed=true;
        if(Connected) {
            try {PetProtocol.Exchange(new PetRequest{type="detach",session=session},220);}
            catch(Exception){}
        }
    }
}
