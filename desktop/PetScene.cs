using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Collections.Generic;

internal sealed class PetCue {
    internal readonly string Pose,Text;
    internal PetCue(string pose,string text){Pose=pose;Text=text;}
}

// State is scoped to one selection and cleared on pause, stop, or mode change.
internal sealed class PetScene
{
    private int[] previous,commented;
    private int still,turn;
    private long lastAt=-1000000,eventAt=-1000000,topicAt=-1000000;
    private string lastEvent="",topic="",previousTopic="",result="",lastLine="";
    private int losses;
    private readonly Queue<string> history=new Queue<string>();
    internal string Context {get{return String.Join("\n",history.ToArray());}}
    internal string Topic {get{return Describe(topic);}}
    internal void Remember(string who,string words){
        if(String.IsNullOrWhiteSpace(words))return;
        history.Enqueue(who+"："+words);while(history.Count>5)history.Dequeue();
    }
    internal static string Keyword(string input,bool game=true){
        string s=Regex.Replace(input??"",@"\s+","").Trim('!','！','·','★','-','。','|').ToUpperInvariant();
        if(s.Length==0||s.Length>32)return "";
        if(!game){
            if(Regex.IsMatch(s,@"^(跳过片头|跳过开场|SKIPINTRO|跳过前情提要)$"))return "intro";
            if(Regex.IsMatch(s,@"^(即将播放下一集|下集预告|播放下一集|本集完|未完待续|TOBECONTINUED)$"))return "ending";
            if(Regex.IsMatch(s,@"^(暂停播放|已暂停|PAUSED)$"))return "pause";
            if(Regex.IsMatch(s,@"^(加载中|缓冲中|BUFFERING)[.…0-9%]*$"))return "buffer";
            return "";
        }
        if(Regex.IsMatch(s,@"^(胜利|对局胜利|挑战成功|战斗胜利|获胜|VICTORY|YOUWIN|WINNER|MISSIONCOMPLETE|通关成功|大吉大利今晚吃鸡)$"))return "win";
        if(Regex.IsMatch(s,@"^(失败|战败|对局失败|挑战失败|DEFEAT|YOULOSE|GAMEOVER|挑战未通过)$"))return "loss";
        if(Regex.IsMatch(s,@"^(双杀|三杀|四杀|五杀|DOUBLEKILL|TRIPLEKILL|QUADRAKILL|PENTAKILL)$"))return "combo";
        if(Regex.IsMatch(s,@"^(正在匹配|匹配中|寻找对局|等待匹配|MATCHMAKING|搜索对局)[.。…0-9:：]*$"))return "queue";
        if(Regex.IsMatch(s,@"^(匹配成功|对局已找到|MATCHFOUND|确认进入|选择英雄|英雄选择|选取英雄|选择角色)$"))return "ready";
        if(Regex.IsMatch(s,@"^(正在复活|等待复活|复活倒计时|RESPAWNING|复活中)[0-9秒:：.]*$"))return "respawn";
        if(Regex.IsMatch(s,@"^(重新挑战|再来一次|重新开始挑战|RETRY|重新尝试)$"))return "retry";
        if(Regex.IsMatch(s,@"^(游戏已暂停|游戏暂停|PAUSED|继续游戏|RESUMEGAME)$"))return "pause";
        if(Regex.IsMatch(s,@"^(任务完成|任务达成|获得成就|成就解锁|QUESTCOMPLETE|升级成功|等级提升|LEVELUP)$"))return "goal";
        return "";
    }
    internal static string Describe(string kind){
        switch(kind){
            case "win":return "胜利";case "loss":return "战败";case "combo":return "连击";
            case "queue":return "正在匹配";case "ready":return "匹配成功或选人";
            case "respawn":return "等待复活";case "retry":return "重新挑战选项";
            case "goal":return "任务或升级完成";case "pause":return "暂停菜单";
            case "intro":return "片头";case "ending":return "片尾或预告";case "buffer":return "缓冲中";
            default:return "";
        }
    }
    private PetCue Say(string pose,params string[] choices){
        string text=choices[turn++%choices.Length];
        if(text==lastLine&&choices.Length>1)text=choices[turn++%choices.Length];
        lastLine=text;
        return new PetCue(pose,text);
    }
    private static int Difference(int[] a,int[] b){
        if(a==null||b==null)return 255;
        int delta=0;for(int i=0;i<a.Length;i++)delta+=Math.Abs(a[i]-b[i]);
        return delta/a.Length;
    }
    internal bool Blank {get;private set;}
    internal bool EventNow {get;private set;}
    internal bool ShouldLook {get;private set;}
    internal bool CanSay(string words){
        string line=Regex.Replace(words??"",@"[\s\p{P}]","");
        if(line.Length==0)return false;
        foreach(string recent in history){
            if(!recent.StartsWith("她："))continue;
            string prev=Regex.Replace(recent.Substring(2),@"[\s\p{P}]","");
            if(prev==line)return false;
            int pairs=0;
            for(int i=0;i+1<prev.Length;i++)if(line.Contains(prev.Substring(i,2)))pairs++;
            if(pairs>=4&&pairs>=Math.Min(prev.Length-1,line.Length-1)*0.55)return false;
            int same=0;
            for(int i=0;i+2<line.Length;i++)if(prev.Contains(line.Substring(i,3)))same++;
            if(same>=Math.Max(4,(line.Length-2)*0.6))return false;
        }
        return true;
    }
    internal PetCue Observe(Bitmap image,bool game,string sceneEvent,long ms,int seconds,bool asked){
        var grid=new int[32*18];int n=0,lit=0;
        for(int y=0;y<18;y++)for(int x=0;x<32;x++){
            var c=image.GetPixel((2*x+1)*image.Width/64,(2*y+1)*image.Height/36);
            int value=(3*c.R+6*c.G+c.B)/10;
            if(value>=12)lit++;grid[n++]=value;
        }
        int change=Difference(grid,previous);previous=grid;
        still=change<5?still+1:0;
        Blank=lit<n/40;ShouldLook=EventNow=false;
        if(Blank)return asked?new PetCue("wave","我这边几乎全黑，试试只共享游戏窗口？"):null;
        if(ms-topicAt>18000)topic="";
        if(sceneEvent.Length>0){
            if(sceneEvent!=topic){
                previousTopic=topic;topic=sceneEvent;
                EventNow=lastEvent!=topic||ms-eventAt>90000;
                if(EventNow){
                    eventAt=ms;lastEvent=topic;
                    if(topic=="loss"){losses++;result=topic;}
                    if(topic=="win")result=topic;
                }
            }
            topicAt=ms;
        }
        bool due=ms-lastAt>=seconds*1000L;
        bool important=EventNow&&(topic=="win"||topic=="loss"||topic=="combo"||topic=="goal");
        ShouldLook=asked||seconds>0&&((important&&ms-lastAt>6000)||
            (due&&(EventNow||Difference(grid,commented)>12)));
        if(ShouldLook)commented=grid;
        if(!asked&&(seconds==0||!EventNow||(!important&&!due)))return null;
        lastAt=ms;
        switch(topic){
            case "win":
                if(losses>0){losses=0;return Say("star","前面那局没白打，这回真的拿下了！");}
                return Say("star","赢了！这局哪一下你最想看回放？","击个掌！刚才我都不敢出声。");
            case "loss":return losses>1?Say("tea","连着几局都挺磨人的，要换个打法还是歇会儿？"):
                Say("tea","差的是哪一步？想复盘的话我听着。","这把打完了，先松松手。");
            case "combo":return Say("star","刚才那串连击，我差点没数过来！","连上了！我手里的星星都抖掉了。");
            case "ready":return Say("wave",previousTopic=="queue"?"排到了！这把想玩谁？":"要选人了，这把想试试新角色吗？");
            case "queue":return Say("tea",result=="loss"?"又排上啦。这把咱们慢慢来。":"还在匹配呢，够不够我去倒杯水？");
            case "retry":return Say("wave",result=="loss"?"想再试一次？刚才卡在哪儿了？":"看到重试选项了。你想换个思路吗？");
            case "goal":return Say("star","进度往前走了一步！下一个目标定好了吗？");
            case "respawn":return Say("pat","等复活的工夫，咱们喘口气。");
            case "pause":return Say("tea","暂停一下也好。我在这里等你。");
            case "intro":return Say("music","你是会听完片头曲，还是直接跳过的那种人？");
            case "ending":return Say("wave","这就到片尾啦？你想接着看还是先猜猜后面？");
            case "buffer":return Say("tea","还在缓冲，咱俩一起等这个圈转完。");
        }
        if(!asked)return null;
        return still>=4?Say("wave","这一幕停了一会儿。你想让我留意哪个细节？"):
            Say("wave","这次我没认出具体内容。可以换本地视觉模式一起看。");
    }
    internal void Spoke(long now){lastAt=now;}
    internal static string PoseFor(string answer){
        if(Regex.IsMatch(answer,"胜利|赢了|厉害|漂亮|拿下|成功|太帅|连击|过关|恭喜"))return "star";
        if(Regex.IsMatch(answer,"输了|失败|战败|可惜|难过|没关系|抱抱|吓"))return "pat";
        if(Regex.IsMatch(answer,"休息|暂停|等一|喝水|缓冲|排队"))return "tea";
        if(Regex.IsMatch(answer,"哈哈|好笑|笑死|音乐|好听|跳舞"))return "music";
        return "wave";
    }
}
