using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Tab names are requested only by the picker. The monitor uses the selected
// window's native identity and an opaque accessibility ID, never a URL or title.
internal sealed class WindowWatcher : IDisposable
{
    private delegate bool EnumProc(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int length);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentProcessId();
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    private readonly Timer timer = new Timer { Interval=450 };
    private IntPtr tracked;
    private uint pid, tid;
    private Action finished;
    private bool disposed, unavailable, inspecting;
    private string tabId;
    private int generation, misses, failedReads;
    private Action<bool> availability;
    private BrowserLink link;
    internal bool IsTab { get { return tabId!=null || link!=null; } }
    internal bool UsesHelper { get { return link!=null; } }

    internal WindowWatcher() { timer.Tick += OnTick; }
    internal bool Active { get { return link!=null || tracked != IntPtr.Zero; } }

    private static bool Matches(IntPtr hwnd, uint process, uint thread)
    {
        uint current;
        return hwnd != IntPtr.Zero && thread != 0 && IsWindow(hwnd) &&
            GetWindowThreadProcessId(hwnd, out current) == thread && current == process;
    }

    internal void Track(IntPtr handle, Action ended)
    {
        if (disposed) throw new ObjectDisposedException("WindowWatcher");
        if (ended == null) throw new ArgumentNullException("ended");
        Stop();
        uint process;
        uint thread = GetWindowThreadProcessId(handle, out process);
        if (process == 0 || thread == 0 || !IsWindow(handle)) return;
        tracked = handle;
        pid = process;
        tid = thread;
        finished = ended;
        timer.Start();
    }

    private void Complete()
    {
        Action callback = finished;
        Stop();
        if (callback != null) callback();
    }
    private void SetUnavailable(bool value)
    {
        if (value==unavailable) return;
        unavailable=value;
        if (availability!=null) availability(value);
    }
    internal void TrackTab(IntPtr handle, string id, Action ended, Action<bool> changed)
    {
        if (String.IsNullOrWhiteSpace(id)) throw new ArgumentException("标签页缺少标识。");
        Track(handle,ended);
        if (!Active) return;
        tabId=id;
        availability=changed;
        timer.Interval=800;
    }
    internal void TrackLink(BrowserLink source,Action ended,Action<bool> changed)
    {
        Stop();
        link=source;
        finished=ended;
        availability=changed;
        timer.Start();
    }
    private async void OnTick(object sender, EventArgs e)
    {
        if (!Active || disposed) return;
        if (link!=null) {
            if (link.Ended) Complete();
            else SetUnavailable(link.Lost);
            return;
        }
        if (!Matches(tracked,pid,tid)) {Complete();return;}
        if (tabId==null || inspecting) return;
        int version=generation;
        IntPtr handle=tracked;
        string wanted=tabId;
        inspecting=true;
        bool? exists=null;
        try { exists=await BrowserTabs.ExistsAsync(handle,wanted); }
        catch(Exception) { /* A busy browser or an unavailable provider is not a close. */ }
        if (version!=generation || disposed) return;
        inspecting=false;
        if(!exists.HasValue) {
            misses=0;
            if(++failedReads>=3) SetUnavailable(true);
            return;
        }
        failedReads=0;
        if (exists.Value) { misses=0; SetUnavailable(false); return; }
        // Require two complete reads to avoid flicker when the tab strip changes.
        if(++misses>=2) Complete();
    }
    internal void Stop()
    {
        if (!disposed) {timer.Stop();timer.Interval=450;}
        generation++;
        if(link!=null) {link.Dispose();link=null;}
        tabId=null;
        availability=null;
        unavailable=inspecting=false;
        misses=failedReads=0;
        tracked = IntPtr.Zero;
        pid = tid = 0;
        finished = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        Stop();
        disposed = true;
        timer.Tick -= OnTick;
        timer.Dispose();
    }

    internal string Pick(IWin32Window owner, Action ended, Action<bool> changed)
    {
        if (disposed || ended == null) return null;
        using (var picker = new WatchPicker(owner))
        {
            if (picker.ShowDialog(owner) != DialogResult.OK || disposed) return null;
            Candidate target = picker.Selection;
            if(picker.SelectedLink!=null) {
                TrackLink(picker.SelectedLink,ended,changed);
                return "浏览器中选择的标签页";
            }
            if (target == null || !target.Matches()) return null;
            BrowserTab tab=picker.SelectedTab;
            if(tab!=null) TrackTab(target.Handle,tab.Id,ended,changed);
            else Track(target.Handle, ended);
            if (!Active || pid != target.Pid || tid != target.Tid)
            {
                Stop();
                return null;
            }
            return tab==null?target.Title:(String.IsNullOrWhiteSpace(tab.Title)?"标签页 "+tab.Index:tab.Title);
        }
    }

    internal sealed class Candidate
    {
        internal IntPtr Handle;
        internal uint Pid, Tid;
        internal string Title, Browser;
        internal bool Matches() {return WindowWatcher.Matches(Handle,Pid,Tid);}
        internal bool Minimized;
        public override string ToString() { return Title; }
    }

    private static string BrowserName(uint pid)
    {
        try {
            using(var process=Process.GetProcessById((int)pid))
            {
                switch (process.ProcessName.ToLowerInvariant())
                {
                    case "msedge": return "Edge";
                    case "chrome": return "Chrome";
                    case "firefox": return "Firefox";
                    case "brave": return "Brave";
                    case "vivaldi": return "Vivaldi";
                    case "opera": case "opera_gx": return "Opera";
                    case "360se": case "360chrome": case "360chromex": return "360 浏览器";
                    case "qqbrowser": return "QQ 浏览器";
                    case "sogouexplorer": return "搜狗浏览器";
                    case "chromium": return "Chromium";
                    case "browser": return "浏览器";
                }
            }
        } catch (Exception) { /* Closed or access restricted; still allow whole-window mode. */ }
        return null;
    }
    internal static List<Candidate> Candidates()
    {
#if CHECK_PREVIEW
        if (PreviewWindow!=null) return new List<Candidate>{PreviewWindow};
#endif
        const int GwlExstyle = -20, ToolWindow = 0x80, AppWindow = 0x40000, NoActivate = 0x08000000;
        const uint Owner = 4;
        var windows = new List<Candidate>();
        var shell = GetShellWindow();
        var desktop = GetDesktopWindow();
        uint mine = GetCurrentProcessId();
        bool dwm = true;
        EnumWindows(delegate(IntPtr h, IntPtr unused)
        {
            if (h == shell || h == desktop || !IsWindowVisible(h)) return true;
            uint process;
            uint thread = GetWindowThreadProcessId(h, out process);
            if (thread == 0 || process == 0 || process == mine) return true;
            int style = GetWindowLong(h, GwlExstyle);
            if ((style & (ToolWindow | NoActivate)) != 0 ||
                ((style & AppWindow) == 0 && GetWindow(h, Owner) != IntPtr.Zero)) return true;
            if (dwm)
            {
                try
                {
                    int cloaked;
                    if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                }
                catch (DllNotFoundException) { dwm = false; }
                catch (EntryPointNotFoundException) { dwm = false; }
            }
            var text = new StringBuilder(512);
            GetClassName(h, text, text.Capacity);
            switch (text.ToString())
            {
                case "Progman": case "WorkerW": case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd": case "Windows.UI.Core.CoreWindow": return true;
            }
            text.Clear();
            if (GetWindowText(h, text, text.Capacity) <= 0) return true;
            string title = text.ToString().Replace('\r',' ').Replace('\n',' ').Trim();
            if (title.Length != 0)
                windows.Add(new Candidate { Handle=h, Pid=process, Tid=thread, Title=title, Browser=BrowserName(process), Minimized=IsIconic(h) });
            return true;
        }, IntPtr.Zero);
        return windows;
    }
#if CHECK_PREVIEW
    internal static Candidate PreviewWindow;
    internal static Candidate TestBrowser(IntPtr h) {
        uint p;uint t=GetWindowThreadProcessId(h,out p);
        return new Candidate{Handle=h,Pid=p,Tid=t,Title="项目会议与学习资料",Browser="Edge"};
    }
#endif
}
