using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Media;
using System.Reflection;

// Both windows use the same cutouts. Load and decode sheets only once per process.
internal static class PetArt
{
    internal static readonly string[] Poses = { "idle","sleep","ring","wave","pat","star","tea","music" };
    private static readonly Bitmap[] sheets = new Bitmap[2];
    internal static Bitmap Image(string name)
    {
        using (var data=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var image=new Bitmap(data)) return new Bitmap(image);
    }
    internal static Bitmap[] Load(int size)
    {
        var frames = new Bitmap[8];
        for(int n=0;n<2;n++) {
            var sheet=sheets[n]??(sheets[n]=Image(n==0?"pet.png":"pet-extra.png"));
            int w=sheet.Width/2,h=sheet.Height/2;
            for(int i=0;i<4;i++) {
                var frame=frames[4*n+i]=new Bitmap(size,size,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(frame)) {
                    g.CompositingMode=CompositingMode.SourceCopy;
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                    g.DrawImage(sheet,new Rectangle(0,0,size,size),
                        new Rectangle(i%2*w,i/2*h,w,h),GraphicsUnit.Pixel);
                }
            }
        }
        return frames;
    }
}

// Local play never enters the message queue. Another gesture replaces it immediately.
internal sealed class PetPlay : IDisposable
{
    private static readonly string[][] lines = {
        new[]{"嘿嘿，再摸一下嘛～","头发都被揉乱啦！","好舒服，再靠近一点。","今天的摸摸，收到啦！"},
        new[]{"这颗星星，送给我吗？","抱紧啦，不让它溜走。","分你一半星光！","我会把它放在枕边。"},
        new[]{"好香呀，你也喝一口。","先吹一吹，还有点烫。","我给你留了半杯～","这杯茶，有春天的味道。"},
        new[]{"一起听一小段吧。","这段旋律像星星在跳舞。","跟我一起摇一摇～","这一首，送给你。"}
    };
    private readonly int[] next = new int[4];
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private long until;
    private SoundPlayer song;
    private Stream tune;
    internal string Pose {get;private set;}
    internal string Line {get;private set;}
    internal bool Active {get{return Pose!=null;}}
    internal bool Expired {get{return Active && clock.ElapsedMilliseconds>=until;}}
    internal bool Start(string pose)
    {
        int i=Array.IndexOf(PetArt.Poses,pose)-4;
        if(i<0)return false;
        bool stopSong=pose=="music" && Pose=="music";
        Stop();
        if(stopSong)return true;
        Pose=pose;
        Line=lines[i][next[i]];
        next[i]=(next[i]+1)%lines[i].Length;
        until=clock.ElapsedMilliseconds+(pose=="music"?5650:4100);
        if(pose=="music") {
            try {
                if(song==null) {
                    tune=Assembly.GetExecutingAssembly().GetManifestResourceStream("pet-tune.wav");
                    song=new SoundPlayer(tune);
                    song.Load();
                }
#if !CHECK_PREVIEW
                song.Play();
#endif
            }
            catch(Exception){
#if CHECK_PREVIEW
                throw;
#else
                Line="声音没放出来，先陪你摇一摇～";
#endif
            }
        }
        return true;
    }
    internal void Stop()
    {
        if(Pose=="music" && song!=null)song.Stop();
        Pose=null;Line=null;
    }
    public void Dispose()
    {
        Stop();
        if(song!=null)song.Dispose();
        if(tune!=null)tune.Dispose();
    }
}
