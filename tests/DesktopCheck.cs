using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class OfficeWindow
{
    private int played=0;
    private static Task<PetReply> CompanionRequest(string type,bool value=false,int arg=0)
    {
        return Task.Run(()=>PetProtocol.Exchange(new PetRequest{type=type,enabled=value,seconds=arg},3200));
    }
    private async Task CheckCli(string text,int expected)
    {
        var info=new System.Diagnostics.ProcessStartInfo(Path.Combine(folder,"PetCheck.exe"),
            "--say \""+text+"\" --from 测试工具 --pose wave --seconds 3") {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=folder,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden
        };
        using(var p=System.Diagnostics.Process.Start(info)) {
            await WaitFor(()=>p.HasExited,"CLI did not return",12000);
            if(p.ExitCode!=expected)throw new Exception("CLI exit code "+p.ExitCode);
        }
    }
    private Form testWatched;
    private volatile int testTabState;
    private WindowWatcher.Candidate selectedSource;
    private BrowserTab chosenTab;
    private bool interruption;
    private string CheckPick(Action ended)
    {
        if(chosenTab!=null) {
            watcher.TrackTab(selectedSource.Handle,chosenTab.Id,ended,offline=>{
                interruption=offline;
                Post(new {type="watchState",token=watchToken,unavailable=offline});
            });
            return chosenTab.Title;
        }
        testWatched=new Form { Text="时笺测试活动",Opacity=0,ShowInTaskbar=false };
        testWatched.Show();
        watcher.Track(testWatched.Handle,ended);
        return testWatched.Text;
    }
    private async Task CheckTabs(string log)
    {
        testWatched=new Form { Text="浏览器测试窗口",Opacity=0,ShowInTaskbar=false };
        testWatched.Show();
        WindowWatcher.PreviewWindow=WindowWatcher.TestBrowser(testWatched.Handle);
        BrowserTabs.Fixture=(handle,names)=>{
            int step=testTabState;
            var result=new System.Collections.Generic.List<BrowserTab>();
            if(step==2)return result;
            if(step==0)result.Add(new BrowserTab{Id="a",Title="项目资料",Index=1,Selected=true});
            if(step!=4)result.Add(new BrowserTab{Id="b",Title=step==0?"线上课程":"课程播放中",Index=result.Count+1,Selected=step!=0});
            result.Add(new BrowserTab{Id="c",Title="线上课程",Index=result.Count+1});
            return result;
        };
        using(var picker=new WatchPicker(null){Opacity=0}) {
            picker.Show();
            picker.Controls.OfType<Button>().Single(b=>b.Text=="浏览器标签页").PerformClick();
            var rows=picker.Controls.OfType<ListBox>().Single();
            await WaitFor(()=>rows.Items.Count==3,"Tab picker missing entries");
            rows.SelectedIndex=1;
            using(var pic=new Bitmap(picker.Width,picker.Height)){
                picker.DrawToBitmap(pic,new Rectangle(0,0,pic.Width,pic.Height));
                pic.Save(Path.Combine(folder,"tab-picker.png"),ImageFormat.Png);
            }
            picker.Controls.OfType<TextBox>().Single().Text="线上";
            if(rows.Items.Count!=2 || rows.SelectedIndex!=0)throw new Exception("Tab search selection");
            picker.Controls.OfType<Button>().Single(b=>b.Text=="确认选择").PerformClick();
            await WaitFor(()=>picker.SelectedTab!=null,"Tab picker validation");
            chosenTab=picker.SelectedTab;selectedSource=picker.Selection;
            if(chosenTab.Id!="b")throw new Exception("Duplicate titles not distinguished");
            picker.Close();
        }
        await view.CoreWebView2.ExecuteScriptAsync(@"(()=>{
            document.querySelector('[data-mode=after]').click();
            document.getElementById('sj-activity-name').value='上网课';
            document.getElementById('sj-followup').value='整理课堂笔记';
            document.querySelector('[data-watch=auto]').click();
            document.getElementById('sj-submit').click();
        })()");
        await WaitFor(()=>watcher.Active && watcher.IsTab,"No tab monitor");
        testTabState=1;
        await Task.Delay(1900);
        if(!watcher.Active || card!=null)throw new Exception("Rename or unrelated close caused alert");
        string title=await view.CoreWebView2.ExecuteScriptAsync("document.getElementById('sj-live-info').title");
        if(!title.Contains("线上课程"))throw new Exception("Selected tab name "+title);
        if((await view.CoreWebView2.ExecuteScriptAsync("localStorage.getItem('shijian.local.preview.v1').includes('线上课程')"))!="false")
            throw new Exception("Tab title persisted");
        testTabState=2;
        await WaitFor(()=>interruption,"Unavailable status");
        if(!watcher.Active || card!=null)throw new Exception("Empty provider triggered reminder");
        testTabState=3;
        await WaitFor(()=>!interruption,"Resume monitoring");
        testTabState=4;
        await WaitFor(()=>!watcher.Active && card!=null,"No tab end alert");
        if(!card.AccessibleDescription.Contains("标签页已关闭")||!card.AccessibleName.Contains("整理课堂笔记"))
            throw new Exception("Wrong tab end message");
        using(var pic=new Bitmap(card.Width,card.Height)){
            card.DrawToBitmap(pic,new Rectangle(0,0,pic.Width,pic.Height));
            pic.Save(Path.Combine(folder,"tab-reminder.png"),ImageFormat.Png);
        }
        card.Controls.OfType<Button>().Single(b=>b.Text=="知道了").PerformClick();
        await Task.Delay(480);
        if(card!=null || tasks.Count!=0)throw new Exception("Tab end did not sync");
        testWatched.Close();
        BrowserTabs.Fixture=null;WindowWatcher.PreviewWindow=null;
        File.AppendAllText(log,"Tab picker, title search, duplicate tabs, provider loss, recovery and single alert OK (fixture)\n");
    }
    private async Task WaitFor(Func<bool> ready, string message, int ms=7500)
    {
        var end=DateTime.UtcNow.AddMilliseconds(ms);
        while(!ready()){
            if(DateTime.UtcNow>end) throw new Exception(message);
            await Task.Delay(40);
        }
    }
    private async Task CheckPreview()
    {
        string log=Path.Combine(folder,"check.log");
        File.WriteAllText(log,"Loading local app\n");
        await WaitFor(()=>view.CoreWebView2.Source=="https://shijian.example/index.html", "no navigation");
        await Task.Delay(550);
        string reset=@"localStorage.clear();location.reload();";
        await view.CoreWebView2.ExecuteScriptAsync(reset);
        await Task.Delay(700);
        string ready=await view.CoreWebView2.ExecuteScriptAsync("document.getElementById('sj-desktop')?.getAttribute('aria-checked')");
        if(ready!="\"true\"" || !desktop || !sound) throw new Exception("Failed initial desktop state "+ready+" "+desktop+" "+sound);
        await WaitFor(()=>pet.Connected && pet.Visible && pet.Last!=null && pet.Last.rendered,"Independent pet missing",50000);
        int petId=pet.Last.process;
        if(petId==System.Diagnostics.Process.GetCurrentProcess().Id) throw new Exception("Pet must be a separate process");
        await CompanionRequest("testAllow",true);
        await CompanionRequest("testZoom",false,100);
        var shot=await CompanionRequest("snapshot");
        if(shot==null || !shot.ok || !shot.connected)throw new Exception("Pet controls missing");
        var appsShot=await CompanionRequest("snapshotApps");
        if(appsShot==null||!appsShot.ok)throw new Exception("Cannot open app connections");
        var newLink=await CompanionRequest("testLinks");
        if(newLink==null||!newLink.ok)throw new Exception("Rule editor not working");
        for(int i=0;i<30;i++){
            var listening=await CompanionRequest("testListening");
            if(listening!=null&&listening.ok)break;
            if(i==29)throw new Exception("Folder listener did not start");
            await Task.Delay(150);
        }
        string name="样稿"+Guid.NewGuid().ToString("N").Substring(0,6)+".pdf";
        string file=Path.Combine(folder,"test-pet","downloads",name);
        File.WriteAllText(file+".crdownload","Test file for companion");
        File.Move(file+".crdownload",file);
        await WaitFor(()=>pet.Last!=null&&pet.Last.pose=="star"&&pet.Last.text.Contains(name),"No folder reminder",14000);
        var removed=await CompanionRequest("testRemove");
        if(removed==null||!removed.ok)throw new Exception("Remove rule failed");
        File.Delete(file);
        await WaitFor(()=>pet.Last!=null&&pet.Last.pose!="star","Folder reminder did not clear");
        File.AppendAllText(log,"Rule editor, pause/resume, persistence, download rename, desktop reminder and removal OK\n");
        var gestures=new[]{"pat","star","tea","music"};
        for(int i=0;i<4;i++){
            var gesture=await CompanionRequest("testPlay",false,i);
            if(gesture==null||!gesture.rendered||gesture.pose!=gestures[i])throw new Exception("Home action "+gestures[i]);
        }
        var stopSong=await CompanionRequest("testMusic");
        if(stopSong==null || stopSong.pose=="music")throw new Exception("Music still playing");
        var nap=await CompanionRequest("testRest");
        if(nap==null || nap.pose!="sleep")throw new Exception("Quiet rest");
        var pat=await CompanionRequest("testPat");
        var secondPat=await CompanionRequest("testPat");
        if(pat==null||secondPat==null||pat.pose!="pat"||pat.text==secondPat.text)throw new Exception("Wake or repeat response");
        var big=await CompanionRequest("testZoom",false,150);
        var small=await CompanionRequest("testZoom",false,70);
        if(big==null||small==null||!big.rendered||!small.rendered||big.width<=shot.width||small.width>=shot.width)
            throw new Exception("Companion zoom");
        await CompanionRequest("testZoom",false,100);
        var found=await CompanionRequest("testRecenter");
        if(found==null||!found.rendered||!found.visible||found.width!=shot.width)throw new Exception("Find companion");
        File.AppendAllText(log,"Home, connections, four interactive poses, music stop, rest, wake, varied replies, zoom and restore position OK\n");
        using(var stream=File.Create(Path.Combine(folder,"main.png")))
            await view.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png,stream);
        SetFloating(false);await WaitFor(()=>pet.Connected && !pet.Visible,"Hide pet");
        SetFloating(true);await WaitFor(()=>pet.Visible && pet.Last.rendered,"Show pet");
        await CompanionRequest("testToggle");
        await WaitFor(()=>!pet.Wanted && !pet.Visible,"Hide from pet");
        await CompanionRequest("testToggle");
        await WaitFor(()=>pet.Wanted && pet.Visible,"Show from pet");
        await CheckCli("文件已导出",0);
        await WaitFor(()=>pet.Last!=null&&pet.Last.text.Contains("文件已导出")&&pet.Last.pose=="wave","CLI to pet");
        if(pet.Last.process!=petId)throw new Exception("Duplicate pet instance");
        await CompanionRequest("testAllow",false);
        await CheckCli("不应投递",4);
        await CompanionRequest("testAllow",true);
        File.AppendAllText(log,"Independent pet process, two-way visibility, native rendering, CLI single instance and opt-out OK\n");
        WindowState=FormWindowState.Minimized;
        await view.CoreWebView2.ExecuteScriptAsync("document.getElementById('sj-try').click()");
        await WaitFor(()=>tasks.Count==1,"No host schedule");
        var deadline=tasks.First().dueAt;
        File.AppendAllText(log,"Scheduled "+tasks.First().title+"\n");
        await WaitFor(()=>card!=null && card.Visible,"no alert card on minimized app");
        long late=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-deadline;
        if(WindowState!=FormWindowState.Minimized || late<0 || late>1800 || !card.TopMost || GetForegroundWindow()==card.Handle || !melody.IsLoadCompleted || played<1)
            throw new Exception("Deadline check "+WindowState+" delay "+late+" top "+card.TopMost+" foreground "+(GetForegroundWindow()==card.Handle)+" loaded "+melody.IsLoadCompleted+" ring "+played);
        File.AppendAllText(log,"Minimized Windows alert card OK, lateness "+late+"ms, loaded WAV and reached playback\n");
        await WaitFor(()=>pet.Last!=null && pet.Last.pose=="ring" && pet.Last.text=="起来活动一下","No synchronized ringing pose");
        await CheckCli("后台任务完成",0);
        var alert=await CompanionRequest("testPat");
        if(alert==null || alert.pose!="ring" || alert.text!="起来活动一下")throw new Exception("Incoming app interrupted time alarm");
        using(var pic=new Bitmap(card.Width,card.Height)) {
            card.DrawToBitmap(pic,new Rectangle(0,0,pic.Width,pic.Height));
            pic.Save(Path.Combine(folder,"card.png"),ImageFormat.Png);
        }
        card.Controls.OfType<Button>().Single(b=>b.Text.Contains("5 分钟")).PerformClick();
        await WaitFor(()=>card==null && tasks.Count==1 && tasks[0].dueAt>deadline+295000,"Snooze sync failed");
        await WaitFor(()=>pet.Last!=null && pet.Last.pose=="wave" && pet.Last.text.Contains("后台任务完成"),"Deferred message did not resume");
        File.AppendAllText(log,"Alarm priority and deferred external message OK\n");
        File.AppendAllText(log,"Snooze synced\n");
        await view.CoreWebView2.ExecuteScriptAsync("document.getElementById('sj-finish').click();document.getElementById('sj-sound').click()");
        await WaitFor(()=>tasks.Count==0 && !sound,"mute switch");
        int sounds=played;
        await view.CoreWebView2.ExecuteScriptAsync(@"(()=>{
          let cmd=document.getElementById('sj-cmd');
          cmd.value=new Date(Date.now()+3200).toTimeString().slice(0,8)+' 提醒我参加项目例会';
          cmd.dispatchEvent(new Event('input',{bubbles:true}));
          document.getElementById('sj-submit').click();
        })()");
        await WaitFor(()=>card!=null && card.Visible,"alarm missing");
        if(played!=sounds || tasks.First().title!="参加项目例会") throw new Exception("mute/title check");
        using(var pic=new Bitmap(card.Width,card.Height)) {
            card.DrawToBitmap(pic,new Rectangle(0,0,pic.Width,pic.Height));
            pic.Save(Path.Combine(folder,"alarm.png"),ImageFormat.Png);
        }
        card.Controls.OfType<Button>().Single(b=>b.Text=="知道了").PerformClick();
        await Task.Delay(420);
        string result=await view.CoreWebView2.ExecuteScriptAsync("JSON.parse(localStorage.getItem('shijian.local.preview.v1')).items.map(x=>x.status).join(',')");
        if (result!="\"done\"" || card!=null || tasks.Count!=0) throw new Exception("Finish sync "+result);
        File.AppendAllText(log,"Alarm while muted and acknowledgement sync OK\n");
        await view.CoreWebView2.ExecuteScriptAsync("document.getElementById('sj-start').click()");
        await WaitFor(()=>tasks.Count==1,"Missing running timer");
        long prior=tasks.First().dueAt;
        await view.CoreWebView2.ExecuteScriptAsync(@"(()=>{
            document.querySelector('[data-mode=after]').click();
            document.getElementById('sj-followup').value='整理实验记录';
            document.getElementById('sj-hold').checked=true;
            document.querySelector('[data-watch=auto]').click();
            document.getElementById('sj-submit').click();
        })()");
        await WaitFor(()=>watcher.Active && tasks.Count==0,"Activity start / hold failed");
        Close();
        testWatched.WindowState=FormWindowState.Minimized;
        await Task.Delay(1100);
        if(Visible || !watcher.Active || card!=null || tasks.Count>0)throw new Exception("Incorrectly triggered when minimized");
        testWatched.Close();
        await WaitFor(()=>!watcher.Active && card!=null && tasks.Count==2,"No notification while main window hidden");
        if(tasks[0].title!="整理实验记录" || tasks[1].dueAt<prior+1000)throw new Exception("Wrong reminder or shift");
        File.AppendAllText(log,"Hidden in tray, minimized target ignored, closed target triggered, postponed "+(tasks[1].dueAt-prior)+" ms\n");
        card.Controls.OfType<Button>().Single(b=>b.Text=="知道了").PerformClick();
        await WaitFor(()=>card==null && tasks.Count==1,"Dismiss activity report");
        await Task.Delay(300);
        await view.CoreWebView2.ExecuteScriptAsync("document.getElementById('sj-finish').click()");
        await WaitFor(()=>tasks.Count==0,"Timer after game");
        await CheckTabs(log);
        await view.CoreWebView2.ExecuteScriptAsync(@"(()=>{
            const get=id=>document.getElementById('sj-'+id);
            get('open-plan').click();
            document.querySelector('[data-offset=""1""]').click();
            get('plan-policy').value='both';
            get('plan-input').value='09:00-10:30 撰写方案\n10:30-11:00 部门例会';
            get('plan-input').dispatchEvent(new Event('input',{bubbles:true}));
            get('plan-save').click();
        })()");
        await WaitFor(()=>tasks.Count==2 && tasks.All(t=>t.phase=="start" && t.endAt>t.dueAt),"Batch input failed");
        if(tasks[0].endAt!=tasks[1].dueAt)throw new Exception("Non-contiguous schedule");
        // Move the saved test dates closer together and exercise the normal restore path.
        await view.CoreWebView2.ExecuteScriptAsync(@"(()=>{
            const key='shijian.local.preview.v1',s=JSON.parse(localStorage.getItem(key));
            const [a,b]=s.items.filter(t=>t.plan), n=Date.now();
            a.dueAt=a.plan.start=n+1800;
            b.dueAt=b.plan.start=a.plan.end=n+4400;
            b.plan.end=n+6800;
            localStorage.setItem(key,JSON.stringify(s));location.reload();
        })()");
        await WaitFor(()=>card!=null && tasks.Count==2 && tasks[0].title=="撰写方案","Plan start");
        if(card.Controls.OfType<Button>().Any(b=>b.Visible && b.Text.Contains("5 分钟")))throw new Exception("Snooze past end");
        card.Controls.OfType<Button>().Single(b=>b.Text=="知道了").PerformClick();
        await WaitFor(()=>card==null && tasks.Count==2 && tasks.Any(t=>t.phase=="end"),"Start should retain end");
        await WaitFor(()=>card!=null && card.AccessibleName.Contains("2 项行程"),"Handoff not grouped");
        using(var pic=new Bitmap(card.Width,card.Height)) {
            card.DrawToBitmap(pic,new Rectangle(0,0,pic.Width,pic.Height));
            pic.Save(Path.Combine(folder,"plan.png"),ImageFormat.Png);
        }
        card.Controls.OfType<Button>().Single(b=>b.Text=="知道了").PerformClick();
        await WaitFor(()=>tasks.Count==1 && tasks[0].phase=="end" && tasks[0].title=="部门例会","Handoff next end");
        await WaitFor(()=>card!=null && card.AccessibleDescription.Contains("结束"),"Second end alert");
        card.Controls.OfType<Button>().Single(b=>b.Text=="知道了").PerformClick();
        await Task.Delay(350);
        if(tasks.Count!=0 || card!=null)throw new Exception("Plan finish sync");
        File.AppendAllText(log,"Day plan batch parsing, reload, start, grouped handoff and final end OK\n");
        await view.CoreWebView2.ExecuteScriptAsync("document.getElementById('sj-desktop').click();document.getElementById('sj-sound').click();document.getElementById('sj-try').click()");
        await WaitFor(()=>tasks.Count==1 && !desktop && sound,"desktop switch");
        await WaitFor(()=>played>sounds,"no sound-only alert");
        if(card!=null) throw new Exception("desktop switch off still showed card");
        File.AppendAllText(log,"Sound only without popup OK\n");
        pet.Dispose();
        await Task.Delay(440);
        var standalone=await CompanionRequest("probe");
        if(standalone==null || standalone.process!=petId || standalone.connected || !standalone.visible)
            throw new Exception("Pet did not remain independent");
        await CheckCli("独立消息",0);
        standalone=await CompanionRequest("probe");
        if(standalone==null || !standalone.text.Contains("独立消息"))throw new Exception("Standalone message failed");
        await CompanionRequest("testExit");
        await Task.Delay(650);
        File.AppendAllText(log,"Pet remains alive and receives commands after disconnect OK\nPASSED");
        Quit();
    }
}
