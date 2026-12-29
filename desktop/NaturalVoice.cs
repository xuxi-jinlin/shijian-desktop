using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using NAudio.Wave;

// One private synthesis worker per active voice host. Input is text only.
// The child has no microphone, screen, or socket interface.
internal static class NaturalVoice
{
    private static Process child;
    private static BinaryReader output;
    private static IntPtr job;

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr security,string name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr handle,int kind,IntPtr info,uint size);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr handle,IntPtr process);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    private static void Own(){
        // x64 JOBOBJECT_EXTENDED_LIMIT_INFORMATION, terminate on host exit.
        job=CreateJobObject(IntPtr.Zero,null);
        if(job==IntPtr.Zero)throw new IOException();
        IntPtr info=Marshal.AllocHGlobal(144);
        try{
            Marshal.Copy(new byte[144],0,info,144);
            Marshal.WriteInt32(info,16,0x2000);
            if(!SetInformationJobObject(job,9,info,144)||!AssignProcessToJobObject(job,child.Handle))
                throw new IOException();
        }finally{Marshal.FreeHGlobal(info);}
    }
    internal static void Stop(){
        if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}
        if(child!=null){
            try{if(!child.HasExited)child.Kill();}catch(Exception){}
            child.Dispose();child=null;
        }
        if(output!=null){output.Dispose();output=null;}
    }
    private static Timer Deadline(int ms){
        var p=child;
        return new Timer(delegate{try{if(!p.HasExited)p.Kill();}catch(Exception){}},null,ms,Timeout.Infinite);
    }
    internal static void Prepare(){
        if(child!=null&&!child.HasExited)return;
        Stop();
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"studio");
        string python=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"VoiceStudio\runtime\project\.venv\Scripts\python.exe");
        var start=new ProcessStartInfo(python,"-I -B -u studio_voice.py"){
            WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        child=Process.Start(start);
        try{
            Own();
            child.ErrorDataReceived+=delegate{};child.BeginErrorReadLine();
            output=new BinaryReader(child.StandardOutput.BaseStream);
            using(Deadline(45000)){
                if(output.ReadInt32()!=5||Encoding.ASCII.GetString(output.ReadBytes(5))!="READY")throw new IOException();
            }
        }catch{Stop();throw;}
    }
    private static void Stream(string text,int rate,Action<byte[]> onData){
        Prepare();
        using(Deadline(60000)){
            child.StandardInput.WriteLine(rate+" "+Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));
            child.StandardInput.Flush();
            int total=0;
            for(;;){
                int count=output.ReadInt32();
                if(count==0&&total>1000)break;
                if(count<=0||count>256000||count%2!=0||(total+=count)>96000*40)throw new InvalidDataException();
                var chunk=output.ReadBytes(count);
                if(chunk.Length!=count)throw new EndOfStreamException();
                onData(chunk);
            }
        }
    }
    internal static float[] Samples(string text,int rate){
        using(var pcm=new MemoryStream()){
            Stream(text,rate,b=>pcm.Write(b,0,b.Length));
            byte[] data=pcm.ToArray();
            float[] x=new float[data.Length/2];
            for(int i=0;i<x.Length;i++)x[i]=BitConverter.ToInt16(data,i*2)/32768f;
            return x;
        }
    }
    internal static void Play(string text,int rate,Action playing){
        var queue=new BufferedWaveProvider(new WaveFormat(48000,16,1)){
            BufferDuration=TimeSpan.FromSeconds(41),ReadFully=true
        };
        using(var player=new WaveOutEvent{DesiredLatency=120}){
            bool started=false;
            player.Init(queue);
            Stream(text,rate,delegate(byte[] pcm){
#if SPEECH_TEST
                Array.Clear(pcm,0,pcm.Length);
#endif
                queue.AddSamples(pcm,0,pcm.Length);
                if(!started){player.Play();started=true;playing();}
            });
            var clock=Stopwatch.StartNew();
            while(queue.BufferedBytes>0){
                if(player.PlaybackState!=PlaybackState.Playing||clock.ElapsedMilliseconds>42000)throw new IOException();
                Thread.Sleep(20);
            }
            Thread.Sleep(160);player.Stop();
        }
    }
}
