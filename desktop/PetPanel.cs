using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

// Closing this window leaves the independent floating companion and the tray alive.
internal sealed partial class PetPanel : Form
{
    private static Color C(int rgb){return PetInk.C(rgb);}
    private static readonly Color Ink=C(0x30294E),Violet=C(0x6A4BBC),Muted=C(0x716C88),Lilac=C(0xF2EFFC),Green=C(0x167668);
    private readonly float scale;
    private readonly List<Font> faces=new List<Font>();
    private readonly List<Control> home=new List<Control>(),apps=new List<Control>();
    private readonly ToolTip tips=new ToolTip{AutoPopDelay=12000};
    private readonly Timer refresh=new Timer{Interval=75},copyDelay=new Timer{Interval=2000};
    private readonly Stopwatch motion=Stopwatch.StartNew();
    private readonly Bitmap sky;
    private readonly Bitmap[] poses;
    private readonly PetButton[] reactions=new PetButton[4];
    private readonly PetButton visibility,open,connect,permission,copy,rest;
    private readonly PetSlider slider;
    private readonly TextBox example;
    private readonly Font title,body,small,bold,heading,speech;
    private readonly Action<string> play;
    private readonly bool installed;
    private bool appsPage,shown,connected,accepts,alarm;
    private string nickname="小铃",source="",line="";
    private int frame,quietFrame;
    private long poseAt;
    private int Px(double value){return (int)Math.Round(value*scale);}
    private Rectangle R(double x,double y,double w,double h){return new Rectangle(Px(x),Px(y),Px(w),Px(h));}
    private Font Face(int size,bool strong=false)
    {
        var f=new Font("Microsoft YaHei UI",size*scale,strong?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        faces.Add(f);return f;
    }
    private PetButton ButtonAt(List<Control> group,string text,string art,int x,int y,int w,int h,
        Color fill,Color ink,Font face,Action click,bool glass=false)
    {
        var b=new PetButton(scale,fill,glass?sky:null){Text=text,Art=art,Bounds=R(x,y,w,h),Font=face,ForeColor=ink,AccessibleName=text};
        b.Click+=delegate{click();};
        group.Add(b);Controls.Add(b);return b;
    }
    internal PetPanel(Action openOffice,Action toggleVisibility,Action demo,Action<bool> allow,
        Action<string> interact,Action<int> resize,Action recenter,PetLinks manager,Action chat,Action together=null)
    {
        Text="小铃 · 桌面伙伴";
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        BackColor=Color.White;DoubleBuffered=true;KeyPreview=true;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var work=Screen.FromPoint(Cursor.Position).WorkingArea;
        using(var g=CreateGraphics())scale=Math.Min(Math.Max(1,g.DpiX/96f),Math.Min(work.Width/796f,work.Height/608f));
        ClientSize=new Size(Px(760),Px(536));
        play=interact;
        installed=File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"时笺.exe"));
        title=Face(26,true);heading=Face(18,true);body=Face(15);bold=Face(15,true);small=Face(13);speech=Face(16,true);
        Font=body;
        sky=new Bitmap(Px(760),Px(322),PixelFormat.Format32bppPArgb);
        using(var src=PetArt.Image("pet-sky.png"))
        using(var g=Graphics.FromImage(sky)){
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.DrawImage(src,new Rectangle(0,0,sky.Width,sky.Height),0,0,src.Width,src.Height,GraphicsUnit.Pixel);
        }
        poses=PetArt.Load(Px(282));
        var glass=Color.FromArgb(82,49,35,104);
        if(together!=null)ButtonAt(home,"一起看屏幕","eye",331,19,139,41,glass,Color.White,bold,together,true);
        rest=ButtonAt(home,"小睡一下","moon",480,19,122,41,glass,Color.White,bold,()=>play("rest"),true);
        tips.SetToolTip(rest,"安静休息，时笺和其他应用的消息照常提醒");
        ButtonAt(home,"应用连接","link",612,19,122,41,glass,Color.White,bold,()=>SelectPage(true),true);
        string[] labels={"摸摸头","送星星","喝杯茶","听小曲"};
        int[] fills={0xFFF0F5,0xFFF6E2,0xE8F8F4,0xF1EDFF},inks={0x9A416F,0x976326,0x25756A,0x6744AC};
        for(int i=0;i<4;i++){
            string gesture=PetArt.Poses[i+4];
            reactions[i]=ButtonAt(home,labels[i],gesture,26+i*180,342,168,64,C(fills[i]),C(inks[i]),heading,()=>play(gesture));
        }
        tips.SetToolTip(reactions[3],"播放一小段八音盒旋律，再点一次停止");
        slider=new PetSlider(resize){Bounds=R(105,420,229,40),BackColor=Color.White};
        tips.SetToolTip(slider,"拖动调整桌宠大小，双击恢复 100%");
        home.Add(slider);Controls.Add(slider);
        var reset=ButtonAt(home,"回到右下角","find",452,418,145,44,Lilac,Violet,bold,recenter);
        tips.SetToolTip(reset,"将桌宠移到当前屏幕的右下角");
        visibility=ButtonAt(home,"隐藏桌宠","hide",608,418,126,44,Lilac,Violet,bold,toggleVisibility);
        open=ButtonAt(home,"打开时笺","open",135,488,113,36,Color.White,Violet,bold,openOffice);
        SetupHub(manager,chat,openOffice,together);
        ButtonAt(apps,"返回连接","back",24,26,122,42,glass,Color.White,bold,()=>SelectPage(true),true);
        connect=ButtonAt(apps,"打开时笺","open",604,128,128,44,Lilac,Violet,bold,openOffice);
        permission=ButtonAt(apps,"已开启","",620,215,112,44,Lilac,Violet,bold,()=>allow(!accepts));
        var test=ButtonAt(apps,"试发气泡","",482,314,117,44,Lilac,Violet,bold,demo);
        tips.SetToolTip(test,"显示一条小铃的示例消息，时笺提醒优先");
        string command="& '"+Application.ExecutablePath.Replace("'","''")+"' --say '文件已导出' --from '我的工具' --pose wave --seconds 6";
        example=new TextBox{Multiline=true,ReadOnly=true,WordWrap=true,BorderStyle=BorderStyle.None,
            Text=command,BackColor=C(0xF6F5FC),ForeColor=Ink,Font=body,Bounds=R(47,388,666,64),
            AccessibleName="PowerShell 发送气泡示例",ShortcutsEnabled=true};
        apps.Add(example);Controls.Add(example);
        copy=ButtonAt(apps,"复制命令","",612,314,120,44,Violet,Color.White,bold,delegate{
            copyDelay.Stop();
            try{Clipboard.SetText(command);copy.Text="已复制";}
            catch(System.Runtime.InteropServices.ExternalException){example.Focus();example.SelectAll();copy.Text="请按 Ctrl+C";}
            copyDelay.Start();
        });
        copyDelay.Tick+=delegate{copyDelay.Stop();copy.Text="复制命令";};
        refresh.Tick+=delegate{
            if(!appsPage && Visible && WindowState!=FormWindowState.Minimized)Invalidate(R(205,0,330,322),false);
        };
        VisibleChanged+=delegate{refresh.Enabled=Visible&&!appsPage;};
        SelectPage(false);
    }

    internal void SelectPage(bool connections)
    {
        appsPage=connections;
        SuspendLayout();
        foreach(var item in home)item.Visible=!connections;
        SwitchHub(connections?1:0);
        open.Visible=!connections&&(installed||connected);
        connect.Visible=false;
        Text=connections?"小铃 · 应用连接":"小铃 · 桌面伙伴";
        refresh.Enabled=Visible&&!appsPage;
        ResumeLayout();Invalidate();
    }
    internal void RefreshStatus(string name,bool linked,bool visible,bool receive,string lastSource,int percent,bool resting)
    {
        nickname=String.IsNullOrWhiteSpace(name)?"小铃":name;connected=linked;shown=visible;accepts=receive;
        source=lastSource??"";
        rest.Text=rest.AccessibleName=resting?"叫醒她":"小睡一下";
        rest.Art=resting?"sun":"moon";
        visibility.Text=visibility.AccessibleName=visible?"隐藏桌宠":"显示桌宠";
        visibility.Art=visible?"hide":"eye";
        permission.Text=accepts?"已开启":"已关闭";
        permission.AccessibleName="接收其他应用的消息，"+permission.Text+"，点击切换";
        permission.ForeColor=accepts?Green:Muted;
        tips.SetToolTip(permission,accepts?"关闭来自其他应用的消息":"允许本机应用发送消息");
        slider.Value=percent;
        open.Visible=!appsPage&&(installed||connected);
        connect.Visible=section==3&&(installed||connected);
        hubOpen.Visible=section==1&&(installed||connected);
        Invalidate();
    }
    internal void ShowPose(string pose,string text,bool urgent,int quiet)
    {
        int i=Math.Max(0,Array.IndexOf(PetArt.Poses,pose));
        if(frame==i&&text==line&&alarm==urgent&&quiet==quietFrame)return;
        frame=i;line=text??"";alarm=urgent;quietFrame=quiet;poseAt=motion.ElapsedMilliseconds;
        for(int j=0;j<4;j++){
            reactions[j].Selected=i==4+j;reactions[j].Invalidate();
        }
        reactions[3].Text=reactions[3].AccessibleName=i==7?"停一下":"听小曲";
        AccessibleDescription=Greeting();
        if(!appsPage)Invalidate(R(0,0,760,322));
    }

    private string Greeting()
    {
        if(!string.IsNullOrWhiteSpace(line))return line;
        if(!shown)return "想我了就叫我出来呀。";
        if(frame==1)return "我眯一会儿，提醒照常哦。";
        if(quietFrame==5)return "给你攒了一点星光。";
        if(quietFrame==6)return "慢慢喝一口热茶～";
        if(quietFrame==3)return "嗨，我还在这里呀。";
        int hour=DateTime.Now.Hour;
        if(hour<6)return "夜深啦，早点休息哦。";
        if(hour<11)return "早呀，今天也一起加油！";
        if(hour<14)return "忙了半天，喝口水吧。";
        if(hour<18)return "下午好，来摸摸我的头？";
        return "晚上好，今天辛苦啦！";
    }
    private void Label(Graphics g,string s,Font f,Color c,int x,int y,int w,int h,bool center=false)
    {
        PetInk.Write(g,s,f,c,R(x,y,w,h),center);
    }
    private void Divider(Graphics g,int y)
    {
        using(var p=new Pen(C(0xEDEAF6),Math.Max(1,scale*.8f)))g.DrawLine(p,Px(27),Px(y),Px(733),Px(y));
    }
    private void PaintHome(Graphics g)
    {
        g.DrawImageUnscaled(sky,0,0);
        Label(g,nickname,title,Color.White,66,14,260,41);
        using(var b=new SolidBrush(shown?C(0x88F0D3):C(0xDED9F6)))g.FillEllipse(b,R(70,64,8,8));
        Label(g,shown?"陪伴中":"桌宠已隐藏",small,Color.White,84,55,125,25);
        long now=motion.ElapsedMilliseconds,t=now-poseAt;
        int showFrame=quietFrame!=0?quietFrame:frame==0&&now%5700>5520?1:frame;
        double y=38+2.5*Math.Sin(now/740.0);
        double x=239;
        if(frame==4||frame==2)y-=12*Math.Abs(Math.Sin(t/123.0))*Math.Exp(-t/820.0);
        if(frame==7){x+=5*Math.Sin(t/152.0);y-=4*Math.Abs(Math.Sin(t/152.0));}
        if(frame==6)y+=2*Math.Sin(t/330.0);
        for(int k=0;k<5;k++){
            double pulse=(1+Math.Sin(now/615.0+k*2.8))/2;
            double sx=k<3?222+14*k:498+16*(k-3),sy=k<3?179-57*k:52+151*(k-3);
            PetInk.Spark(g,Px(sx),Px(sy),Px(2+5*pulse),Color.FromArgb(110+(int)(145*pulse),255,240,204));
        }
        for(int j=0;j<6;j++)using(var b=new SolidBrush(Color.FromArgb(10,65,35,114)))
            g.FillEllipse(b,R(274+j*6,286+j,212-j*12,23-j*2));
        g.DrawImageUnscaled(poses[showFrame],Px(x),Px(y));
        if(frame>=4&&t<3300)for(int i=0;i<7;i++){
            double u=(t+250-i*295)/1250.0;
            if(u<=0||u>=1)continue;
            double rise=Math.Sin(Math.PI*u);
            double ix=i%2==0?248-26*rise:487+27*rise;
            PetInk.Icon(g,PetArt.Poses[frame],Px(ix),Px(235-138*u),Px(22*rise+2),Color.White);
        }
        string greeting=Greeting();
        int bw=Math.Max(115,Math.Min(221,(int)Math.Ceiling(g.MeasureString(greeting,speech).Width/scale)+32));
        int bh=greeting.Length>22?89:greeting.Length>11?66:47;
        int bx=501,by=122-bh/2;
        Color cream=alarm?C(0xFFF1CE):C(0xFFFCFF);
        PetInk.Box(g,Px(bx),Px(by+4),Px(bw),Px(bh),Px(19),Color.FromArgb(30,44,28,93));
        using(var b=new SolidBrush(cream))g.FillPolygon(b,new[]{new Point(Px(bx+10),Px(by+bh-29)),
            new Point(Px(bx-11),Px(by+bh-9)),new Point(Px(bx+17),Px(by+bh-13))});
        PetInk.Box(g,Px(bx),Px(by),Px(bw),Px(bh),Px(19),cream);
        PetInk.Write(g,greeting,speech,Ink,R(bx+11,by+3,bw-22,bh-6),true,true);
        Label(g,"桌宠大小",bold,Ink,26,419,79,42);
        Label(g,slider.Value+"%",bold,Violet,339,419,82,42);
        Divider(g,479);
        PetInk.Icon(g,"clock",Px(27),Px(496),Px(21),connected?Green:Muted);
        Label(g,connected?"时笺已连接":installed?"时笺未连接":"独立运行",small,connected?Green:Muted,54,488,99,36);
        Label(g,installed||connected?"单击摸头  ·  双击打开时笺  ·  拖动换位置":"单击摸头  ·  双击回到主页  ·  拖动换位置",small,Muted,431,488,310,36,true);
    }
    private void PaintApps(Graphics g)
    {
        var state=g.Save();g.SetClip(R(0,0,760,94),CombineMode.Intersect);
        g.DrawImageUnscaled(sky,0,0);g.Restore(state);
        Label(g,"高级接入",title,Color.White,244,18,272,55,true);
        PetInk.Icon(g,"clock",Px(29),Px(132),Px(34),Green);
        Label(g,connected?"时笺已连接":"时笺未连接",heading,connected?Green:Ink,78,114,410,35);
        Label(g,installed||connected?"计时和行程由时笺管理，提醒到点时优先显示。":"把时笺.exe 和小铃.exe 放在同一文件夹，运行两者即可连接。",body,Muted,78,150,634,30);
        Divider(g,194);
        PetInk.Icon(g,"link",Px(29),Px(221),Px(34),Violet);
        Label(g,"接收本机命令行消息",heading,Ink,78,203,470,35);
        Label(g,"关闭后，时笺提醒和「我的联动」仍然有效。",body,Muted,78,238,535,30);
        Divider(g,287);
        Label(g,"PowerShell 示例",heading,Ink,28,315,406,40);
        PetInk.Box(g,Px(28),Px(371),Px(704),Px(95),Px(14),C(0xF6F5FC));
        Label(g,source.Length==0?"暂未收到其他应用的消息":"最近的消息来自  "+source,small,Muted,30,477,700,36);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);if(poses==null)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        if(!appsPage)PaintHome(g);else if(section==3)PaintApps(g);else PaintHub(g);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);Cursor=!appsPage&&(R(251,38,258,269).Contains(e.Location)||R(128,85,70,71).Contains(e.Location))?Cursors.Hand:Cursors.Default;
    }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if(!appsPage&&e.Button==MouseButtons.Left&&R(251,38,258,269).Contains(e.Location))play("pat");
        if(!appsPage&&e.Button==MouseButtons.Left&&R(128,85,70,71).Contains(e.Location))play("rest");
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if(e.KeyCode==Keys.Escape){e.Handled=true;if(section>1)SelectPage(true);else if(appsPage)SelectPage(false);else Close();}
    }
#if CHECK_PREVIEW
    internal void TryGesture(int index){reactions[index].PerformClick();}
    internal void TestSection(int target){SwitchHub(target);}
    internal void TestRow(int action){RowAction(0,action);}
#endif
    protected override void Dispose(bool disposing)
    {
        if(disposing&&!IsDisposed){
            if(links!=null)links.Changed-=RefreshHub;
            refresh.Dispose();copyDelay.Dispose();tips.Dispose();
            if(sky!=null)sky.Dispose();
            if(poses!=null)foreach(var b in poses)b.Dispose();
            foreach(var font in faces)font.Dispose();
        }
        base.Dispose(disposing);
    }
}
