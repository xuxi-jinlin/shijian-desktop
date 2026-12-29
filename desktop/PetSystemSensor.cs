using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// One sensor per enabled rule. Only the foreground session's last-input time,
// never key codes, mouse coordinates, notifications or message bodies, is needed.
internal sealed class PetSystemSensor : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerInfo
    {
        internal byte Line, Flags, Percent, Saver;
        internal uint RemainingSeconds, FullSeconds;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct InputTime { internal uint Size, Tick; }
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerInfo value);
    [DllImport("kernel32.dll")] private static extern ulong GetTickCount64();
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref InputTime value);

    private const long Away = 300000;
    private long since = -1, lastInput = -1;
    private int wakeGeneration;
    private bool warned, disposed;
    private PetFlashListener.Watch watch;
    private string previousKind, previousTarget;

    internal string Poll(string kind,string target,out string status)
    {
        status = "已停用";
        if(disposed)return null;
        if(kind!=previousKind || target!=previousTarget) {
            if(watch!=null){watch.Dispose();watch=null;}
            warned=false; since=lastInput=-1;
            previousKind=kind;previousTarget=target;
        }
        if(kind=="flash") {
            if(watch==null) {
                if(String.IsNullOrWhiteSpace(target)||!Path.IsPathRooted(target)||
                   !target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) {
                    status="请重新选择程序";return null;
                }
                watch=new PetFlashListener.Watch(Path.GetFullPath(target));
            }
            return watch.Take(out status);
        }
        int limit;
        if(!Int32.TryParse(target,out limit)||limit<1) {status="请检查阈值";return null;}
        if(kind=="battery") {
            PowerInfo p;
            if(limit>100){status="请检查电量阈值";return null;}
            if(!GetSystemPowerStatus(out p)){status="无法读取电量";return null;}
            return Battery(limit,p.Line,p.Flags,p.Percent,out status);
        }
        if(kind=="break") {
            var input=new InputTime{Size=(uint)Marshal.SizeOf(typeof(InputTime))};
            if(!GetLastInputInfo(ref input)) {
                status="无法读取空闲时间";since=lastInput=-1;return null;
            }
            long now=(long)GetTickCount64();
            // LASTINPUTINFO carries only the low 32 bits, including after tick wrap.
            uint idle=unchecked((uint)now-input.Tick);
            return Usage(limit,now,idle,PetFlashListener.WakeGeneration,out status);
        }
        status="未知规则";return null;
    }

    internal string Battery(int limit,int line,int flags,int percent,out string status)
    {
        if(flags!=255&&(flags&128)!=0){status="没有电池";warned=false;return null;}
        bool charging=flags!=255&&(flags&8)!=0;
        if(line==1||charging) {
            warned=false;
            status=(charging?"充电中":"已接通电源")+(percent<=100?" · "+percent+"%":"");
            return null;
        }
        if(line!=0||percent>100||flags==255){status="电量状态未知";return null;}
        status="剩余 "+percent+"%";
        if(percent>limit){warned=false;return null;}
        if(warned)return null;
        warned=true;return percent+"%";
    }

    internal string Usage(int minutes,long now,long idle,int wake,out string status)
    {
        long input=now-idle;
        // Catch a five-minute idle gap even if a fresh input arrived just before
        // this poll, and reset on resume even for a short sleep.
        if(wake!=wakeGeneration || (lastInput>=0 && input-lastInput>=Away))since=-1;
        wakeGeneration=wake;
        lastInput=input;
        if(idle>=Away){since=-1;status="休息中，计时已重置";return null;}
        if(since<0)since=now;
        long elapsed=now-since;
        status="已用 "+(elapsed/60000)+" / "+minutes+" 分钟";
        if(elapsed<minutes*60000L)return null;
        since=now;
        return minutes+" 分钟";
    }

    public void Dispose()
    {
        disposed=true;
        if(watch!=null){watch.Dispose();watch=null;}
    }
}

// An invisible, non-activating top-level window on the host's WinForms thread.
// Register for shell events only while there is a subscribed flash rule.
internal sealed class PetFlashListener : NativeWindow, IDisposable
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window,int msg,IntPtr wp,IntPtr lp);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr proc,uint flags,StringBuilder path,ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern ulong GetTickCount64();

    private const int Refresh=0x8046, Flash=0x8006, PowerBroadcast=0x218;
    private static readonly object gate=new object();
    private static readonly HashSet<Watch> watches=new HashSet<Watch>();
    private static IntPtr receiver;
    private static bool subscribed,failed;
    private int shell,restart;
    internal static volatile int WakeGeneration;

    internal sealed class Watch : IDisposable
    {
        private readonly string target;
        private long last=-10000;
        private bool pending;
        internal Watch(string path)
        {
            target=path;
            lock(gate) {
                watches.Add(this);
                if(receiver!=IntPtr.Zero&&!subscribed)PostMessage(receiver,Refresh,IntPtr.Zero,IntPtr.Zero);
            }
        }
        internal void Signal(string path,long time)
        {
            if(!String.Equals(path,target,StringComparison.OrdinalIgnoreCase))return;
            // A single flash sequence may produce several messages. Consider it
            // complete after a quiet interval, not once per blink.
            if(time-last>=8000)pending=true;
            last=time;
        }
        internal string Take(out string status)
        {
            lock(gate) {
                status=subscribed?"等待任务栏闪烁":receiver==IntPtr.Zero||failed?"系统不支持闪烁检测":"正在连接";
                if(!pending)return null;
                pending=false;
                return Path.GetFileNameWithoutExtension(target);
            }
        }
        public void Dispose()
        {
            lock(gate) {
                if(watches.Remove(this)&&watches.Count==0&&receiver!=IntPtr.Zero)
                    PostMessage(receiver,Refresh,IntPtr.Zero,IntPtr.Zero);
                pending=false;
            }
        }
    }

    internal PetFlashListener()
    {
        try {
            shell=RegisterWindowMessage("SHELLHOOK");
            restart=RegisterWindowMessage("TaskbarCreated");
            CreateHandle(new CreateParams{Caption="小铃 · 系统事件",ExStyle=0x08000080});
            lock(gate){receiver=Handle;UpdateSubscription(false);}
        }catch(Win32Exception){failed=true;}
         catch(EntryPointNotFoundException){failed=true;}
    }

    private void UpdateSubscription(bool explorerRestarted)
    {
        lock(gate) {
            try {
                if(subscribed&&(watches.Count==0||explorerRestarted)) {
                    DeregisterShellHookWindow(Handle);subscribed=false;
                }
                if(!subscribed&&watches.Count>0) {
                    subscribed=shell!=0&&RegisterShellHookWindow(Handle);
                    failed=!subscribed;
                }
            }catch(EntryPointNotFoundException){failed=true;subscribed=false;}
        }
    }

    private static void OnFlash(IntPtr hwnd)
    {
        uint pid;
        if(hwnd==IntPtr.Zero||GetWindowThreadProcessId(hwnd,out pid)==0||pid==0)return;
        IntPtr process=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if(process==IntPtr.Zero)return;
        try {
            int n=32768;
            var path=new StringBuilder(n);
            if(!QueryFullProcessImageName(process,0,path,ref n))return;
            string file=path.ToString();
            long now=(long)GetTickCount64();
            lock(gate)foreach(var w in watches)w.Signal(file,now);
        }finally{CloseHandle(process);}
    }

    protected override void WndProc(ref Message m)
    {
        if(m.Msg==PowerBroadcast && m.WParam.ToInt64()==18)WakeGeneration++;
        else if(m.Msg==Refresh || (restart!=0&&m.Msg==restart))UpdateSubscription(m.Msg==restart);
        else if(shell!=0&&m.Msg==shell&&m.WParam.ToInt64()==Flash&&subscribed)OnFlash(m.LParam);
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        lock(gate) {
            if(Handle==IntPtr.Zero)return;
            receiver=IntPtr.Zero;
            if(subscribed) {
                try{DeregisterShellHookWindow(Handle);}catch(EntryPointNotFoundException){}
                subscribed=false;
            }
        }
        DestroyHandle();
    }
}
