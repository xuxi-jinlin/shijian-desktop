using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Threading;
internal static class PetTogetherCheck{
    [STAThread] static int Main(){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        PetCue last=null;
        using(var form=new PetTogether("小铃",x=>last=x,()=>{})){
            form.Show();
            if(form.Controls.OfType<ComboBox>().Single(x=>x.AccessibleName=="画面分析方式").SelectedIndex!=3)throw new Exception("Model not detected");
            var button=form.Controls.OfType<Button>().Single(b=>b.Text=="体验互动");
            for(int i=0;i<2;i++){
                last=null;
                form.Controls.OfType<ComboBox>().Single(x=>x.AccessibleName=="陪伴模式").SelectedIndex=i;
                button.PerformClick();
                var end=DateTime.UtcNow.AddSeconds(100);
                while(!button.Visible&&DateTime.UtcNow<end){Application.DoEvents();Thread.Sleep(15);}
                if(last==null||form.Active||form.Paused)throw new Exception("Demo failed");
                Console.WriteLine(last.Text);
                using(var bmp=new Bitmap(form.Width,form.Height)){
                    form.DrawToBitmap(bmp,new Rectangle(Point.Empty,form.Size));
                    var at=form.PointToScreen(Point.Empty);
                    using(var image=bmp.Clone(new Rectangle(at.X-form.Left,at.Y-form.Top,form.ClientSize.Width,form.ClientSize.Height),bmp.PixelFormat))
                        image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"vision-demo-"+i+".png"),ImageFormat.Png);
                }
                if(i==0&&!last.Text.Contains("星")&&!last.Text.Contains("5"))return 2;
                if(i==1&&!last.Text.Contains("土豆"))return 3;
            }
        }
        return 0;
    }
}
