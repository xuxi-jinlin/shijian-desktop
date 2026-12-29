using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

// The inference process belongs to one sharing session. No global service, public listener or login.
internal sealed class PetVision : IDisposable
{
    internal const string Model="xiaochun-vision";
    private const string Weights="Qwen3VL-4B-Instruct-Q4_K_M.gguf", Projector="mmproj-Qwen3VL-4B-Instruct-Q8_0.gguf";
    private readonly string root;
    private readonly object gate=new object();
    private Process process;
    private IntPtr job;
    private bool disposed;
    internal int Port {get;private set;}
    internal string Key {get;private set;}
    internal static string Folder {get{
#if VISION_TEST
        return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\..\桌面版\vision"));
#else
        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"vision");
#endif
    }}
    internal static bool Installed(string dir){
        try{
            return File.Exists(Path.Combine(dir,"runtime","llama-server.exe"))&&
                new FileInfo(Path.Combine(dir,Weights)).Length==2497281664L&&
                new FileInfo(Path.Combine(dir,Projector)).Length==453974304L;
        }catch(Exception){return false;}
    }
    internal PetVision(string dir){root=dir;}
    private static int FreePort(){
        var socket=new TcpListener(IPAddress.Loopback,0);
        try{socket.Start();return ((IPEndPoint)socket.LocalEndpoint).Port;}
        finally{socket.Stop();}
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateJobObject(IntPtr security,string name);
    [DllImport("kernel32.dll")]static extern bool SetInformationJobObject(IntPtr job,int kind,IntPtr data,uint size);
    [DllImport("kernel32.dll")]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr child);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
    private void OwnProcess(){
        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION on the x64 desktop build.
        if(IntPtr.Size!=8)return;
        job=CreateJobObject(IntPtr.Zero,null);if(job==IntPtr.Zero)return;
        IntPtr data=Marshal.AllocHGlobal(144);
        try{
            Marshal.Copy(new byte[144],0,data,144);
            Marshal.WriteInt32(data,16,0x2000); // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if(!SetInformationJobObject(job,9,data,144)||!AssignProcessToJobObject(job,process.Handle)){
                CloseHandle(job);job=IntPtr.Zero;
            }
        }finally{Marshal.FreeHGlobal(data);}
    }
    internal bool Running{
        get{lock(gate)return !disposed&&process!=null&&!process.HasExited;}
    }
    // Called from a worker with only local filenames. Never accept model paths from IPC.
    internal void Ready(CancellationToken token){
        lock(gate){
            token.ThrowIfCancellationRequested();
            if(disposed)throw new OperationCanceledException();
            if(process==null){
                if(!Installed(root))throw new InvalidOperationException("本地视觉模型文件不完整。");
                Port=FreePort();Key=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
                var settings=new ProcessStartInfo{
                    FileName=Path.Combine(root,"runtime","llama-server.exe"),
                    WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                    Arguments="-m "+Weights+" --mmproj "+Projector+" -a "+Model+
                        " --host 127.0.0.1 --port "+Port+" -c 4096 -np 1 -t 4 --image-max-tokens 512"+
                        " --no-warmup --offline --no-webui --no-slots --no-cache-prompt --cache-ram 0 --log-disable"
                };
                settings.EnvironmentVariables["LLAMA_API_KEY"]=Key;
                process=Process.Start(settings);OwnProcess();
            }
        }
        var watch=Stopwatch.StartNew();
        while(watch.ElapsedMilliseconds<70000){
            token.ThrowIfCancellationRequested();
            if(!Running)throw new InvalidOperationException("视觉模型没能启动，请检查可用内存或改用轻量模式。");
            try{
                var check=WebRequest.CreateHttp("http://127.0.0.1:"+Port+"/v1/models");
                check.Proxy=null;check.AllowAutoRedirect=false;check.Timeout=check.ReadWriteTimeout=1200;
                check.Headers["Authorization"]="Bearer "+Key;
                using(var response=(HttpWebResponse)check.GetResponse())
                using(var data=new StreamReader(response.GetResponseStream())){
                    if(response.StatusCode==HttpStatusCode.OK&&data.ReadToEnd().Contains(Model)&&Running)return;
                }
            }catch(WebException e){if(e.Response!=null)e.Response.Close();}
            token.WaitHandle.WaitOne(250);
        }
        throw new TimeoutException("模型加载超时。");
    }
    public void Dispose(){
        lock(gate){
            if(disposed)return;
            disposed=true;
            if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}
            if(process!=null){
                try{if(!process.HasExited)process.Kill();}catch(Exception){}
                process.Dispose();process=null;
            }
        }
    }
}
