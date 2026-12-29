using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

internal static class PetHubCheck
{
    private static string folder=AppDomain.CurrentDomain.BaseDirectory;
    private static void Assert(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    private static void Wait(Func<bool> ready,string label,int milliseconds=8500){
        var end=DateTime.UtcNow.AddMilliseconds(milliseconds);
        while(!ready()){
            if(DateTime.UtcNow>end)throw new TimeoutException(label);
            Application.DoEvents();Thread.Sleep(15);
        }
    }
    private static void Shot(Form form,string name){
        using(var image=new Bitmap(form.Width,form.Height)){
            form.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));
            var start=form.PointToScreen(Point.Empty);
            using(var client=image.Clone(new Rectangle(start.X-form.Left,start.Y-form.Top,form.ClientSize.Width,form.ClientSize.Height),image.PixelFormat))
                client.Save(Path.Combine(folder,name+".png"),ImageFormat.Png);
        }
    }
    private static Button Button(Form form,string caption){return form.Controls.OfType<Button>().Single(b=>b.Visible&&b.Text==caption);}
    [STAThread]
    private static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException+=(sender,arg)=>{
            var error=arg.ExceptionObject as Exception;
            if(error==null)return;
            Console.WriteLine(error.GetType().Name);Console.WriteLine(error.Message);
            Console.WriteLine(error.StackTrace);
        };
        try { Run();return 0; }
        catch(Exception ex){Console.WriteLine(ex.GetType().FullName);Console.WriteLine(ex.Message);Console.WriteLine(ex.StackTrace);return 1;}
    }
    private static T Active<T>() where T:Form {return Application.OpenForms.OfType<T>().FirstOrDefault(f=>f.Visible);}
    private static void CheckCompanion(PetLinks links){
        var old=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<PetRule>("{\"AskReply\":true,\"Name\":\"微信\",\"Kind\":\"flash\",\"Template\":\"新消息\",\"Pose\":\"wave\",\"Seconds\":5}");
        Assert(old.Notice("微信",false).text=="新消息","Existing flash notice lost");
        using(var pet=new PetWindow(()=>{},()=>{},()=>{},()=>{},()=>{},()=>{},s=>{},()=>{})){
            Assert(!pet.ContextMenuStrip.Items.Cast<ToolStripItem>().Any(x=>x.Text.Contains("回复")),"Reply menu remained");
        }
        PetCue last=null;
        using(var view=new PetTogether("小铃",x=>last=x,()=>{})){
            view.Show();Shot(view,"pet-together");
            PetCapture.CheckDevice(view.Handle);
            Console.WriteLine("PASS: Windows picker initialization, D3D11 device, frame pool and synthetic BGRA.");
            Assert(!view.Active&&!view.Paused&&!Button(view,"停止").Enabled,"Screen should be off");
            Button(view,"体验互动").PerformClick();
            Assert(last!=null&&last.Pose=="star"&&!view.Active,"Demo should be synthetic");
            Shot(view,"pet-together-demo");
            var boxes=view.Controls.OfType<ComboBox>().ToArray();
            boxes.Single(b=>b.AccessibleName=="陪伴模式").SelectedIndex=1;
            Button(view,"体验互动").PerformClick();Assert(last.Pose=="wave"&&last.Text.Contains("片尾"),"Video ending");
            boxes.Single(b=>b.AccessibleName=="画面分析方式").SelectedIndex=1;
            Assert(!Button(view,"选择共享画面").Enabled,"AI without a model");
            Shot(view,"pet-together-model");view.Close();
        }
        var scene=new PetScene();
        using(var b=new Bitmap(200,120))
        using(var g=Graphics.FromImage(b)){
            g.Clear(Color.RoyalBlue);
            Assert(scene.Observe(b,false,"",0,45,false)==null&&scene.ShouldLook,"No filler about colors");
            Assert(scene.Observe(b,false,"",1000,45,false)==null,"Cooldown");
            g.Clear(Color.White);
            Assert(scene.Observe(b,false,"",2000,45,true)!=null&&scene.ShouldLook,"Manual reaction");
            Assert(scene.Observe(b,true,PetScene.Keyword("胜 利！"),3000,45,false).Pose=="star","Win detection");
            Assert(scene.Observe(b,true,"win",4000,45,false)==null,"Result dedup");
            var moment=new PetScene();
            Assert(moment.Observe(b,true,"queue",0,15,false)!=null,"Queue");
            var ready=moment.Observe(b,true,"ready",18000,15,false);
            Assert(ready!=null&&ready.Text.Contains("排到了"),"Match transition");
            moment.Observe(b,true,"loss",34000,15,false);
            Assert(moment.Observe(b,true,"win",52000,15,false).Text.Contains("前面"),"Win after loss");
            Assert(moment.Observe(b,true,"",120000,15,false)==null&&!moment.ShouldLook,"Still screen");
            moment.Remember("她","刚刚排到了！");
            Assert(!moment.CanSay("刚刚排到了。")&&moment.CanSay("现在该选谁？"),"Suppress repetition");
            moment.Remember("她","土豆切块，下锅煮十分钟。");
            Assert(!moment.CanSay("土豆切块煮十分钟，步骤写得挺清楚。"),"Paraphrase suppression");
            Assert(PetScene.Keyword("正在匹配 00:21")=="queue"&&PetScene.Keyword("下集预告",false)=="ending","OCR");
            Assert(PetScene.Keyword("不要放弃胜利")=="","Do not infer a win from arbitrary text");
        }
        Console.WriteLine("PASS: notice-only migration, opt-in UI, demo, game cues, manual video reaction and rate limit.");
    }
    private static void Run()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        string data=Path.Combine(folder,"hub-test-"+Guid.NewGuid().ToString("N"));
        string watch=Path.Combine(data,"下载");
        Directory.CreateDirectory(watch);
        var sent=new List<PetRequest>();
        using(var links=new PetLinks(data,q=>{sent.Add(q);return true;}))
        using(var panel=new PetPanel(()=>{},()=>{},()=>{},b=>{},x=>{},n=>{},()=>{},links,()=>{},()=>{}){Opacity=0,ShowInTaskbar=false}){
            panel.RefreshStatus("小铃",true,true,true,"",100,false);
            panel.Show();Shot(panel,"pet-home-together");Button(panel,"应用连接").PerformClick();Shot(panel,"hub-main");
            Assert(panel.Controls.OfType<LinkTile>().Count(b=>b.Visible)==6,"Missing tiles");
            Button(panel,"高级接入").PerformClick();Shot(panel,"hub-advanced");Button(panel,"返回连接").PerformClick();
            using(var e=new PetEditor(links,"break",null){Opacity=0,ShowInTaskbar=false}){
                e.Show();Shot(e,"hub-break");
                e.Controls.OfType<ComboBox>().Single(b=>b.AccessibleName=="触发条件").SelectedIndex=1;
                Shot(e,"hub-battery");Button(e,"试发气泡").PerformClick();
                Assert(sent.Count==1&&sent[0].text.Contains("20%")&&links.Items.Count==0,"Battery preview");
                e.Close();sent.Clear();
            }
            using(var e=new PetEditor(links,"file",null){Opacity=0,ShowInTaskbar=false}){
                e.Show();e.TestFolder(watch);Shot(e,"hub-editor");e.TestSave();
            }
            Assert(links.Items.Count==1,"Create");
            panel.TestSection(2);panel.TestRow(2);Assert(!links.Items[0].Enabled,"Pause");
            using(var again=new PetLinks(data,q=>false))Assert(again.Items.Count==1&&!again.Items[0].Enabled,"Persistence");
            panel.TestRow(2);
            Wait(()=>links.Items[0].Status=="监视中","Folder failed");
            Shot(panel,"hub-saved");
            var sample=Path.Combine(watch,"小铃测试.pdf");
            File.WriteAllText(sample+".crdownload","demo");File.Move(sample+".crdownload",sample);
            Wait(()=>sent.Count==1,"No automatic file notification",12000);
            Assert(sent[0].type=="rule"&&sent[0].text.Contains("小铃测试.pdf")&&sent[0].pose=="star","Wrong reminder");
            File.Delete(sample);
            var copy=links.Items[0].Copy();copy.Id="copy";
            Assert(links.Save(copy)!=null&&links.Items.Count==1,"Duplicate rule");
            copy=links.Items[0].Copy();copy.Template="新文件 · {详情}";
            Assert(links.Save(copy)==null&&links.Items.Count==1,"Edit");
            panel.TestRow(0);Assert(sent.Last().text=="新文件 · 方案.pdf","Preview");
            Assert(links.Delete(links.Items[0])==null&&links.Items.Count==0,"Remove");
            using(var again=new PetLinks(data,q=>false))Assert(again.Items.Count==0,"Delete persistence");
            Shot(panel,"hub-empty");
            using(var ai=new PetChat(links,"小铃"){Opacity=0,ShowInTaskbar=false}){
                PetLocalAI.Stub=(request,bytes)=>new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
                    bytes==null?"{\"data\":[{\"id\":\"本机模拟\"}]}":"{\"choices\":[{\"message\":{\"content\":\"星星送给你。\"}}]}"));
                ai.Show();Shot(ai,"hub-ai");Button(ai,"连接").PerformClick();
                Wait(()=>Button(ai,"发送").Enabled,"Connect");
                ai.Controls.OfType<TextBox>().Single(x=>!x.ReadOnly).Text="晚上好";
                Button(ai,"发送").PerformClick();
                Wait(()=>sent.Last().text=="星星送给你。"&&Button(ai,"发送").Enabled,"Chat");
                Application.DoEvents();
                Assert(ai.Controls.OfType<TextBox>().Single(x=>x.ReadOnly).Text.Contains("星星送给你。"),"Reply transcript");
                Shot(ai,"hub-reply");ai.Hide();Application.DoEvents();
            }
            CheckCompanion(links);
            Console.WriteLine("Closing hub");panel.Close();
        }
        File.Delete(Path.Combine(data,"pet-links.json"));Directory.Delete(watch);Directory.Delete(data);
        using(var host=new PetHost()){
            var timing=new PetRequest{type="sync",session="check",enabled=true,visible=true,pose="idle",text="计时中"};
            Assert(host.InjectForCheck(timing).rendered,"Layered pet presentation");
            var alert=new PetRequest{type="rule",source="音乐",pose="music",text="正在播放 · 夜空里最亮的星，给正在认真工作的你",seconds=8};
            var heard=host.InjectForCheck(alert);
            Assert(heard.pose=="music"&&heard.rendered,"Pet rule pose");
            timing.pose="ring";timing.text="起身活动";
            var ringing=host.InjectForCheck(timing);
            Assert(ringing.pose=="ring"&&ringing.text=="起身活动","Time priority");
            var simulation=new PetRule{Id="preview",Name="微信",Kind="flash",Pose="wave",Template="有新提示",Seconds=5};
            var waiting=simulation.Notice("",true);waiting.type="rule";host.InjectForCheck(waiting);
            Assert(host.InjectForCheck(timing).pose=="ring","Flash interrupted alarm");
            timing.pose="idle";timing.text="";
            Assert(host.InjectForCheck(timing).pose=="music","Pending item not restored");
            Assert(!host.InjectForCheck(new PetRequest{type="detach",session="check"}).connected,"Detach");
            host.Dispose(); // ApplicationContext cleanup followed by the using block.
        }
        Console.WriteLine("PASS: real host with isolated timing messages, layered pet, interrupted rule, alarm priority, resumption and disconnect.");
        Console.WriteLine("PASS: hub, editor, preview, pause, resume, restore, real folder event, edit, remove, mock AI conversation and pet bubble.");
    }
}
