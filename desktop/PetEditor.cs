using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Choice=System.Collections.Generic.KeyValuePair<string,string>;

// Shared, DPI-aware dialog surface for local connection settings and chat.
internal class PetDialog : Form
{
    protected static Color C(int c){return PetInk.C(c);}
    protected static readonly Color Ink=C(0x30294E),Muted=C(0x695F82),Violet=C(0x6746B5),Lilac=C(0xF1EDFF),Green=C(0x157E69),ErrorInk=C(0xAB3856);
    protected readonly float scale;
    protected readonly Font body,bold,small,title;
    private readonly Bitmap banner;
    protected int P(float x){return (int)Math.Round(scale*x);}
    protected Rectangle Box(int x,int y,int w,int h){return new Rectangle(P(x),P(y),P(w),P(h));}
    private Font Face(int size,bool strong=false){return new Font("Microsoft YaHei UI",scale*size,strong?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
    protected PetDialog(string caption,int designHeight=620)
    {
        Text=caption;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
        StartPosition=FormStartPosition.CenterParent;BackColor=Color.White;
        MaximizeBox=MinimizeBox=false;FormBorderStyle=FormBorderStyle.FixedDialog;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        using(var g=CreateGraphics())scale=Math.Min(Math.Max(1f,g.DpiX/96f),Math.Min(area.Width/624f,area.Height/(float)designHeight));
        ClientSize=Box(0,0,584,544).Size;
        body=Face(15);bold=Face(15,true);small=Face(13);title=Face(21,true);Font=body;
        using(var sky=PetArt.Image("pet-sky.png")){
            banner=new Bitmap(P(584),P(68));
            using(var g=Graphics.FromImage(banner)){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(sky,new Rectangle(0,0,banner.Width,banner.Height),0,0,sky.Width,sky.Height*27/100,GraphicsUnit.Pixel);
            }
        }
    }
    protected Label Caption(string value,int x,int y,int width,int height,Font f,Color ink)
    {
        var l=new Label{Text=value,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,AutoEllipsis=true,
            Font=f,ForeColor=ink,Bounds=Box(x,y,width,height)};
        Controls.Add(l);return l;
    }
    protected PetButton ButtonAt(string value,int x,int y,int width,Action action,bool primary=false)
    {
        var b=new PetButton(scale,primary?Violet:Lilac,null){Text=value,Art="",Font=bold,ForeColor=primary?Color.White:Violet,
            Bounds=Box(x,y,width,42),AccessibleName=value};
        b.Click+=delegate{action();};Controls.Add(b);return b;
    }
    protected ComboBox Choose(string label,int x,int y,int width)
    {
        var b=new ComboBox{AccessibleName=label,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
            BackColor=C(0xF5F3FB),ForeColor=Ink,Font=body,Bounds=Box(x,y,width,36),MaxDropDownItems=12,IntegralHeight=true};
        Controls.Add(b);return b;
    }
    protected TextBox Field(string label,int x,int y,int w)
    {
        var b=new TextBox{AccessibleName=label,BorderStyle=BorderStyle.None,Font=body,BackColor=C(0xF6F4FC),
            ForeColor=Ink,Bounds=Box(x,y,w,30)};
        Controls.Add(b);return b;
    }
    protected void Well(Graphics g,int x,int y,int w,int h){
        PetInk.Box(g,P(x),P(y),P(w),P(h),P(10),C(0xF6F4FC));
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);if(banner==null)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.DrawImageUnscaled(banner,0,0);
        PetInk.Write(g,Text,title,Color.White,Box(43,0,516,68));
    }
    protected override void Dispose(bool disposing){
        bool release=disposing&&!IsDisposed;
        base.Dispose(disposing);
        if(release){if(banner!=null)banner.Dispose();body.Dispose();bold.Dispose();small.Dispose();title.Dispose();}
    }
}

internal sealed class PetEditor : PetDialog
{
    private readonly PetLinks links;
    private readonly PetRule original;
    private readonly ComboBox condition,targets,pose;
    private readonly NumericUpDown number,seconds;
    private readonly TextBox message,path;
    private readonly PetButton browse,reload,save;
    private readonly Label unit,tip,what,status;
    private readonly List<Choice> choices=new List<Choice>();
    private readonly string[] types;
    private readonly ToolTip hover=new ToolTip();
    private string kind;
    private bool loading;
    private int seq;
    private bool IsNumber {get{return kind=="battery"||kind=="break";}}
    private bool IsApp {get{return kind=="start"||kind=="exit"||kind=="flash";}}
    private static string Category(string key){
        switch(key){
            case "start":case "exit":return "游戏与应用";
            case "file":return "下载与导出";
            case "tab":return "浏览器标签";
            case "music":return "音乐播放器";
            case "flash":return "消息提示";
            default:return "电脑状态";
        }
    }
    private NumericUpDown Number(string name,int x,int y,int w,int min,int max,int value){
        var n=new NumericUpDown{Minimum=min,Maximum=max,Value=value,Font=body,AccessibleName=name,
            ForeColor=Ink,BackColor=C(0xF6F4FC),Bounds=Box(x,y,w,32)};
        Controls.Add(n);return n;
    }
    internal PetEditor(PetLinks manager,string initial,PetRule existing)
        :base((existing==null?"添加联动":"编辑联动")+"  ·  "+Category(initial))
    {
        links=manager;original=existing;kind=initial;
        types=IsNumber?new[]{"break","battery"}:kind=="exit"||kind=="start"?new[]{"exit","start"}:new[]{kind};
        Caption("触发条件",26,84,115,37,bold,Ink);
        condition=Choose("触发条件",138,90,416);
        foreach(string action in types)condition.Items.Add(PetRule.ActionName(action));
        condition.SelectedIndex=Array.IndexOf(types,kind);
        what=Caption("选择程序",26,137,112,37,bold,Ink);
        targets=Choose("要连接的目标",138,142,270);targets.DropDownWidth=P(526);
        path=Field("文件夹路径",146,144,284);
        number=Number("触发阈值",138,142,119,1,360,45);
        unit=Caption("分钟",271,137,238,37,body,Ink);
        browse=ButtonAt("浏览…",472,134,85,Browse);
        reload=ButtonAt("刷新",390,134,76,delegate{LoadChoices();});
        tip=Caption("",138,180,420,55,small,Muted);
        Caption("提醒文字",26,242,108,37,bold,Ink);
        message=Field("提醒文字",150,250,391);message.MaxLength=120;
        Caption(kind=="flash"?"「{详情}」代表程序名，无法识别发信人。":"可用「{详情}」插入文件名、歌名或当前数值。",138,280,430,26,small,Muted);
        Caption("桌宠动作",26,317,112,37,bold,Ink);
        pose=Choose("桌宠动作",138,323,148);
        pose.Items.AddRange(new object[]{"陪伴","休息","摇铃","挥手","开心","抱星星","喝茶","戴耳机"});
        Caption("显示时长",306,317,94,37,bold,Ink);
        seconds=Number("气泡显示秒数",409,323,93,2,30,8);
        Caption("秒",516,317,38,37,body,Muted);
        status=Caption("",27,368,530,84,small,Muted);
        ButtonAt("试发气泡",26,476,121,()=>Submit(false));
        var cancel=ButtonAt("取消",327,476,97,()=>{DialogResult=DialogResult.Cancel;Close();});
        save=ButtonAt("保存并启用",436,476,122,()=>Submit(true),true);
        CancelButton=cancel;
        message.Text=existing==null?PetRule.DefaultText(kind):existing.Template;
        pose.SelectedIndex=Array.IndexOf(PetArt.Poses,existing==null?PetRule.DefaultPose(kind):existing.Pose);
        if(existing!=null){seconds.Value=existing.Seconds;if(kind=="file")path.Text=existing.Target;}
        targets.SelectedIndexChanged+=delegate{TargetChanged();};
        condition.SelectedIndexChanged+=delegate{
            string newKind=types[condition.SelectedIndex];
            if(message.Text==PetRule.DefaultText(kind))message.Text=PetRule.DefaultText(newKind);
            if(pose.SelectedIndex==Array.IndexOf(PetArt.Poses,PetRule.DefaultPose(kind)))
                pose.SelectedIndex=Array.IndexOf(PetArt.Poses,PetRule.DefaultPose(newKind));
            kind=newKind;LayoutFields();
        };
        LayoutFields();
        Shown+=delegate{if(!IsNumber&&kind!="file")LoadChoices();};
    }
    private void LayoutFields(){
        bool file=kind=="file";
        number.Visible=unit.Visible=IsNumber;targets.Visible=!file&&!IsNumber;path.Visible=file;
        reload.Visible=!file&&!IsNumber;browse.Visible=IsApp||file;
        targets.Width=P(IsApp?244:326);reload.Left=P(IsApp?389:480);
        what.Text=IsNumber?(kind=="break"?"连续使用":"电量不高于"):file?"保存位置":kind=="music"?"播放器":kind=="tab"?"选择标签页":"选择程序";
        if(IsNumber){
            number.Maximum=kind=="break"?360:99;unit.Text=kind=="break"?"分钟":"%";
            number.Value=original!=null&&original.Kind==kind?Int32.Parse(original.Target):kind=="break"?45:20;
        }
        switch(kind){
            case "battery":tip.Text="仅使用电池时提醒。接通电源或电量恢复后可再次触发。";break;
            case "break":tip.Text="每满一个周期提醒一次。离开电脑 5 分钟或休眠后重新计时。";break;
            case "file":tip.Text="选择浏览器下载目录或软件导出目录。只检查新增文件，不含子文件夹。";break;
            case "exit":tip.Text="可选正在运行的程序，或浏览选择 .exe。全部同路径进程退出后提醒。";break;
            case "start":tip.Text="程序下次启动时提醒。已在运行的程序不会立即触发。";break;
            case "flash":tip.Text="选择微信、QQ 等程序。仅检测任务栏闪烁，不读取消息内容或托盘红点。";break;
            case "music":tip.Text="播放一首歌后刷新。仅支持向 Windows 提供曲目信息的播放器。";break;
            default:tip.Text="选择具体标签页，只提醒一次。若列表里没有网页，可选浏览器内共享。";break;
        }
        if(!loading)Hint();Invalidate();
    }
    private void Hint(){
        status.ForeColor=Muted;
        status.Text=kind=="tab"?"标签页仅在本次运行中有效，关闭后不会保存浏览记录。":
            kind=="flash"?"收到提示时只显示桌宠气泡，不打开聊天软件。":
            kind=="music"?"切歌时小铃会跟着音乐动一动，不会额外播放声音。":
            "规则保存在本机，启动小铃后自动生效。时笺的到点提醒优先显示。";
    }
    private void TargetChanged(){
        int index=targets.SelectedIndex-1;
        if(index<0||index>=choices.Count)return;
        var item=choices[index];
        hover.SetToolTip(targets,IsApp?item.Key:item.Value);
        if(item.Key.StartsWith("helper|")){
            tip.Text="保存后请在浏览器里共享指定标签，并保留辅助页。停止共享也会触发提醒。";
            Feedback("将打开本机辅助页。只共享要监视的单个标签页，请勿选择整个屏幕。",false);
        }else{
            if(kind=="tab")tip.Text="只在这个标签页关闭时提醒一次，不监视整个浏览器。";
            Hint();
        }
    }
    private void Populate(string key){
        targets.BeginUpdate();targets.Items.Clear();
        targets.Items.Add(kind=="tab"?"请选择网页或浏览器":kind=="music"?"请选择播放器":"请选择正在运行的程序");
        foreach(var c in choices)targets.Items.Add(c.Value);
        targets.SelectedIndex=choices.FindIndex(c=>c.Key==key)+1;
        targets.EndUpdate();
    }
    private async void LoadChoices(){
        if(loading)return;
        string requested=kind;
        string key=targets.SelectedIndex>0?choices[targets.SelectedIndex-1].Key:
            original!=null&&!original.Done&&!original.Target.StartsWith("helper|")?original.Target:"";
        int token=++seq;
        loading=true;targets.Enabled=reload.Enabled=false;Feedback("正在读取可选目标…",false);
        try{
            var found=await Task.Run(()=>requested=="tab"||requested=="music"?PetTitleSensor.ListTargets(requested):PetAppSensor.ListPrograms());
            if(IsDisposed||token!=seq)return;
            choices.Clear();choices.AddRange(found);
            if(original!=null&&kind!="tab"&&key!=""&&!choices.Any(x=>x.Key==key))choices.Add(new Choice(key,original.Name));
            if(kind=="flash")choices.Sort((a,b)=>Rank(a.Key).CompareTo(Rank(b.Key)));
            if(choices.Count==0)Feedback(kind=="tab"?"没有发现可用的标签页。请打开 Edge 或 Chrome 的普通窗口，再点刷新。":
                kind=="music"?"未读取到播放器，请先播放音乐，再点刷新。":"未发现可选程序，也可以浏览选择 .exe。",true);
            else Hint();
            Populate(key);
        }catch(Exception){if(!IsDisposed&&token==seq)Feedback("暂时无法读取目标。请打开相应程序后重试。",true);}
        finally{if(!IsDisposed&&token==seq){loading=false;targets.Enabled=reload.Enabled=true;}}
    }
    private static int Rank(string file){
        string stem=Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
        return stem=="wechat"||stem=="weixin"||stem=="qq"||stem=="tim"?0:1;
    }
    private void Browse(){
        if(kind=="file"){
            using(var dlg=new FolderBrowserDialog{Description="选择下载或导出文件夹",ShowNewFolderButton=true,SelectedPath=path.Text}){
                if(dlg.ShowDialog(this)==DialogResult.OK){path.Text=dlg.SelectedPath;Hint();}
            }
        }else{
            using(var dlg=new OpenFileDialog{Filter="应用程序 (*.exe)|*.exe",CheckFileExists=true,Multiselect=false,Title="选择要监视的程序"}){
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                ++seq;loading=false;targets.Enabled=reload.Enabled=true;
                if(!choices.Any(x=>String.Equals(x.Key,dlg.FileName,StringComparison.OrdinalIgnoreCase)))
                    choices.Insert(0,new Choice(dlg.FileName,Path.GetFileNameWithoutExtension(dlg.FileName)));
                Populate(choices.First(x=>String.Equals(x.Key,dlg.FileName,StringComparison.OrdinalIgnoreCase)).Key);
            }
        }
    }
    private void Feedback(string text,bool error){status.Text=text;status.ForeColor=error?ErrorInk:Green;}
    private void Submit(bool persist){
        string text=message.Text.Trim();
        if(text.Length==0){Feedback("请输入想让小铃说的话。",true);return;}
        var rule=new PetRule{Id=original==null?Guid.NewGuid().ToString("N"):original.Id,Kind=kind,
            Enabled=true,Template=text,Seconds=(int)seconds.Value,Pose=PetArt.Poses[pose.SelectedIndex]};
        if(IsNumber){rule.Target=number.Value.ToString("0");rule.Name=rule.Target+(kind=="battery"?"%":" 分钟");}
        else if(kind=="file"){
            rule.Target=path.Text.Trim();rule.Name=rule.Target;
            if(persist&&(!rule.Valid()||!Directory.Exists(rule.Target))){Feedback("请选择一个可用的本机文件夹。",true);return;}
        }else if(targets.SelectedIndex>0&&!loading){
            var item=choices[targets.SelectedIndex-1];rule.Target=item.Key;rule.Name=PetProtocol.Clean(item.Value,512);
        }else if(persist){Feedback("请先选择要连接的目标。",true);return;}
        if(!persist){
            if(String.IsNullOrEmpty(rule.Name))rule.Name=Category(kind);
            if(links.Preview(rule))Feedback("已送到桌宠。试发不会创建规则。",false);
            else Feedback("暂时无法显示这条消息，请稍后重试。",true);
            return;
        }
        string error=links.Save(rule);
        if(error!=null){Feedback(error,true);return;}
        DialogResult=DialogResult.OK;Close();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);Well(e.Graphics,138,241,417,39);
        if(kind=="file")Well(e.Graphics,138,135,320,39);
        using(var p=new Pen(C(0xEDE9F5),scale))e.Graphics.DrawLine(p,P(26),P(459),P(558),P(459));
    }
#if CHECK_PREVIEW
    internal void TestSave(){save.PerformClick();}
    internal void TestFolder(string folder){path.Text=folder;seconds.Value=3;}
#endif
    protected override void Dispose(bool disposing){if(disposing&&!IsDisposed){seq++;hover.Dispose();}base.Dispose(disposing);}
}
