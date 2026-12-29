using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Graphics.Capture;

// No screen or microphone access in this fixture.
namespace Windows.Graphics.Capture { internal sealed class GraphicsCaptureItem { public string DisplayName="星海探险"; } }
internal sealed class PetCapture : IDisposable {
    internal bool Closed {get{return false;}}
    internal PetCapture(GraphicsCaptureItem item){}
    internal static Task<GraphicsCaptureItem> Choose(IntPtr window){return Task.FromResult(new GraphicsCaptureItem());}
    internal static Task<string> Event(Bitmap b,bool game){return Task.FromResult("goal");}
    internal Task<Bitmap> Sample(){
        var b=new Bitmap(704,396);
        using(var g=Graphics.FromImage(b))
        using(var f=new Font("Microsoft YaHei UI",32,FontStyle.Bold,GraphicsUnit.Pixel)){
            g.Clear(Color.MidnightBlue);g.FillRectangle(Brushes.DarkSlateBlue,35,39,634,310);
            g.DrawString("星海探险 · 任务完成",f,Brushes.Gold,61,70);
            g.DrawString("收集星星   5 / 5",f,Brushes.White,62,153);
            for(int i=0;i<5;i++)g.FillEllipse(Brushes.Orange,69+100*i,236,54,54);
        }
        return Task.FromResult(b);
    }
    public void Dispose(){}
}
internal static class PetSpeechCheck {
    [STAThread] static int Main(){
        Application.EnableVisualStyles();
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        string data=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-pet");
        Directory.CreateDirectory(data);
        File.WriteAllLines(Path.Combine(data,"voice.txt"),new[]{"11","100"});
        int count=0;string last="";
        var clock=Stopwatch.StartNew();
        using(var f=new PetTogether("小铃",x=>{last=x.Text;count++;Console.WriteLine(last);},()=>{})){
            f.Show();
            var sound=f.Controls.OfType<ComboBox>().Single(b=>b.AccessibleName=="语音陪伴");
            if(sound.SelectedIndex!=1||f.MicEnabled||sound.Items.Count!=3)return 2;
            var pace=f.Controls.OfType<ComboBox>().Single(b=>b.AccessibleName=="语速");
            if(f.Controls.OfType<ComboBox>().Any(b=>b.AccessibleName=="语音引擎"||b.AccessibleName=="音色"))return 10;
            if(!f.Controls.OfType<Label>().Any(b=>b.Text=="本地语音")||pace.SelectedIndex!=1)return 11;
            pace.SelectedIndex=2;
            using(var prefs=new PetSpeech(f,(kind,text)=>{}))if(prefs.Speed!=2)return 12;
            pace.SelectedIndex=1;
            if(File.ReadAllText(Path.Combine(data,"voice.txt"))!="100")return 13;
            Console.WriteLine("PASS: single voice, speed migration and persistence.");
            var demo=f.Controls.OfType<Button>().Single(b=>b.Text=="试听声音");
            demo.PerformClick();
            if(demo.Text!="停止试听"||f.Active||f.MicEnabled)return 15;
            demo.PerformClick();
            if(demo.Text!="试听声音")return 16;
            Console.WriteLine("PASS: preview toggle without mic");
            sound.SelectedIndex=2;
            if(!f.MicEnabled||f.Active||f.Badge!="")return 3;
            using(var image=new Bitmap(f.Width,f.Height)){
                f.DrawToBitmap(image,new Rectangle(Point.Empty,f.Size));
                image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pet-speech.png"));
            }
            f.Controls.OfType<Button>().Single(b=>b.Text=="选择共享画面").PerformClick();
            string badge="-";int plays=0;
            while(clock.ElapsedMilliseconds<100000){
                Application.DoEvents();Thread.Sleep(15);
                if(f.Badge!=badge){
                    badge=f.Badge;
                    Console.WriteLine(clock.ElapsedMilliseconds+" "+badge);
                    if(badge=="说话中")plays++;
                    if(f.Controls.OfType<Label>().Any(l=>l.Text.Contains("切回经典")||l.Text.Contains("暂不可用")))return 23;
                }
                if(plays==2&&badge=="聆听中")break;
                if(!f.Active||!f.MicEnabled)break;
            }
            foreach(var label in f.Controls.OfType<Label>())Console.WriteLine(label.Text);
            if(plays!=2||count!=2||badge!="聆听中"||(!last.Contains("五")&&!last.Contains("5")))return 4;
            f.Notice(true);if(f.Badge!="")return 5;
            f.MuteMic();if(f.MicEnabled)return 6;
            f.TogglePause();if(f.Active||!f.Paused||f.Controls.OfType<Label>().Any(l=>l.Text.StartsWith("你说")))return 7;
            f.Stop();f.Close();
        }
        Console.WriteLine("PASS: offline screen -> speech -> VAD -> Mandarin -> visual reply -> speech, alert, mute, pause and stop.");
        return 0;
    }
}
