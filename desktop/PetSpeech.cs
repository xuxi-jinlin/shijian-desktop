using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

// Only the screen-companion window owns this worker. No network or audio files.
internal sealed class PetSpeech : IDisposable
{
#if SPEECH_TEST
    private static readonly string folder=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\..\desktop\release\voice"));
    private static readonly string exe=Path.Combine(folder,"VoiceFixture.exe");
#else
    private static readonly string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice");
    private static readonly string exe=Path.Combine(folder,"PetVoiceHost.exe");
#endif
    internal static bool Installed {get{
        foreach(string part in new[]{"PetVoiceHost.exe","sherpa-onnx.dll","sherpa-onnx-c-api.dll","onnxruntime.dll","NAudio.dll",
            "studio/studio_voice.py","studio/dialogue.wav","studio/reference.txt","asr/model.int8.onnx","asr/tokens.txt","silero_vad.onnx"})
            if(!File.Exists(Path.Combine(folder,part)))return false;
        return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"VoiceStudio\runtime\project\.venv\Scripts\python.exe")) &&
            File.Exists(Path.Combine(Environment.GetEnvironmentVariable("VOICESTUDIO_HOME") ?? @"D:\VoiceStudio", @"resources\omnivoice\__init__.py"));
    }}
    internal static readonly int[] Rates={85,100,115};
#if CHECK_PREVIEW
    private const string Data="test-pet";
#else
    private const string Data="本地数据";
#endif
    private static readonly string preferences=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Data,"voice.txt");
    internal int Speed {get;private set;}
    private readonly Control ui;
    private readonly Action<string,string> message;
    private Process host;
    internal bool Speaking {get;private set;}
    internal bool Listening {get;private set;}
    internal bool Hearing {get;private set;}
    internal PetSpeech(Control owner,Action<string,string> handler){
        ui=owner;message=handler;Speed=1;
        try{
            var lines=File.ReadAllLines(preferences);
            // Legacy preferences stored the rate on the second line.
            int rate;
            if(lines.Length>0 && int.TryParse(lines[lines.Length>1?1:0],out rate)
                && Array.IndexOf(Rates,rate)>=0)Speed=Array.IndexOf(Rates,rate);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal bool Configure(int speed){
        if(speed<0||speed>=Rates.Length)return false;
        Dispose();Speed=speed;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(preferences));
            File.WriteAllText(preferences,Rates[speed].ToString());
            return true;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return false;
    }
    private void Post(Process origin,string line){
        try{
            ui.BeginInvoke((Action)delegate{
                if(origin!=host||ui.IsDisposed||ui.Disposing)return;
                if(line==null||line=="ERROR"||line=="MIC_ERROR"){
                    Dispose();message(line??"ERROR","");return;
                }
                if(line=="DONE")Speaking=false;
                if(line=="TALK"||line=="DECODING"||line=="LISTENING"||line=="EMPTY"||line.StartsWith("HEARD ")){
                    if(!Listening)return;
                    Hearing=line=="TALK"||line=="DECODING";
                    if(line=="EMPTY"||line.StartsWith("HEARD "))Listening=false;
                    if(line.StartsWith("HEARD ")){
                        try{message("HEARD",Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(6))));}
                        catch(FormatException){message("EMPTY","");}
                        return;
                    }
                }
                message(line,"");
            });
        }catch(InvalidOperationException){}
    }
    private void Send(string command){
        try{
            if(host==null){
                var p=host=new Process{StartInfo=new ProcessStartInfo(exe,"--pipe "+Rates[Speed]){
                    WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
                }};
                p.OutputDataReceived+=(s,e)=>Post(p,e.Data);
                p.ErrorDataReceived+=delegate{}; // do not persist transcripts or diagnostics
                p.Start();p.BeginOutputReadLine();p.BeginErrorReadLine();
            }
            host.StandardInput.WriteLine(command);host.StandardInput.Flush();
        }catch(Exception){Dispose();message("ERROR","");}
    }
    internal void Prepare(){Send("PREP");}
    internal void Say(string text){
        if(Speaking||String.IsNullOrWhiteSpace(text))return;
        Listening=Hearing=false;Speaking=true;
        Send("SAY "+Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));
    }
    internal void Listen(){
        if(Speaking||Listening)return;
        Listening=true;Send("LISTEN");
    }
    internal void Hold(){
        if(!Listening)return;
        Listening=Hearing=false;Send("HOLD");
    }
    public void Dispose(){
        var p=host;host=null;Speaking=Listening=Hearing=false;
        if(p==null)return;
        try{if(!p.HasExited)p.Kill();}catch(Exception){}
        p.Dispose();
    }
}
