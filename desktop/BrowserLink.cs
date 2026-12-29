using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// A temporary, one-session loopback endpoint for the browser's own tab chooser.
// No URL, tab title, image or audio is accepted from the browser.
internal sealed class BrowserLink : IDisposable
{
    private enum Phase { Waiting, Watching, Ended, Lost }
    private readonly object gate=new object();
    private readonly TaskCompletionSource<bool> picked=
        new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Stopwatch elapsed=new Stopwatch();
    private readonly TcpListener listener=new TcpListener(IPAddress.Loopback,0);
    private Timer timer;
    private Phase phase;
    private bool disposed;
    private string host, prefix;
    private long lastSignal;
    private int openClients;
    internal bool Ended { get { lock(gate) return phase==Phase.Ended; } }
    internal bool Lost { get { lock(gate) return phase==Phase.Lost; } }

    internal static bool Supported(WindowWatcher.Candidate source)
    {
        return source!=null && (source.Browser=="Edge" || source.Browser=="Chrome");
    }

    // Never launch an arbitrary path supplied by an enumerated process.
    private static string BrowserPath(WindowWatcher.Candidate source)
    {
        string relative=source.Browser=="Edge" ? @"Microsoft\Edge\Application\msedge.exe"
                                              : @"Google\Chrome\Application\chrome.exe";
        string running=null;
        try
        {
            using(var p=Process.GetProcessById((int)source.Pid)) running=p.MainModule.FileName;
        }
        catch(ArgumentException) { }
        catch(InvalidOperationException) { }
        catch(System.ComponentModel.Win32Exception) { }
        string standard=null;
        foreach(var location in new[]{Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData})
        {
            var folder=Environment.GetFolderPath(location);
            if(String.IsNullOrEmpty(folder)) continue;
            var file=Path.Combine(folder,relative);
            if(!File.Exists(file))continue;
            if(String.Equals(running,file,StringComparison.OrdinalIgnoreCase))return file;
            if(standard==null && location!=Environment.SpecialFolder.LocalApplicationData)standard=file;
        }
        return standard;
    }

    internal void Open(WindowWatcher.Candidate source)
    {
        if(!Supported(source))throw new InvalidOperationException("请选择 Edge 或 Chrome 浏览器窗口。");
        try
        {
            string url=StartLocal(), browser=BrowserPath(source);
            var start=browser==null ? new ProcessStartInfo(url) { UseShellExecute=true } :
                new ProcessStartInfo(browser,url) { UseShellExecute=false };
            using(Process launched=Process.Start(start)) { }
        }
        catch { Dispose(); throw; }
    }

    internal string StartLocal()
    {
        lock(gate)
        {
            if(disposed)throw new ObjectDisposedException("BrowserLink");
            if(host!=null)throw new InvalidOperationException("已经打开了本机辅助页。");
            byte[] token=new byte[24];
            using(var rng=RandomNumberGenerator.Create())rng.GetBytes(token);
            prefix="/"+BitConverter.ToString(token).Replace("-","").ToLowerInvariant()+"/";
            listener.ExclusiveAddressUse=true;
            listener.Start(8);
            host="127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port;
            elapsed.Start();
            timer=new Timer(CheckTimeout,null,1000,1000);
            ThreadPool.QueueUserWorkItem(Accept);
            return "http://"+host+prefix;
        }
    }
    internal Task<bool> WaitAsync() { return picked.Task; }

    private void CheckTimeout(object unused)
    {
        lock(gate)
        {
            if(disposed)return;
            // Background browsers can coalesce timers into one-minute intervals.
            if((phase==Phase.Waiting && elapsed.ElapsedMilliseconds>=120000) ||
               (phase==Phase.Watching && elapsed.ElapsedMilliseconds-lastSignal>150000))
            {
                phase=Phase.Lost;
                picked.TrySetResult(false);
            }
        }
    }
    private void Accept(object unused)
    {
        try
        {
            for(;;)
            {
                var client=listener.AcceptTcpClient();
                if(Interlocked.Increment(ref openClients)>8)
                {
                    Interlocked.Decrement(ref openClients);
                    client.Close();
                    continue;
                }
                ThreadPool.QueueUserWorkItem(Serve,client);
            }
        }
        catch(SocketException) { }
        catch(ObjectDisposedException) { }
        catch(InvalidOperationException) { }
        finally
        {
            lock(gate)
            {
                if(!disposed && phase!=Phase.Ended)phase=Phase.Lost;
                picked.TrySetResult(false);
            }
        }
    }
    private void Serve(object state)
    {
        try
        {
            using(var client=(TcpClient)state)
            {
                client.ReceiveTimeout=client.SendTimeout=2500;
                using(var stream=client.GetStream())
                {
                    var path=Request(stream);
                    if(path=="GET ")
                    {
                        using(var html=Assembly.GetExecutingAssembly().GetManifestResourceStream("tab-helper.html"))
                        {
                            if(html==null) { Reply(stream,"404 Not Found",""); return; }
                            using(var reader=new StreamReader(html,Encoding.UTF8))
                                Reply(stream,"200 OK",reader.ReadToEnd(),true);
                        }
                        return;
                    }
                    string result=Signal(path);
                    if(result==null)Reply(stream,"404 Not Found","");
                    else Reply(stream,"200 OK",result);
                }
            }
        }
        catch(IOException) { }
        catch(SocketException) { }
        catch(ObjectDisposedException) { }
        finally { Interlocked.Decrement(ref openClients); }
    }

    // Bounded, single-request HTTP/1.x subset. Only same-origin requests with
    // an exact Host and token path are accepted. No redirects, CORS or bodies.
    private string Request(NetworkStream stream)
    {
        var bytes=new byte[12288];
        int length=0;
        long until=elapsed.ElapsedMilliseconds+3500;
        while(length<bytes.Length && elapsed.ElapsedMilliseconds<=until)
        {
            int n=stream.Read(bytes,length,bytes.Length-length);
            if(n<=0)return null;
            length+=n;
            if(length>=4 && bytes[length-4]==13 && bytes[length-3]==10 &&
               bytes[length-2]==13 && bytes[length-1]==10)break;
        }
        string header=Encoding.ASCII.GetString(bytes,0,length);
        if(!header.EndsWith("\r\n\r\n",StringComparison.Ordinal))return null;
        var lines=header.Split(new[]{"\r\n"},StringSplitOptions.None);
        var first=lines[0].Split(' ');
        if(first.Length!=3 || (first[2]!="HTTP/1.1" && first[2]!="HTTP/1.0") ||
           (first[0]!="GET" && first[0]!="POST") || !first[1].StartsWith(prefix,StringComparison.Ordinal))
            return null;
        bool seenHost=false,seenOrigin=false;
        for(int i=1;i<lines.Length-2;i++)
        {
            string line=lines[i];
            int colon=line.IndexOf(':');
            if(colon<=0 || Char.IsWhiteSpace(line[0]))return null;
            string key=line.Substring(0,colon).ToLowerInvariant();
            string value=line.Substring(colon+1).Trim();
            if(key=="host") { if(seenHost || value!=host)return null; seenHost=true; }
            if(key=="origin") { if(seenOrigin || value!="http://"+host)return null; seenOrigin=true; }
            if(key=="transfer-encoding" || (key=="content-length" && value!="0"))return null;
        }
        return seenHost ? first[0]+" "+first[1].Substring(prefix.Length) : null;
    }

    private string Signal(string path)
    {
        lock(gate)
        {
            if(path!="GET status" && path!="POST start" && path!="POST end" && path!="POST lost")return null;
            if(disposed || phase==Phase.Ended || phase==Phase.Lost)return "stop";
            if(path=="POST lost") { phase=Phase.Lost; picked.TrySetResult(false); }
            else if(path=="POST end") { if(phase!=Phase.Watching)return null; phase=Phase.Ended; }
            else
            {
                lastSignal=elapsed.ElapsedMilliseconds;
                if(path=="POST start") { phase=Phase.Watching; picked.TrySetResult(true); }
            }
            return "ok";
        }
    }

    private static void Reply(NetworkStream stream,string status,string text,bool html=false)
    {
        var body=Encoding.UTF8.GetBytes(text);
        var header=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nConnection: close\r\n"+
            "Content-Type: "+(html?"text/html":"text/plain")+"; charset=utf-8\r\n"+
            "Content-Length: "+body.Length+"\r\nCache-Control: no-store\r\n"+
            "X-Content-Type-Options: nosniff\r\nReferrer-Policy: origin\r\n"+
            "Cross-Origin-Resource-Policy: same-origin\r\nContent-Security-Policy: frame-ancestors 'none'\r\n\r\n");
        stream.Write(header,0,header.Length);
        stream.Write(body,0,body.Length);
    }
    public void Dispose()
    {
        lock(gate)
        {
            if(disposed)return;
            disposed=true;
            picked.TrySetResult(false);
            if(timer!=null)timer.Dispose();
            // Let a still-open helper see "stop" on its next heartbeat.
            if (phase==Phase.Watching || phase==Phase.Waiting)
                Task.Delay(3500).ContinueWith(_=>listener.Stop());
            else listener.Stop();
        }
    }
}
