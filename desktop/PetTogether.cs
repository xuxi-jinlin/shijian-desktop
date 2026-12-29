using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Graphics.Capture;
using Timer=System.Windows.Forms.Timer;

internal sealed class PetTogether : PetDialog
{
    private readonly ComboBox mode,frequency,service,models,sound,pace;
    private readonly PetButton listenDemo;
    private readonly Label voiceStatus,transcript;
    private readonly PetSpeech audio;
    private readonly Func<bool> occupied;
    private bool notice,preview,resetting;
    private string queuedVoice="";
    internal bool MicEnabled {get{return Bundled&&sound.SelectedIndex==2;}}
    internal string Badge {get;private set;}
    private readonly PetButton choose,pause,stop,comment,connect,example,ask;
    private readonly TextBox question;
    private readonly Label state,detail,hint,offline;
    private readonly Bitmap face;
    private readonly Timer sample=new Timer{Interval=2000};
    private readonly Stopwatch time=Stopwatch.StartNew();
    private readonly Action<PetCue> speak;
    private readonly Action changed;
    private readonly string nickname;
    private readonly bool installed;
    private PetScene scene;
    private GraphicsCaptureItem selected;
    private PetCapture capture;
    private PetVision vision;
    private CancellationTokenSource lifetime;
    private bool busy,asking,loading,selecting,thinking;
    private int generation,demo;
    private long lastOcr,lastAI,received,lastShot;
    private byte[] prior;
    private string pending="";
    internal bool Active {get{return capture!=null;}}
    internal bool Paused {get{return selected!=null&&!Active;}}
    private bool Game {get{return mode.SelectedIndex==0;}}
    private int Port {get{return service.SelectedIndex==1?11434:1234;}}
    private bool Bundled {get{return service.SelectedIndex==3;}}
    private bool External {get{return service.SelectedIndex==1||service.SelectedIndex==2;}}
    private bool Visual {get{return service.SelectedIndex>0;}}
    private int Interval {get{return new[]{35,15,90,0}[frequency.SelectedIndex];}}
    internal PetTogether(string name,Action<PetCue> show,Action onChange,Func<bool> blocked=null):base("和"+name+"一起看屏幕",728){
        audio=new PetSpeech(this,VoiceEvent);occupied=blocked??(()=>false);Badge="";
        nickname=name;speak=show;changed=onChange;installed=PetVision.Installed(PetVision.Folder);
        StartPosition=FormStartPosition.CenterScreen;MinimizeBox=true;
        ClientSize=Box(0,0,584,665).Size;
        var art=PetArt.Load(P(64));face=art[3];foreach(var p in art)if(p!=face)p.Dispose();
        state=Caption("尚未共享",110,85,310,27,bold,Violet);
        detail=Caption("选一个游戏或视频窗口，我会跟着画面聊。",110,110,310,43,small,Muted);
        state.BackColor=detail.BackColor=C(0xF6F4FC);
        example=ButtonAt("体验互动",428,98,115,Demo,true);
        Caption("一起做什么",26,171,234,25,bold,Ink);
        Caption("主动说话的频率",302,171,252,25,bold,Ink);
        mode=Choose("陪伴模式",26,201,255);
        mode.Items.AddRange(new object[]{"打游戏 · 一起观战","看视频 · 一起追剧"});mode.SelectedIndex=0;
        frequency=Choose("互动频率",302,201,256);
        frequency.Items.AddRange(new object[]{"适中 · 约 35 秒","活泼 · 约 15 秒","安静 · 约 90 秒","只在我点名时说"});frequency.SelectedIndex=0;
        frequency.SelectedIndexChanged+=delegate{if(Interval==0)prior=null;};
        Caption("画面分析",26,243,162,25,bold,Ink);
        service=Choose("画面分析方式",26,274,206);
        service.Items.AddRange(new object[]{"轻量模式 · 识别提示","Ollama · 视觉模型","LM Studio · 视觉模型"});
        if(installed)service.Items.Add("本地视觉 · 智能陪伴");
        service.SelectedIndex=installed?3:0;
        models=Choose("本机视觉模型",242,274,210);models.DropDownWidth=P(340);
        connect=ButtonAt("连接",463,266,95,Connect);
        offline=Caption("",249,270,309,35,small,Green);
        hint=Caption("",26,308,532,44,small,Muted);
        choose=ButtonAt("选择共享画面",26,360,185,Pick,true);
        pause=ButtonAt("暂停",221,360,91,TogglePause);
        stop=ButtonAt("停止",322,360,91,Stop);
        comment=ButtonAt("说说这一幕",423,360,135,Ask);
        Caption("语音陪伴",26,412,82,30,bold,Ink);
        sound=Choose("语音陪伴",110,415,249);
        Caption("语速",376,412,51,30,bold,Ink);
        pace=Choose("语速",426,415,132);
        pace.Items.AddRange(new object[]{"稍慢 · 0.85 倍","正常 · 1 倍","轻快 · 1.15 倍"});
        pace.SelectedIndex=audio.Speed;
        Caption("音色",26,454,82,30,bold,Ink);
        Caption(PetSpeech.Installed?"本地语音":"文字气泡",110,454,106,30,bold,Violet);
        Caption(PetSpeech.Installed?"VoiceStudio":"未安装可选语音包",220,454,222,30,small,Muted);
        sound.Items.AddRange(new object[]{"仅文字 · 关闭语音","她说我听 · 麦克风关"});
        if(Bundled)sound.Items.Add("双向语音 · 共享时开麦");
        sound.SelectedIndex=PetSpeech.Installed?1:0;sound.Enabled=PetSpeech.Installed;
        listenDemo=ButtonAt("试听声音",451,447,107,TryVoice);
        voiceStatus=Caption("",26,491,532,33,small,Green);
        Caption("和她聊聊画面",26,531,123,28,bold,Ink);
        transcript=Caption("",153,531,405,28,small,Violet);
        question=Field("想问什么，或告诉她你正在做什么",39,577,386);question.MaxLength=160;
        ask=ButtonAt("问她",451,565,107,AskText,true);
        question.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;if(ask.Enabled)AskText();}};
        Caption("不保存录音和截图。暂停即关麦并清空对话，关闭此页结束共享。",26,619,532,28,small,Muted);
        sound.SelectedIndexChanged+=delegate{if(!resetting)RestartAudio();};
        pace.SelectedIndexChanged+=delegate{ChangeVoice();};
        service.SelectedIndexChanged+=delegate{
            resetting=true;
            if(!Bundled&&sound.Items.Count>2){
                if(sound.SelectedIndex==2)sound.SelectedIndex=1;
                sound.Items.RemoveAt(2);
            }else if(Bundled&&sound.Items.Count==2)sound.Items.Add("双向语音 · 共享时开麦");
            resetting=false;RestartAudio();models.Items.Clear();Help();RefreshActions();
        };
        models.SelectedIndexChanged+=delegate{RefreshActions();};
        mode.SelectedIndexChanged+=delegate{ResetScene();RestartAudio();Help();};
        sample.Tick+=delegate{Sample();};
        VoiceHint();
        Help();RefreshActions();
#if CHECK_PREVIEW
        Opacity=0;ShowInTaskbar=false;
#endif
    }
    private void VoiceHint(){
        voiceStatus.ForeColor=Green;
        voiceStatus.Text=!PetSpeech.Installed?"未找到 voice 语音组件，仍可用文字互动。":
            MicEnabled?(Active?"麦克风待命 · 她说完后可以直接接话，建议佩戴耳机。":"开始共享后会用默认麦克风听你说话，建议戴耳机。"):
            sound.SelectedIndex==1?(Bundled?"她会读出画面评论和回答。选「双向语音」可直接开口回复。":"她会读出画面评论。切到本地视觉可开启双向语音。"):"只显示文字气泡，不使用麦克风。";
    }
    private void Mark(string badge){
        if(Badge==badge)return;
        Badge=badge;
        if(Active&&!Disposing&&!IsDisposed)changed();
    }
    private void ChangeVoice(){
        if(pace.SelectedIndex<0||pace.SelectedIndex==audio.Speed)return;
        bool saved=audio.Configure(pace.SelectedIndex);
        RestartAudio();
        if(!saved){voiceStatus.ForeColor=ErrorInk;voiceStatus.Text="本次已切换，未能保存偏好，请检查本地数据文件夹。";}
    }
    private void RestartAudio(){
        audio.Dispose();preview=false;listenDemo.Text="试听声音";queuedVoice="";Mark("");VoiceHint();
        if(Active){changed();ListenIfReady();if(sound.SelectedIndex>0&&!notice)audio.Prepare();}
    }
    internal void MuteMic(){if(MicEnabled)sound.SelectedIndex=1;}
    internal void Notice(bool interrupted){
        if(notice==interrupted)return;
        notice=interrupted;
        if(interrupted){
            audio.Dispose();preview=false;listenDemo.Text="试听声音";queuedVoice="";Mark("");voiceStatus.Text="提醒优先 · 暂停语音";
        }else{VoiceHint();ListenIfReady();}
    }
    private void ListenIfReady(){
        if(!Active||!MicEnabled||notice||occupied()||asking||queuedVoice!=""||audio.Speaking||audio.Listening)return;
        voiceStatus.Text="正在准备本地语音识别…";audio.Listen();
    }
    private void TryVoice(){
        if(!listenDemo.Enabled||notice||occupied())return;
        if(preview){RestartAudio();listenDemo.Text="试听声音";return;}
        audio.Dispose();Mark("");preview=true;listenDemo.Text="停止试听";voiceStatus.ForeColor=Green;
        voiceStatus.Text="正在准备声音，首次加载需要几秒。试听不会开麦。";
        audio.Say(Game?"刚才那一局好险呀！你是怎么躲过去的？":"等一下，你也看到刚才那个小细节了吗？");
    }
    private void VoiceEvent(string type,string text){
        if(IsDisposed||Disposing)return;
        if(type=="MIC_ERROR"||type=="ERROR"){
            preview=false;listenDemo.Text="试听声音";Mark("");
            if(Active)sound.SelectedIndex=type=="MIC_ERROR"?1:0;
            voiceStatus.ForeColor=ErrorInk;
            voiceStatus.Text=type=="MIC_ERROR"?"未能打开麦克风，请检查默认输入设备和 Windows 麦克风权限。":"语音暂不可用，请检查显存、VoiceStudio 和播放设备。";
            return;
        }
        if(!Active&&!preview)return;
        voiceStatus.ForeColor=Green;
        switch(type){
            case "SYNTH":voiceStatus.Text="正在准备声音…";Mark("");break;
            case "PLAYING":voiceStatus.Text=nickname+"正在说话 · 麦克风已关闭";Mark("说话中");break;
            case "DONE":
                preview=false;listenDemo.Text="试听声音";Mark("");VoiceHint();
                if(!Active)audio.Dispose();
                ListenIfReady();break;
            case "LISTENING":voiceStatus.Text="麦克风已开启 · 直接说话，停顿后自动发送。建议戴耳机。";Mark("聆听中");break;
            case "TALK":voiceStatus.Text="正在听你说话…";Mark("收音中");break;
            case "DECODING":voiceStatus.Text="正在识别你说的话…";Mark("识别中");break;
            case "EMPTY":Mark("");ListenIfReady();break;
            case "HEARD":
                if(!Active||!MicEnabled||notice)return;
                queuedVoice=PetProtocol.Clean(text,160);
                transcript.Text="你说「"+queuedVoice+"」";
                voiceStatus.Text="听到啦，正在结合画面想一想…";Mark("思考中");
                TakeTurn();break;
        }
    }
    private void TakeTurn(){
        if(!Active||!MicEnabled||thinking||asking||queuedVoice=="")return;
        pending=queuedVoice;queuedVoice="";Ask();
    }
    private void Deliver(PetCue cue){
        if(occupied()||notice)return;
        detail.Text=cue.Text;speak(cue);
        if(sound.SelectedIndex>0&&!audio.Speaking){
            Mark("");voiceStatus.Text="正在准备声音…";audio.Say(cue.Text);
        }
    }
    private void Help(){
        hint.ForeColor=Muted;
        offline.Text=Bundled?"Qwen3-VL 4B  ·  已安装":"不用加载大模型，适合游戏时省显存";
        hint.Text=Bundled?"她会对照前后画面，也记得刚才聊过什么。试试问她“刚刚发生了什么？”":
            External?"只选在本机运行的视觉模型。缩小的画面和本次问答会交给所选服务，请确认服务不会转发到云端。":
            Game?"轻量模式只认匹配、选人、连击、胜负等文字提示。想聊具体操作，请选视觉模型。":
            "轻量模式只认片头、暂停、缓冲、片尾等文字提示。想聊剧情，请选视觉模型。";
    }
    private void RefreshActions(){
        if(IsDisposed||Disposing)return;
        bool setup=selected==null&&!selecting&&!loading;
        service.Enabled=setup;models.Enabled=connect.Enabled=setup&&External;
        models.Visible=connect.Visible=External;offline.Visible=!External;
        choose.Enabled=setup&&(!External||models.SelectedIndex>=0);
        example.Visible=setup;detail.Width=state.Width=P(setup?304:427);
        pause.Enabled=stop.Enabled=selected!=null;
        pause.Text=pause.AccessibleName=Paused?"继续":"暂停";
        comment.Enabled=Active&&!asking&&!thinking;
        question.Enabled=Visual&&Active;ask.Enabled=comment.Enabled&&Visual;
        mode.Enabled=frequency.Enabled=!selecting&&!thinking&&!asking&&!loading;
        listenDemo.Enabled=PetSpeech.Installed&&!loading&&!selecting&&!asking&&!thinking;
        pace.Enabled=PetSpeech.Installed&&!loading&&!selecting;
        sound.Enabled=PetSpeech.Installed&&!selecting&&!loading;
    }
    private async void Connect(){
        if(!connect.Enabled)return;
        int port=Port;loading=true;models.Items.Clear();RefreshActions();
        hint.Text="正在查找本机模型…";
        try{
            var available=await Task.Run(()=>PetLocalAI.Models(port));if(IsDisposed)return;
            models.Items.AddRange(available);
            if(available.Length>0){models.SelectedIndex=0;Help();}
            else hint.Text="没有可用模型，可以切换到轻量模式。";
        }catch(Exception ex){if(!IsDisposed)hint.Text=ex is InvalidOperationException?ex.Message:"连接失败，请检查本机服务。";}
        finally{loading=false;RefreshActions();}
    }
    private static byte[] ExampleFrame(bool game,bool after){
        using(var b=new Bitmap(672,360))
        using(var g=Graphics.FromImage(b))
        using(var titleFont=new Font("Microsoft YaHei UI",30,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var note=new Font("Microsoft YaHei UI",24,FontStyle.Regular,GraphicsUnit.Pixel)){
            g.Clear(Color.MidnightBlue);
            g.FillRectangle(Brushes.DarkSlateBlue,30,32,612,296);
            g.DrawString(game?(after?"星海探险 · 任务完成":"星海探险 · 任务进度"):"山间厨房 · 第三集",titleFont,Brushes.Gold,55,61);
            g.DrawString(game?(after?"收集星石   5 / 5":"收集星石   2 / 5"):(after?"把切好的土豆下锅，煮十分钟。":"今天要做土豆泥，先把土豆切块。"),note,Brushes.White,55,142);
            if(game)for(int i=0;i<5;i++)g.FillEllipse(i<2||after?Brushes.Orange:Brushes.SlateGray,60+i*109,220,48,48);
            return Encode(b);
        }
    }
    private async void Demo(){
        if(preview)RestartAudio();
        if(Bundled){
            bool game=Game;
            loading=true;RefreshActions();
            state.Text="本地模型体验 · 未共享";
            detail.Text="正在用两张示例图试一试，不会读取你的屏幕。";
            lifetime=new CancellationTokenSource();
            var token=lifetime.Token;
            var local=vision=new PetVision(PetVision.Folder);
            try{
                string text=await Task.Run(()=>PetLocalAI.Look(0,PetVision.Model,game,ExampleFrame(game,true),token,local,
                    ExampleFrame(game,false),"",game?"我收集的是什么？进度从多少变成了多少？":"我走神了，这一步要煮什么，多久？","",false,nickname));
                if(IsDisposed||token.IsCancellationRequested)return;
                state.Text=game?"示例 · 星海探险":"示例 · 山间厨房";
                detail.Text=text;speak(new PetCue(PetScene.PoseFor(text),text));
            }catch(Exception){if(!IsDisposed)detail.Text="未能加载本地模型，请检查显存和模型文件。";}
            finally{
                if(!IsDisposed){Release();loading=false;RefreshActions();}
            }
            return;
        }
        var moment=new PetScene();
        using(var b=new Bitmap(160,90))
        using(var g=Graphics.FromImage(b)){
            g.Clear(Color.SteelBlue);
            int i=demo++%3;
            string[][] scenarios={new[]{"loss","win"},new[]{"queue","ready"},new[]{"loss","retry"}};
            string[] names={"失利后翻盘","匹配后选人","失利后重试"};
            if(Game)moment.Observe(b,true,scenarios[i][0],0,15,false);
            var cue=moment.Observe(b,Game,Game?scenarios[i][1]:new[]{"intro","ending","buffer"}[i],20000,15,true);
            if(cue!=null){speak(cue);state.Text="模拟 · "+(Game?names[i]:"一起看视频");detail.Text=cue.Text;}
        }
    }
    private async void Pick(){
        if(!choose.Enabled)return;
        if(preview)RestartAudio();
        selecting=true;RefreshActions();
        try{
            var item=await PetCapture.Choose(Handle);
            if(IsDisposed||Disposing)return;
            if(item==null){state.Text="已取消 · 未共享";return;}
            selected=item;StartSource();
        }catch(Exception){if(!IsDisposed)End("无法开始共享，请重新选择可见窗口或检查 Windows 支持。");}
        finally{selecting=false;RefreshActions();}
    }
    private void ResetScene(){
        scene=new PetScene();prior=null;pending="";queuedVoice="";transcript.Text="";lastOcr=lastAI=-100000;lastShot=0;
        question.Clear();
    }
    private void StartSource(){
        try{
            capture=new PetCapture(selected);
            generation++;lifetime=new CancellationTokenSource();
            ResetScene();time.Restart();received=0;
            if(Bundled)vision=new PetVision(PetVision.Folder);
            state.Text="正在共享 · "+PetProtocol.Clean(selected.DisplayName,20);state.ForeColor=Green;
            detail.Text="等待画面，最小化此页后仍可互动。";
            notice=occupied();sample.Start();RefreshActions();changed();ListenIfReady();
            if(sound.SelectedIndex>0&&!notice)audio.Prepare();
            Sample();
        }catch(Exception){End("无法读取该窗口，试试窗口化游戏或重新选择共享来源。");}
    }
    private void Release(){
        generation++;sample.Stop();asking=busy=thinking=false;
        audio.Dispose();preview=notice=false;Badge="";queuedVoice="";transcript.Text="";
        listenDemo.Text="试听声音";VoiceHint();
        if(lifetime!=null){lifetime.Cancel();lifetime.Dispose();lifetime=null;}
        if(capture!=null){capture.Dispose();capture=null;}
        if(vision!=null){vision.Dispose();vision=null;}
        prior=null;pending="";scene=null;question.Clear();
    }
    private void End(string line){
        Release();selected=null;MuteMic();
        state.Text="未共享";state.ForeColor=Violet;detail.Text=line;
        Help();RefreshActions();changed();
    }
    internal void Stop(){End("共享已停止。再次开始时，请重新选择画面。");}
    internal void TogglePause(){
        if(Active){
            Release();state.Text="已暂停 · 不再读取画面";state.ForeColor=Violet;
            detail.Text="上下文已清空。点「继续」重新陪伴。";VoiceHint();RefreshActions();changed();
        }else if(Paused)StartSource();
    }
    internal bool Tell(string text){
        if(!Active||scene==null)return false;
        if(Visual&&!thinking&&!asking){
            pending=text;Ask();return true;
        }
        scene.Remember("我",text);
        lastAI=time.ElapsedMilliseconds;scene.Spoke(lastAI);
        return false;
    }
    private void AskText(){
        if(!ask.Enabled)return;
        pending=question.Text.Trim();
        if(pending.Length==0){detail.Text="试试问她：我现在是选人还是已经开打了？";question.Focus();return;}
        Ask();
    }
    internal void Ask(){
        if(!Active||thinking||asking)return;
        if(audio.Speaking){audio.Dispose();preview=false;listenDemo.Text="试听声音";}
        audio.Hold();Mark("思考中");if(MicEnabled)voiceStatus.Text="正在看画面 · 暂时关麦";
        asking=true;detail.Text="我再仔细看一眼～";RefreshActions();Sample();
    }
    private static byte[] Encode(Bitmap frame){
        using(var file=new MemoryStream()){frame.Save(file,ImageFormat.Jpeg);return file.ToArray();}
    }
    private async void Sample(){
        if(!Active||busy)return;
        if(capture.Closed){End("共享的窗口已关闭。");return;}
        if(Interval==0&&!asking){prior=null;return;}
        if(!asking&&(notice||audio.Hearing||audio.Speaking||queuedVoice!=""))return;
        int ticket=generation;
        var token=lifetime.Token;
        var moment=scene;
        busy=true;
        try{
            if(vision!=null&&!vision.Running){
                var local=vision;
                detail.Text="正在加载本地视觉模型，首次启动请稍候…";
                try{await Task.Run(()=>local.Ready(token));}
                catch(Exception){
                    if(ticket==generation){TogglePause();detail.Text="模型启动失败。请检查显存，或停止后切到轻量模式。";}
                    return;
                }
                if(ticket!=generation||moment!=scene)return;
                if(capture.Closed){End("共享的窗口已关闭。");return;}
                detail.Text="本地模型已就绪，正在看画面。";
            }
            using(var frame=await capture.Sample()){
                if(ticket!=generation||moment!=scene)return;
                if(frame==null){
                    if(time.ElapsedMilliseconds-received>6500){
                        detail.Text="还没有新画面，请检查窗口是否已最小化或受保护。";
                        asking=false;pending="";prior=null;
                    }
                    return;
                }
                long now=received=time.ElapsedMilliseconds;
                string found="";
                if(asking||now-lastOcr>=3600){
                    lastOcr=now;found=await PetCapture.Event(frame,Game);
                    if(ticket!=generation||moment!=scene)return;
                }
                bool manual=asking;asking=false;
                if(!manual&&(Interval==0||audio.Hearing||audio.Speaking||notice))return;
                string query=pending;pending="";
                PetCue cue=moment.Observe(frame,Game,found,now,Interval,manual);
                if(Visual&&!moment.Blank){
                    byte[] before=Bundled&&now-lastShot<=8500?prior:null;
                    bool askModel=manual||moment.ShouldLook&&now-lastAI>=(moment.EventNow?6500:Interval*1000L);
                    bool remember=Bundled&&Interval!=0&&(askModel||prior==null||now-lastShot>=3800);
                    byte[] jpeg=askModel||remember?Encode(frame):null;
                    if(remember){prior=jpeg;lastShot=now;}
                    if(!askModel)return;
                    string model=Bundled?PetVision.Model:(string)models.SelectedItem;
                    int port=Port;bool game=Game;
                    var engine=vision;
                    string context=moment.Context,topic=moment.Topic;
                    thinking=true;RefreshActions();
                    detail.Text=engine!=null&&!engine.Running?"正在加载本地模型，第一次会慢一点…":"正在看画面里的细节…";
                    try{
                        string words=await Task.Run(()=>PetLocalAI.Look(port,model,game,jpeg,token,engine,before,context,query,topic,!manual,nickname));
                        if(ticket!=generation||moment!=scene)return;
                        if(!manual&&(audio.Hearing||audio.Speaking||queuedVoice!=""||notice))return;
                        lastAI=time.ElapsedMilliseconds;
                        if(query!=""&&question.Text.Trim()==query)question.Clear();
                        if(query!="")moment.Remember("我",query);
                        if(words.Length>0&&(manual||moment.CanSay(words)))cue=new PetCue(PetScene.PoseFor(words),PetProtocol.Clean(words,84));
                        else if(!moment.EventNow||cue==null||!moment.CanSay(cue.Text))cue=null;
                        if(cue==null)detail.Text="我在看呢，等有新进展再聊。";
                    }catch(Exception){
                        if(ticket==generation){
                            TogglePause();detail.Text="看图未成功，已暂停。可以点继续重试，或停止后改用轻量模式。";
                            speak(new PetCue("wave","这次没看清，我先暂停共享了。"));
                        }
                        return;
                    }finally{if(ticket==generation)thinking=false;}
                }else if(moment.Blank)prior=null;
                if(cue!=null){
                    moment.Spoke(time.ElapsedMilliseconds);
                    moment.Remember("她",cue.Text);
                    Deliver(cue);
                }
            }
        }catch(Exception){if(ticket==generation)End("画面连接中断，请重新选择共享来源。");}
        finally{
            if(ticket==generation){
                busy=false;RefreshActions();
                if(queuedVoice!="")TakeTurn();
                else if(!asking&&!audio.Speaking&&!audio.Listening){
                    Mark("");ListenIfReady();
                }
            }
        }
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);Well(e.Graphics,26,81,532,78);Well(e.Graphics,26,566,411,40);
        if(face!=null)e.Graphics.DrawImageUnscaled(face,P(36),P(88));
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!IsDisposed){Release();selected=null;sample.Dispose();if(face!=null)face.Dispose();}
        base.Dispose(disposing);
    }
}
