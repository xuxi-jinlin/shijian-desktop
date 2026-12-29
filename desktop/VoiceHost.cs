using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Collections.Concurrent;
using SherpaOnnx;
using NAudio.Wave;

// Standalone x64 worker. Only ASCII commands and base64 UTF-8 text cross
// inherited pipes. Closing the parent's pipe also releases the audio device.
internal static class VoiceHost
{
    private static OfflineRecognizer ears;
    private static int tempo=100;
    private static bool ReadProfile(string[] args){
        return args.Length==1 || (args.Length==2 && int.TryParse(args[1],out tempo)
            && (tempo==85||tempo==100||tempo==115));
    }
    private static VoiceActivityDetector vad;
    private static WaveInEvent mic;
    private static readonly BlockingCollection<Action> work=new BlockingCollection<Action>();
    private static void Emit(string msg){Console.WriteLine(msg);Console.Out.Flush();}
    private static string Encode(string s){return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));}
    private static void LoadEars(){
        if(ears!=null)return;
        var cfg=new OfflineRecognizerConfig();
        cfg.ModelConfig.SenseVoice.Model="asr/model.int8.onnx";
        cfg.ModelConfig.SenseVoice.Language="auto";
        cfg.ModelConfig.SenseVoice.UseInverseTextNormalization=1;
        cfg.ModelConfig.Tokens="asr/tokens.txt";
        cfg.ModelConfig.NumThreads=2;
        ears=new OfflineRecognizer(cfg);
        var v=new VadModelConfig();
        v.SampleRate=16000;v.NumThreads=1;
        v.SileroVad.Model="silero_vad.onnx";v.SileroVad.Threshold=0.55f;
        v.SileroVad.MinSilenceDuration=0.72f;v.SileroVad.MinSpeechDuration=0.27f;
        v.SileroVad.MaxSpeechDuration=15;
        vad=new VoiceActivityDetector(v,24);
    }
    private static string Decode(float[] sound,int rate){
        using(var s=ears.CreateStream()){
            s.AcceptWaveform(rate,sound);
            ears.Decode(s);
            return Regex.Replace(s.Result.Text,@"<\|[^|]*\|>","").Trim();
        }
    }
    private static void CloseMic(){
        var input=mic;mic=null;
        if(input!=null){try{input.StopRecording();}finally{input.Dispose();}}
        if(vad!=null)vad.Reset();
    }
    private static bool talking;
    private static void Input(WaveInEvent source,float[] samples){
        if(source!=mic)return;
        vad.AcceptWaveform(samples);
        if(!vad.IsEmpty()){
            var line=vad.Front().Samples;
            CloseMic();Emit("DECODING");
            string text=Decode(line,16000);
            if(Regex.IsMatch(text,@"[\p{L}\p{N}]"))Emit("HEARD "+Encode(text));
            else Emit("EMPTY");
        }else if(talking!=vad.IsSpeechDetected()){
            talking=!talking;Emit(talking?"TALK":"LISTENING");
        }
    }
#if SPEECH_TEST
    private static int turns;
    private static void Listen(){
        LoadEars();Emit("LISTENING");
        if(turns++!=1)return;
        int rate;
        var x=TestSamples(out rate);
        {
            float[] y=new float[(int)((long)x.Length*16000/rate)+22000];
            for(int n=0;n<y.Length-22000;n++)y[n+3200]=x[(int)((long)n*rate/16000)];
            for(int n=0;n+1024<=y.Length;n+=1024){
                var block=new float[1024];Array.Copy(y,n,block,0,1024);Input(null,block);
            }
        }
    }
#else
    private static void Listen(){
        if(mic!=null)return;
        LoadEars();talking=false;
        var input=mic=new WaveInEvent{DeviceNumber=-1,WaveFormat=new WaveFormat(16000,16,1),BufferMilliseconds=64,NumberOfBuffers=4};
        input.DataAvailable+=(sender,e)=>{
            float[] data=new float[e.BytesRecorded/2];
            for(int i=0;i<data.Length;i++)data[i]=(short)(e.Buffer[2*i]|(e.Buffer[2*i+1]<<8))/32768f;
            work.Add(()=>Input(input,data));
        };
        input.RecordingStopped+=(sender,e)=>work.Add(()=>{if(mic==input){CloseMic();Emit("MIC_ERROR");}});
        input.StartRecording();Emit("LISTENING");
    }
#endif
    private static void Play(string text){
        CloseMic();Emit("SYNTH");
        NaturalVoice.Play(text,tempo,()=>Emit("PLAYING"));
        Thread.Sleep(280);Emit("DONE");
    }
    private static void Command(string cmd){
        if(cmd=="PREP")NaturalVoice.Prepare();
        else if(cmd=="LISTEN")Listen();
        else if(cmd=="HOLD"){CloseMic();Emit("HELD");}
        else if(cmd.StartsWith("SAY ")&&cmd.Length<=2048)Play(Encoding.UTF8.GetString(Convert.FromBase64String(cmd.Substring(4))));
    }
    private static float[] TestSamples(out int rate){
        const string line="我刚才收集了多少颗星星？";
        rate=48000;return NaturalVoice.Samples(line,tempo);
    }
    private static int Check(){
        Console.OutputEncoding=Encoding.UTF8;
        Console.WriteLine("Audio devices in/out: "+WaveIn.DeviceCount+"/"+WaveOut.DeviceCount);
        LoadEars();
        try{
            int rate;
            var x=TestSamples(out rate);
            Console.WriteLine(rate+" Hz, "+x.Length+" samples");
            float[] y=new float[(int)((long)x.Length*16000/rate)+16000];
            for(int n=0;n<y.Length-16000;n++)y[n+3200]=x[(int)((long)n*rate/16000)];
            for(int n=0;n+512<=y.Length;n+=512){
                float[] block=new float[512];Array.Copy(y,n,block,0,512);vad.AcceptWaveform(block);
            }
            vad.Flush();if(vad.IsEmpty())return 2;
            string heard=Decode(vad.Front().Samples,16000);
            Console.WriteLine("TTS -> VAD -> ASR: "+heard);
            return heard.Contains("多少")&&heard.Contains("星")?0:3;
        }finally{NaturalVoice.Stop();}
    }
    private static int Main(string[] args){
        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
        if(!ReadProfile(args))return 1;
        if(args[0]=="--check")return Check();
        if(args[0]!="--pipe"||!Console.IsInputRedirected)return 1;
        new Thread(delegate(){
            for(;;){
                string cmd=Console.ReadLine();
                if(cmd==null)Environment.Exit(0);
                work.Add(()=>Command(cmd));
            }
        }){IsBackground=true}.Start();
        foreach(var op in work.GetConsumingEnumerable()){
            try{op();}catch(Exception){
                bool input=mic!=null;
                try{CloseMic();}catch{}
                Emit(input?"MIC_ERROR":"ERROR");
            }
        }
        return 0;
    }
}
