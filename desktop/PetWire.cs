using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

// One bounded, length-prefixed UTF-8 request and response per connection.
// Each peer verifies the other process before sending any application data.
internal static class PetWire
{
#if CHECK_PREVIEW
    private const string Scope="Shijian.Pet.Tests.v1.", OfficeFile="Check.exe", PetFile="PetCheck.exe";
#else
    private const string Scope="Shijian.Pet.v1.", OfficeFile="时笺.exe", PetFile="小铃.exe";
#endif
    private const int MaxBytes=16384, Slots=4;
    private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    private static readonly SecurityIdentifier Owner=CurrentOwner();
    private static readonly uint Session=CurrentSession();
    private static readonly string Channel=Scope+Owner.Value+"."+Session;
    private static readonly string DirectoryName=AppDomain.CurrentDomain.BaseDirectory;
    internal static string InstanceName { get { return @"Local\"+Channel+".single"; } }

    private static SecurityIdentifier CurrentOwner()
    {
        using(var id=WindowsIdentity.GetCurrent())return id.User;
    }
    private static uint CurrentSession()
    {
        using(var proc=Process.GetCurrentProcess())return (uint)proc.SessionId;
    }

    [DllImport("kernel32.dll")] private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint pid);
    [DllImport("kernel32.dll")] private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint pid);
    [DllImport("kernel32.dll")] private static extern bool ProcessIdToSessionId(uint pid,out uint session);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder file,ref int length);
    [DllImport("advapi32.dll")] private static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    private static bool Trusted(PipeStream pipe,bool checkingClient,out bool office)
    {
        office=false;
        uint pid,session;
        bool found=checkingClient ? GetNamedPipeClientProcessId(pipe.SafePipeHandle,out pid) :
            GetNamedPipeServerProcessId(pipe.SafePipeHandle,out pid);
        if(!found || pid==0 || !ProcessIdToSessionId(pid,out session) || session!=Session)return false;
        IntPtr process=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if(process==IntPtr.Zero)return false;
        IntPtr token=IntPtr.Zero;
        try {
            if(!OpenProcessToken(process,8,out token))return false; // TOKEN_QUERY
            using(var id=new WindowsIdentity(token))if(!Owner.Equals(id.User))return false;
            var file=new StringBuilder(32768);
            int length=file.Capacity;
            if(!QueryFullProcessImageName(process,0,file,ref length))return false;
            string path=file.ToString();
            office=checkingClient && String.Equals(path,Path.Combine(DirectoryName,OfficeFile),StringComparison.OrdinalIgnoreCase);
            return office || String.Equals(path,Path.Combine(DirectoryName,PetFile),StringComparison.OrdinalIgnoreCase);
        }
        finally {
            if(token!=IntPtr.Zero)CloseHandle(token);
            CloseHandle(process);
        }
    }

    private static byte[] Frame(string value)
    {
        if(String.IsNullOrEmpty(value) || value.Length>MaxBytes)throw new InvalidDataException();
        int bytes=Utf8.GetByteCount(value);
        if(bytes>MaxBytes)throw new InvalidDataException();
        var frame=new byte[bytes+4];
        Buffer.BlockCopy(BitConverter.GetBytes(bytes),0,frame,0,4);
        Utf8.GetBytes(value,0,value.Length,frame,4);
        return frame;
    }
    private static async Task<byte[]> ReadBlock(Stream pipe,int count)
    {
        var data=new byte[count];
        for(int i=0;i<count;) {
            int n=await pipe.ReadAsync(data,i,count-i).ConfigureAwait(false);
            if(n==0)throw new EndOfStreamException();
            i+=n;
        }
        return data;
    }
    private static async Task<string> ReadFrame(Stream pipe)
    {
        var header=await ReadBlock(pipe,4).ConfigureAwait(false);
        int count=BitConverter.ToInt32(header,0);
        if(count<=0 || count>MaxBytes)throw new InvalidDataException();
        return Utf8.GetString(await ReadBlock(pipe,count).ConfigureAwait(false));
    }
    private static async Task<string> Exchange(PipeStream pipe,byte[] request)
    {
        try {
            await pipe.WriteAsync(request,0,request.Length).ConfigureAwait(false);
            string response=await ReadFrame(pipe).ConfigureAwait(false);
            // The server may safely disconnect and recycle this pipe after the ACK.
            await pipe.WriteAsync(new byte[]{1},0,1).ConfigureAwait(false);
            return response;
        } catch(Exception) { return null; }
    }
    internal static string Send(string request,int timeoutMs)
    {
        if(timeoutMs<1)return null;
        try {
            var time=Stopwatch.StartNew();
            var outgoing=Frame(request);
            using(var pipe=new NamedPipeClientStream(".",Channel,PipeDirection.InOut,
                PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)) {
                pipe.Connect(timeoutMs);
                bool unused;
                if(!Trusted(pipe,false,out unused))return null;
                int remaining=timeoutMs-(int)time.ElapsedMilliseconds;
                if(remaining<=0)return null;
                var response=Exchange(pipe,outgoing);
                return response.Wait(remaining) ? response.Result : null;
            }
        } catch(Exception) { return null; }
    }

    internal static IDisposable Listen(Func<bool,string,string> handler)
    {
        if(handler==null)throw new ArgumentNullException("handler");
        return new Listener(handler);
    }
    private sealed class Listener : IDisposable
    {
        private readonly Func<bool,string,string> handle;
        private readonly PipeSecurity security=new PipeSecurity();
        private readonly NamedPipeServerStream[] pipes=new NamedPipeServerStream[Slots];
        private bool disposed;
        internal Listener(Func<bool,string,string> handler)
        {
            handle=handler;
            security.SetAccessRuleProtection(true,false);
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),
                PipeAccessRights.FullControl,AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(Owner,PipeAccessRights.FullControl,AccessControlType.Allow));
            try {
                for(int slot=0;slot<Slots;slot++)pipes[slot]=NewPipe();
                for(int i=0;i<Slots;i++) {
                    int slot=i;
                    Task.Run(()=>Accept(slot));
                }
            } catch {Dispose();throw;}
        }
        private NamedPipeServerStream NewPipe()
        {
            return new NamedPipeServerStream(Channel,PipeDirection.InOut,Slots,PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,MaxBytes+4,MaxBytes+4,security);
        }
        private async Task Serve(NamedPipeServerStream pipe)
        {
            try {
                bool office;
                if(!Trusted(pipe,true,out office))return;
                string text=await ReadFrame(pipe).ConfigureAwait(false);
                lock(pipes)if(disposed)return;
                var answer=Frame(handle(office,text));
                await pipe.WriteAsync(answer,0,answer.Length).ConfigureAwait(false);
                await ReadBlock(pipe,1).ConfigureAwait(false);
            } catch(Exception) { /* A malformed or abandoned request affects one connection only. */ }
        }
        private async Task Accept(int slot)
        {
            for(;;) {
                NamedPipeServerStream pipe;
                lock(pipes) {
                    if(disposed)return;
                    pipe=pipes[slot];
                }
                try {
                    await pipe.WaitForConnectionAsync().ConfigureAwait(false);
                    Task exchange=Serve(pipe);
                    if(await Task.WhenAny(exchange,Task.Delay(3000)).ConfigureAwait(false)==exchange) {
                        pipe.Disconnect();
                        continue;
                    }
                } catch(Exception) { /* Recreate a broken pipe below. */ }
                lock(pipes) {
                    if(disposed)return;
                    pipe.Dispose();
                    try {pipes[slot]=NewPipe();}
                    catch(Exception) {return;}
                }
            }
        }
        public void Dispose()
        {
            lock(pipes) {
                if(disposed)return;
                disposed=true;
                foreach(var pipe in pipes)if(pipe!=null)pipe.Dispose();
            }
        }
    }
}
