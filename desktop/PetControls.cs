using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

internal static class PetInk
{
    internal static Color C(int rgb){return Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);}
    internal static GraphicsPath Shape(float x,float y,float w,float h,float r)
    {
        var path=new GraphicsPath();
        float d=Math.Min(2*r,Math.Min(w,h));
        path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
        path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    internal static void Box(Graphics g,float x,float y,float w,float h,float r,Color bg)
    {
        using(var path=Shape(x,y,w,h,r))using(var b=new SolidBrush(bg))g.FillPath(b,path);
    }
    internal static void Spark(Graphics g,float x,float y,float r,Color color)
    {
        float a=r*.24f;
        using(var b=new SolidBrush(color))g.FillPolygon(b,new[]{new PointF(x,y-r),new PointF(x+a,y-a),new PointF(x+r,y),new PointF(x+a,y+a),
            new PointF(x,y+r),new PointF(x-a,y+a),new PointF(x-r,y),new PointF(x-a,y-a)});
    }
    internal static void Write(Graphics g,string text,Font font,Color color,RectangleF bounds,bool center=false,bool multi=false)
    {
        using(var b=new SolidBrush(color))
        using(var fmt=new StringFormat{Alignment=center?StringAlignment.Center:StringAlignment.Near,LineAlignment=StringAlignment.Center,
            FormatFlags=multi?StringFormatFlags.LineLimit:StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
            g.DrawString(text,font,b,bounds,fmt);
    }
    // Paths use the same 36-unit grid as the small decorative icons in the scene.
    internal static void Icon(Graphics g,string kind,float x,float y,float size,Color tint)
    {
        var state=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(size/36f,size/36f);
        using(var p=new Pen(tint,2.55f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
        using(var path=new GraphicsPath()) {
            if(kind=="pat"||kind=="star"){
                bool star=kind=="star";
                p.Color=C(star?0xAD6B2A:0xBB527D);p.Width=1.65f;
                if(star){
                    path.AddBezier(16,5,17,2,19,2,20,5);
                    path.AddLine(20,5,24,12);path.AddLine(24,12,31,13);
                    path.AddBezier(31,13,34,13,34,16,32,18);
                    path.AddLine(32,18,26,23);path.AddLine(26,23,27,30);
                    path.AddBezier(27,30,27,34,25,34,23,32);
                    path.AddLine(23,32,18,29);path.AddLine(18,29,11,32);
                    path.AddBezier(11,32,8,34,7,32,8,29);
                    path.AddLine(8,29,9,23);path.AddLine(9,23,3,17);
                    path.AddBezier(3,17,1,15,3,13,5,13);
                    path.AddLine(5,13,12,12);path.CloseFigure();
                }else{
                    path.AddBezier(18,11,11,-1,0,8,3,17);
                    path.AddBezier(3,17,5,24,14,29,18,32);
                    path.AddBezier(18,32,25,27,33,22,33,15);
                    path.AddBezier(33,15,33,5,23,3,18,11);path.CloseFigure();
                }
                using(var b=new LinearGradientBrush(new Rectangle(0,0,36,34),C(star?0xFFF2AB:0xFFCCD9),C(star?0xFFB942:0xFF749D),77f))g.FillPath(b,path);
                g.DrawPath(p,path);p.Color=Color.White;p.Width=2.7f;
                if(star)g.DrawLine(p,16,12,18,8);else g.DrawArc(p,7,10,9,11,189,72);
                Spark(g,31,5,3.7f,C(star?0xEBAB43:0xE989AB));
            }else if(kind=="tea"){
                p.Width=1.8f;p.Color=C(0x377F7B);
                g.DrawEllipse(p,23,15,10,9);g.DrawLine(p,5,31,28,31);
                path.AddBezier(4,14,5,34,27,34,28,14);path.CloseFigure();
                using(var b=new SolidBrush(C(0x80D8C8)))g.FillPath(b,path);
                g.DrawPath(p,path);g.FillEllipse(Brushes.Ivory,4,10,24,7);g.DrawEllipse(p,4,10,24,7);
                using(var b=new SolidBrush(C(0xD8964D)))g.FillEllipse(b,8,12,16,3.5f);
                p.Color=C(0x67A89E);g.DrawBezier(p,13,8,15,5,10,5,13,2);g.DrawBezier(p,20,8,22,6,18,4,20,2);
                Spark(g,16,22,4,Color.White);
            }else if(kind=="music"){
                p.Color=C(0x7755AE);p.Width=5;g.DrawArc(p,5,5,26,28,166,208);
                p.Color=C(0xCCB0FF);p.Width=2;g.DrawArc(p,5,5,26,28,166,208);
                p.Color=C(0x694D9E);p.Width=1.7f;
                for(int n=0;n<2;n++)using(var piece=Shape(n==0?2:25,16,9,14,4)){
                    using(var b=new SolidBrush(C(0xC39FFF)))g.FillPath(b,piece);
                    g.DrawPath(p,piece);
                }
                g.DrawLine(p,19,15,19,23);g.DrawLine(p,19,15,22,17);
                using(var b=new SolidBrush(C(0x8661C7)))g.FillEllipse(b,14,21,6,5);
            }else if(kind=="moon"){
                path.AddBezier(19,4,2,4,-1,29,17,32);
                path.AddBezier(17,32,24,33,30,29,32,23);
                path.AddBezier(32,23,20,28,12,13,19,4);
                g.DrawPath(p,path);Spark(g,28,11,5.5f,tint);
            }else if(kind=="sun"){
                g.DrawEllipse(p,10,10,16,16);
                for(int i=0;i<8;i++){g.DrawLine(p,18,2,18,5);g.TranslateTransform(18,18);g.RotateTransform(45);g.TranslateTransform(-18,-18);}
            }else if(kind=="link"){
                g.DrawArc(p,3,10,18,16,52,270);g.DrawArc(p,15,10,18,16,231,270);g.DrawLine(p,12,18,24,18);
            }else if(kind=="eye"||kind=="hide"){
                g.DrawBezier(p,2,18,10,3,26,3,34,18);g.DrawBezier(p,2,18,10,33,26,33,34,18);
                g.DrawEllipse(p,13,13,10,10);if(kind=="hide")g.DrawLine(p,5,5,31,31);
            }else if(kind=="find"){
                g.DrawEllipse(p,6,6,24,24);g.DrawEllipse(p,15,15,6,6);
                for(int i=0;i<4;i++){g.DrawLine(p,18,2,18,9);g.TranslateTransform(18,18);g.RotateTransform(90);g.TranslateTransform(-18,-18);}
            }else if(kind=="clock"){
                g.DrawArc(p,4,4,28,28,-32,325);g.DrawLines(p,new[]{new Point(18,10),new Point(18,18),new Point(24,21)});
                using(var b=new SolidBrush(C(0xEBB34D)))g.FillEllipse(b,24,3,7,7);
            }else if(kind=="back"){
                g.DrawLines(p,new[]{new Point(21,6),new Point(9,18),new Point(21,30)});
            }else if(kind=="open"){
                g.DrawLines(p,new[]{new Point(9,8),new Point(27,8),new Point(27,26)});g.DrawLine(p,27,8,8,27);
            }
        }
        g.Restore(state);
    }
}

internal sealed class PetButton : Button
{
    internal string Art;
    internal bool Selected;
    private readonly float scale;
    private readonly Color fill;
    private readonly Bitmap sky;
    private bool over,down;
    internal PetButton(float factor,Color back,Bitmap image)
    {
        scale=factor;fill=back;sky=image;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;
        UseVisualStyleBackColor=false;BackColor=Color.White;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);down=over=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        if(sky!=null)g.DrawImage(sky,ClientRectangle,Bounds,GraphicsUnit.Pixel);
        else g.Clear(Parent.BackColor);
        bool feature=Art=="pat"||Art=="star"||Art=="tea"||Art=="music";
        float d=scale,r=(feature?16:sky!=null?19:11)*d;
        float lift=down?1.5f*d:over?-1*d:0;
        var box=new RectangleF(d,2*d+lift,Width-2*d,Height-4*d);
        using(var path=PetInk.Shape(box.X,box.Y,box.Width,box.Height,r)) {
            using(var b=new SolidBrush(Enabled?fill:PetInk.C(0xF4F3F7)))g.FillPath(b,path);
            if(over||Selected)using(var b=new SolidBrush(Color.FromArgb(down?36:19,sky!=null?Color.White:ForeColor)))g.FillPath(b,path);
            if(sky!=null||feature||Selected)
                using(var rim=new Pen(Color.FromArgb(Selected?160:sky!=null?86:34,ForeColor),d*(Selected?1.5f:1f)))g.DrawPath(rim,path);
        }
        float icon=Art==""?0:(feature?33:Art=="open"?15:19)*d;
        float space=icon==0?0:(feature?11:6)*d;
        float tw=g.MeasureString(Text,Font).Width;
        float x=(Width-tw-space-icon)/2;
        if(icon>0)PetInk.Icon(g,Art,Art=="open"?x+tw+space:x,(Height-icon)/2+lift,icon,ForeColor);
        PetInk.Write(g,Text,Font,Enabled?ForeColor:PetInk.C(0x90889E),new RectangleF(Art=="open"?x:x+space+icon,lift,tw+1,Height),true);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-6,-6));
    }
}

internal sealed class PetSlider : Control
{
    private int value=100;
    private bool moving;
    private readonly Action<int> commit;
    internal int Value {get{return value;}set{if(!moving){this.value=value;Invalidate();}}}
    internal PetSlider(Action<int> set)
    {
        commit=set;DoubleBuffered=true;Cursor=Cursors.Hand;
        AccessibleRole=AccessibleRole.Slider;AccessibleName="桌宠大小，左右方向键调整，双击恢复默认";
        SetStyle(ControlStyles.Selectable|ControlStyles.StandardDoubleClick,true);TabStop=true;
    }
    private void PointAt(int x)
    {
        int pad=Height/3;
        value=Math.Max(70,Math.Min(160,70+5*(int)Math.Round(18.0*(x-pad)/(Width-2*pad))));
        Invalidate();Parent.Invalidate(new Rectangle(Right,Top,Height*2,Height));
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
        Focus();Capture=moving=true;
        if(e.Clicks>1){value=100;Invalidate();}else PointAt(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(moving)PointAt(e.X);}
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if(!Capture&&moving){moving=false;commit(value);Invalidate();Parent.Invalidate();}
    }
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(e.Button==MouseButtons.Left)Capture=false;}
    protected override bool IsInputKey(Keys k){return k==Keys.Left||k==Keys.Right||base.IsInputKey(k);}
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right||e.KeyCode==Keys.Home||e.KeyCode==Keys.End){
            Value=e.KeyCode==Keys.Home?70:e.KeyCode==Keys.End?160:Math.Max(70,Math.Min(160,Value+(e.KeyCode==Keys.Left?-5:5)));
            commit(value);Parent.Invalidate();e.Handled=true;
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        float pad=Height/3f,x=pad+(Width-2*pad)*(value-70)/90f,y=Height/2f,r=Height*.205f;
        Color purple=PetInk.C(0x8361D3);
        using(var p=new Pen(PetInk.C(0xEAE6F4),Height*.14f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
            g.DrawLine(p,pad,y,Width-pad,y);p.Color=purple;g.DrawLine(p,pad,y,x,y);
            p.Width=Height*.071f;g.FillEllipse(Brushes.White,x-r,y-r,r*2,r*2);
            g.DrawEllipse(p,x-r,y-r,r*2,r*2);
        }
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
    }
}
