using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Threading;

internal static class PetVisionCheck {
    private static byte[] Scene(string title,string subtitle,int count){
        using(var b=new Bitmap(704,396))
        using(var g=Graphics.FromImage(b))
        using(var font=new Font("Microsoft YaHei UI",32,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var body=new Font("Microsoft YaHei UI",24,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var ms=new MemoryStream()){
            g.Clear(Color.MidnightBlue);
            g.FillRectangle(Brushes.DarkSlateBlue,35,39,634,310);
            g.DrawString(title,font,Brushes.Gold,61,70);
            g.DrawString(subtitle,body,Brushes.White,62,153);
            for(int i=0;i<5;i++)g.FillEllipse(i<count?Brushes.Orange:Brushes.SlateGray,69+100*i,236,54,54);
            b.Save(ms,ImageFormat.Jpeg);return ms.ToArray();
        }
    }
    static int Main(string[] args){
        var service=new PetVision(args[0]);
        try{
            using(service){
                var watch=Stopwatch.StartNew();
                var token=CancellationToken.None;
                var a=Scene("星海探险 · 任务进度","收集星石   2 / 5",2);
                var b=Scene("星海探险 · 任务完成","收集星石   5 / 5",5);
                var c=Scene("山间厨房 · 第三集","接着把土豆切成小块，下锅煮十分钟。",1);
                string first=PetLocalAI.Look(0,"local",true,b,token,service,a,"","我刚才做完了什么？前后数字变了多少？","",false,"小铃");
                Console.WriteLine("game ({0} ms): {1}",watch.ElapsedMilliseconds,first);
                watch.Restart();
                string second=PetLocalAI.Look(0,"local",false,c,token,service,null,"我：我刚才忘记看计时器了。","现在要煮什么，煮多久？","",false,"小铃");
                Console.WriteLine("video ({0} ms): {1}",watch.ElapsedMilliseconds,second);
                watch.Restart();
                string third=PetLocalAI.Look(0,"local",false,c,token,service,null,"我：我不太会做饭。\n她："+second,"","",true,"小铃");
                Console.WriteLine("repeat ({0} ms): {1}",watch.ElapsedMilliseconds,third);
                if(!first.Contains("星")||!second.Contains("土豆")||(!second.Contains("十")&&!second.Contains("10")))return 2;
            }
            return service.Running?3:0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
