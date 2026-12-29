using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Collections.Generic;
using System.Windows.Forms;

internal sealed partial class PetPanel
{
    private readonly List<Control> hub=new List<Control>(),saved=new List<Control>();
    private readonly PetButton[,] rowButtons=new PetButton[4,4];
    private PetButton hubOpen,myRules,previous,next;
    private PetLinks links;
    private int section,page;
    private static readonly string[] presets={"exit","file","tab","music","flash","break"};
    private void SetupHub(PetLinks manager,Action chat,Action office,Action together)
    {
        links=manager;links.Changed+=RefreshHub;
        var glass=Color.FromArgb(82,49,35,104);
        ButtonAt(hub,"返回主页","back",24,20,116,41,glass,Color.White,bold,()=>SelectPage(false),true);
        if(together!=null)ButtonAt(hub,"一起看屏幕","",484,20,126,41,glass,Color.White,bold,together,true);
        ButtonAt(hub,"AI 聊天","",620,20,114,41,glass,Color.White,bold,chat,true);
        hubOpen=ButtonAt(hub,"打开时笺","open",614,93,120,41,Lilac,Violet,bold,office);
        myRules=ButtonAt(hub,"我的联动","",584,161,150,41,Violet,Color.White,bold,()=>{page=0;SwitchHub(2);});
        string[] titles={"游戏与应用","下载与导出","浏览器标签","音乐播放器","消息提示","电脑状态"};
        string[] notes={"启动或退出时提醒","新文件保存完成","关闭指定网页时提醒","切歌时显示曲名","微信、QQ 来消息时提醒","休息提醒与低电量"};
        int[] accents={0x7350BF,0x167867,0x4165BD,0xB3477F,0xA6651B,0x36749B};
        int[] tints={0xF4F0FF,0xEAF9F4,0xEEF4FF,0xFFF0F6,0xFFF6E6,0xEBF7FC};
        for(int i=0;i<6;i++){
            string kind=presets[i];
            var tile=new LinkTile(scale,titles[i],notes[i],i,C(accents[i]),C(tints[i]),bold,small){
                Bounds=R(26+(i%3)*240,214+(i/3)*119,228,109)};
            tile.Click+=delegate{EditRule(kind,null);};
            hub.Add(tile);Controls.Add(tile);
        }
        ButtonAt(hub,"高级接入","link",602,474,132,40,Lilac,Violet,bold,()=>SwitchHub(3));
        ButtonAt(saved,"返回连接","back",24,20,116,41,glass,Color.White,bold,()=>SelectPage(true),true);
        ButtonAt(saved,"添加联动","",620,20,114,41,glass,Color.White,bold,()=>SelectPage(true),true);
        for(int i=0;i<4;i++){
            for(int j=0;j<4;j++){
                int index=i,action=j;
                var btn=ButtonAt(saved,new[]{"试发","编辑","暂停","删除"}[j],"",455+j*71,112+i*91,64,38,
                    j==3?C(0xFFF0F4):Lilac,j==3?C(0xAC3E67):Violet,small,()=>RowAction(index,action));
                rowButtons[i,j]=btn;
            }
        }
        previous=ButtonAt(saved,"上一页","",534,473,92,39,Lilac,Violet,small,()=>{page--;RefreshHub();});
        next=ButtonAt(saved,"下一页","",640,473,92,39,Lilac,Violet,small,()=>{page++;RefreshHub();});
    }
    private void SwitchHub(int view)
    {
        section=view;
        foreach(var c in hub)c.Visible=view==1;
        foreach(var c in saved)c.Visible=view==2;
        foreach(var c in apps)c.Visible=view==3;
        hubOpen.Visible=view==1&&(connected||installed);
        connect.Visible=view==3&&(connected||installed);
        RefreshHub();
    }
    private void RefreshHub(){
        if(IsDisposed||!appsPage)return;
        int count=links.Items.Count;
        myRules.Text=myRules.AccessibleName="我的联动  "+count+"  ›";
        page=Math.Max(0,Math.Min(page,(count-1)/4));
        for(int i=0;i<4;i++){
            PetRule rule=i+page*4<count?links.Items[i+page*4]:null;
            for(int j=0;j<4;j++){
                var b=rowButtons[i,j];b.Visible=section==2&&rule!=null;
                if(rule==null)continue;
                if(j==2)b.Text=rule.Enabled?"暂停":rule.Done?"重选":"启用";
                b.AccessibleName=b.Text+" "+rule.Summary;
                tips.SetToolTip(b,rule.Summary+"\n"+(rule.LastText==""?rule.Template:"上次提醒　"+rule.LastText));
            }
        }
        previous.Visible=section==2&&page>0;next.Visible=section==2&&(page+1)*4<count;
        Invalidate();
    }
    private void RowAction(int row,int action)
    {
        int at=page*4+row;
        if(at>=links.Items.Count)return;
        PetRule r=links.Items[at];string error=null;
        if(action==0){
            if(!links.Preview(r))error="当前等待显示的消息较多，稍后再试。";
        }else if(action==1||(action==2&&!r.Enabled&&(r.Done||r.Target.StartsWith("helper|"))))EditRule(r.Kind,r);
        else if(action==2){
            var changed=r.Copy();changed.Enabled=!changed.Enabled;
            error=links.Save(changed);
        }else if(MessageBox.Show(this,"删除「"+r.Summary+"」这条联动吗？\n原来的软件和文件不会受影响。","删除联动",
            MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.OK)error=links.Delete(r);
        if(error!=null)MessageBox.Show(this,error,"小铃");
    }
    private void EditRule(string kind,PetRule rule)
    {
        using(var editor=new PetEditor(links,kind,rule)){
            if(editor.ShowDialog(this)==DialogResult.OK){
                if(rule==null)page=0;
                SwitchHub(2);
            }
        }
    }
    private void PaintHub(Graphics g)
    {
        var state=g.Save();g.SetClip(R(0,0,760,80),CombineMode.Intersect);
        g.DrawImageUnscaled(sky,0,0);g.Restore(state);
        Label(g,section==2?"我的联动":"应用管理中心",title,Color.White,185,9,390,60,true);
        if(section==1){
            PetInk.Icon(g,"clock",Px(28),Px(99),Px(30),Green);
            Label(g,"时笺",bold,Ink,68,95,52,36);
            Label(g,connected?"已连接":installed?"未连接":"独立运行",small,connected?Green:Muted,118,95,78,36);
            Label(g,connected?"行程和计时提醒优先显示。":installed?"打开时笺后会自动连接。":"把两个程序放在同一文件夹，运行后即可连接。",small,Muted,203,95,415,36);
            Divider(g,147);
            Label(g,"添加联动",heading,Ink,26,158,132,44);
            Label(g,"选择一种场景，设置小铃何时提醒你。",small,Muted,131,160,431,42);
            Label(g,links.LoadError??"只监视你保存的目标。关闭主页后，已启用的联动继续运行。",small,links.LoadError==null?Muted:C(0xAD4066),27,472,567,45);
        }else{
            int count=links.Items.Count;
            if(count==0){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(poses[5],R(300,135,160,160));
                Label(g,"还没有添加联动",heading,Ink,100,309,560,39,true);
                Label(g,"点右上角的「添加联动」，先选一个想让小铃留意的场景。",body,Muted,24,356,712,36,true);
            }
            for(int i=0;i<4&&i+page*4<count;i++){
                var rule=links.Items[i+page*4];int y=92+i*91;
                using(var b=new SolidBrush(rule.Enabled?C(0x42BD9A):C(0xBCB7CA)))g.FillEllipse(b,R(29,y+15,9,9));
                Label(g,rule.Summary,bold,Ink,48,y+4,395,29);
                Label(g,rule.Status+(rule.Last==""?"":"  ·  "+rule.Last),small,rule.Enabled?Green:Muted,48,y+31,395,23);
                Label(g,rule.LastText==""?rule.Template:rule.LastText,small,Muted,48,y+54,395,22);
                Divider(g,y+83);
            }
            if(count>0)Label(g,"共 "+count+" 条联动　 第 "+(page+1)+" / "+((count+3)/4)+" 页",small,Muted,27,471,450,43);
        }
    }
}

internal sealed class LinkTile : Button
{
    private readonly string note;
    private readonly Color accent,fill;
    private readonly int kind;
    private readonly Font sub;
    private readonly float s;
    private bool hovered;
    internal LinkTile(float scale,string title,string line,int index,Color color,Color bg,Font main,Font minor){
        s=scale;Text=title;note=line;kind=index;accent=color;fill=bg;Font=main;sub=minor;
        AccessibleName=title+"，"+line;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        DoubleBuffered=true;Cursor=Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hovered=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hovered=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(Color.White);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        PetInk.Box(g,1,1,Width-2,Height-2,17*s,fill);
        using(var outline=PetInk.Shape(1,1,Width-2,Height-2,17*s))
        using(var p=new Pen(Color.FromArgb(hovered?175:35,accent),s))g.DrawPath(p,outline);
        PetInk.Write(g,Text,Font,PetInk.C(0x30294E),new RectangleF(59*s,18*s,133*s,34*s));
        PetInk.Write(g,note,sub,PetInk.C(0x665E80),new RectangleF(19*s,57*s,202*s,34*s));
        var state=g.Save();g.ScaleTransform(s,s);
        using(var pen=new Pen(accent,2.1f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
            g.DrawLine(pen,196,35,208,35);g.DrawLine(pen,202,29,202,41);
            g.TranslateTransform(18,19);
            if(kind==0){
                using(var shape=new GraphicsPath()){
                    shape.AddBezier(3,14,5,3,10,7,16,7);shape.AddBezier(16,7,24,7,27,3,30,18);
                    shape.AddBezier(30,18,34,31,26,28,22,22);shape.AddLine(22,22,11,22);
                    shape.AddBezier(11,22,3,31,0,27,3,14);g.DrawPath(pen,shape);
                }
                g.DrawLine(pen,7,15,13,15);g.DrawLine(pen,10,12,10,18);g.DrawEllipse(pen,20,15,1,1);g.DrawEllipse(pen,24,12,1,1);
            } else if(kind==1){
                g.DrawLine(pen,16,3,16,20);g.DrawLines(pen,new[]{new Point(9,13),new Point(16,20),new Point(23,13)});
                g.DrawLines(pen,new[]{new Point(4,20),new Point(4,27),new Point(28,27),new Point(28,20)});
            }else if(kind==2){
                using(var path=PetInk.Shape(2,5,29,23,5))g.DrawPath(pen,path);
                g.DrawLine(pen,2,12,31,12);g.DrawLine(pen,8,8,10,8);g.DrawLine(pen,14,8,16,8);
            }else if(kind==3){
                g.DrawLines(pen,new[]{new Point(11,23),new Point(11,8),new Point(27,4),new Point(27,20)});
                g.DrawLine(pen,11,13,27,9);
                using(var b=new SolidBrush(accent)){g.FillEllipse(b,2,20,10,8);g.FillEllipse(b,18,17,10,8);}
            }else if(kind==4){
                using(var path=PetInk.Shape(2,4,29,21,7))g.DrawPath(pen,path);
                g.DrawLines(pen,new[]{new Point(9,25),new Point(8,30),new Point(16,25)});
                for(int k=0;k<3;k++)g.DrawEllipse(pen,9+k*6,14,1,1);
            }else{
                using(var path=PetInk.Shape(2,4,29,19,4))g.DrawPath(pen,path);
                g.DrawLine(pen,16,23,16,29);g.DrawLine(pen,10,29,22,29);
                g.DrawLines(pen,new[]{new Point(7,14),new Point(12,14),new Point(15,10),new Point(19,18),new Point(22,14),new Point(26,14)});
            }
        }
        g.Restore(state);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-5));
    }
}
