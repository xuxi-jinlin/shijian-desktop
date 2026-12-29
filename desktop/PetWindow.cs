using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Only the painted pixels receive mouse input. The area around the hair and horns
// stays transparent, including when the window is over a dark application.
internal sealed class PetWindow : Form
{
    private readonly Action reveal;
    private readonly Action<string> play;
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private readonly ToolStripItem exitOffice;
    private readonly Timer timer = new Timer { Interval = 85 };
    private readonly Stopwatch time = Stopwatch.StartNew();
    private Bitmap[] poses = new Bitmap[0];
    private readonly string positionPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "本地数据", "pet-position.txt");
    private Surface surface;
    private Font textFont;
    private float scale, displayDpi = 96f;
    private int zoom = 100, moodFrame;
    private bool preferCorner;
    private string mood = "idle", message = "", lastSpeech;
    private int lastFrame = -1, lastX, lastY;
    private long speechUntil, started, noticeUntil;
    private readonly List<string> pages=new List<string>();
    private bool notice;
    private bool held, dragged, doubleClick, ready;
    private Point down, origin;

    internal PetWindow(Action reveal, Action hide, Action quit, Action connections, Action quitOffice,
                       Action home, Action<string> play, Action chat)
    {
        this.reveal = reveal;
        this.play = play;
        Text = "小铃 · 桌宠";
        AccessibleName = "小铃，单击摸摸头，双击打开时笺，右键打开小铃之家";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.StandardDoubleClick | ControlStyles.StandardClick, true);
        menu.ShowImageMargin = false;
        menu.Items.Add("小铃之家", null, delegate { home(); });
        var actions = new ToolStripMenuItem("和小铃互动");
        actions.DropDownItems.Add("摸摸头", null, delegate { play("pat"); });
        actions.DropDownItems.Add("送星星", null, delegate { play("star"); });
        actions.DropDownItems.Add("喝杯茶", null, delegate { play("tea"); });
        actions.DropDownItems.Add("听小曲", null, delegate { play("music"); });
        menu.Items.Add(actions);
        menu.Items.Add("AI 聊天",null,delegate{chat();});
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("应用连接", null, delegate { connections(); });
        menu.Items.Add("打开时笺", null, delegate { reveal(); });
        menu.Items.Add("隐藏桌宠", null, delegate { hide(); });
        menu.Items.Add(new ToolStripSeparator());
        exitOffice=menu.Items.Add("退出时笺", null, delegate { quitOffice(); });
        exitOffice.Visible=false;
        menu.Items.Add("退出小铃", null, delegate { quit(); });
        ContextMenuStrip = menu;
        timer.Tick += delegate { DrawFrame(false); };
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00080000 | 0x08000000 | 0x00000080; // LAYERED | NOACTIVATE | TOOLWINDOW
            return cp;
        }
    }

    internal void SetLinked(bool linked) {exitOffice.Visible=linked;}
    internal int QuietFrame {get;set;}
    internal void SetMood(string pose, string text, int duration=0)
    {
        int frame = Math.Max(0, Array.IndexOf(PetArt.Poses, pose));
        pose = PetArt.Poses[frame];
        text = (text ?? "").Trim();
        if (pose == mood && text == message && duration==0 && !notice) return;
        long now = time.ElapsedMilliseconds;
        notice=duration>0;
        noticeUntil=now+duration;
        if (pose != mood || duration > 0 || frame>=4) started=now;
        mood = pose;
        moodFrame = frame;
        timer.Interval = frame >= 4 ? 42 : 85;
        message = text;
        Paginate();
        AccessibleDescription = message;
        speechUntil = now + (notice ? duration : 5500);
        DrawFrame(true);
    }

    internal void SetZoom(int percent)
    {
        percent = Math.Max(70, Math.Min(160, percent));
        if (percent == zoom) return;
        zoom = percent;
        if (!ready) return;
        // Keep her feet planted while the sprite and speech bubble change size.
        int center = Left + Width/2, floor = Bottom;
        Prepare(displayDpi, Screen.FromControl(this).WorkingArea);
        Location = Fit(new Point(center - Width/2, floor - Height));
        SavePosition();
        DrawFrame(true);
    }

    private Point Corner(Rectangle work)
    {
        return new Point(work.Right - Width - Px(18), work.Bottom - Height - Px(16));
    }

    internal void Recenter()
    {
        if (!ready) { preferCorner = true; return; }
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        Prepare(displayDpi, work);
        Location = Fit(Corner(work));
        SavePosition();
        DrawFrame(true);
    }

    protected override void OnLoad(EventArgs e)
    {
        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        using (var g = CreateGraphics()) Prepare(g.DpiX, work);
        Point initial = Corner(work);
#if !CHECK_PREVIEW
        if (!preferCorner) try
        {
            string[] xy = File.ReadAllText(positionPath).Split(',');
            int x, y;
            if (xy.Length == 2 && Int32.TryParse(xy[0], out x) && Int32.TryParse(xy[1], out y))
            {
                var saved = new Point(x, y);
                if (Screen.FromPoint(saved).WorkingArea.Contains(saved)) initial = saved;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
#endif
        Location = Fit(initial);
        if (preferCorner) SavePosition();
        ready = true;
        speechUntil = time.ElapsedMilliseconds + 5500;
        DrawFrame(true);
        base.OnLoad(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!ready || Disposing || IsDisposed) return;
        timer.Enabled = Visible;
        if (Visible)
        {
            Location = Fit(Location);
            DrawFrame(true);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE
        base.WndProc(ref m);
        if (!ready || Disposing || IsDisposed) return;
        if (m.Msg == 0x02E0 || m.Msg == 0x007E || m.Msg == 0x001A)
        {
            float dpi = m.Msg == 0x02E0 ? (m.WParam.ToInt64() & 65535) : displayDpi;
            Prepare(dpi, Screen.FromControl(this).WorkingArea);
            Location = Fit(Location);
            DrawFrame(true);
        }
    }

    private int Px(double value) { return (int)Math.Round(value * scale); }
    private Point Fit(Point p)
    {
        var work = Screen.FromPoint(new Point(p.X + Width / 2, p.Y + Height / 2)).WorkingArea;
        return new Point(Math.Max(work.Left, Math.Min(work.Right - Width, p.X)),
                         Math.Max(work.Top, Math.Min(work.Bottom - Height, p.Y)));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        down = Cursor.Position;
        origin = Location;
        dragged = false;
        doubleClick = e.Clicks > 1;
        held = true;
        Capture = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!held || (Control.MouseButtons & MouseButtons.Left) == 0) return;
        Point at = Cursor.Position;
        int dx = at.X - down.X, dy = at.Y - down.Y;
        if (!dragged && Math.Abs(dx) < Px(4) && Math.Abs(dy) < Px(4)) return;
        dragged = true;
        Location = new Point(origin.X + dx, origin.Y + dy);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !held) return;
        held = false;
        Capture = false;
        if (dragged)
        {
            Location = Fit(Location);
            SavePosition();
            return;
        }
        if (doubleClick || (mood == "ring" && !notice)) { reveal(); return; }
        if (!notice || moodFrame >= 4) play("pat");
    }
    private void SavePosition()
    {
#if !CHECK_PREVIEW
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(positionPath));
            File.WriteAllText(positionPath, String.Format(CultureInfo.InvariantCulture, "{0},{1}", Left, Top));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
#endif
    }
    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if(!notice)speechUntil = time.ElapsedMilliseconds + 3600;
        DrawFrame(true);
    }

    private void ReleaseImages()
    {
        if (surface != null) { surface.Dispose(); surface = null; }
        if (textFont != null) { textFont.Dispose(); textFont = null; }
        for (int i = 0; i < poses.Length; ++i)
            if (poses[i] != null) { poses[i].Dispose(); poses[i] = null; }
    }

    private void Prepare(float dpi, Rectangle work)
    {
        displayDpi = dpi;
        float next = Math.Min(Math.Max(1f, dpi / 96f) * zoom / 100f, Math.Min(work.Width / 224f, work.Height / 230f));
        if (surface != null && Math.Abs(next - scale) < 0.001f) return;
        ReleaseImages();
        scale = next;
        ClientSize = new Size(Px(206), Px(214));
        surface = new Surface(ClientSize);
        textFont = new Font("Microsoft YaHei UI", 13.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        poses = PetArt.Load(Px(150));
        Paginate();
    }

    // A long file name or song title may need several turns in the two-line bubble.
    private void Paginate()
    {
        pages.Clear();
        if(!notice||surface==null||message.Length<10)return;
        using(var g=Graphics.FromImage(surface.Bitmap))
        using(var format=new StringFormat{FormatFlags=StringFormatFlags.LineLimit}){
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            string rest=message;
            while(rest.Length>0){
                int fitted,lines;
                g.MeasureString(rest,textFont,new SizeF(Px(168),Px(47)),format,out fitted,out lines);
                if(fitted>0&&fitted<rest.Length&&Char.IsHighSurrogate(rest[fitted-1]))fitted--;
                if(fitted<=0){pages.Clear();break;}
                pages.Add(rest.Substring(0,fitted));
                rest=rest.Substring(fitted).TrimStart();
            }
        }
    }

    private string screenMode="";
    internal void Sharing(bool active,bool paused,string voiceState=""){
        screenMode=active?(voiceState==""?"共享中":voiceState):paused?"已暂停":"";
        DrawFrame(true);
    }
    private void DrawFrame(bool force)
    {
        if (!ready || surface == null || !IsHandleCreated || Disposing || IsDisposed) return;
        long now = time.ElapsedMilliseconds, elapsed = now - started;
        bool alarm = mood == "ring";
        int frame = moodFrame==0 && !notice ? QuietFrame : moodFrame;
        if(frame==0 && (now+2700)%6700<160)frame=1;
        bool waving = frame==3;
        bool reacting = moodFrame >= 4 && elapsed < 4200;
        string speech = notice && now>=noticeUntil ? "" : alarm ? (message.Length > 0 ? message : "叮铃，时间到啦！") :
            now < speechUntil ? message : "";
        if(notice&&pages.Count>1&&speech.Length!=0){
            long pageTime=Math.Max(1,(noticeUntil-started)/pages.Count);
            speech=pages[(int)Math.Min(pages.Count-1,elapsed/pageTime)];
        }
        double bob = 1.8 * Math.Sin(now * Math.PI / (mood == "sleep" ? 2800 : 2000));
        double sway = waving ? 2.2 * Math.Sin(now * Math.PI / 345) : 0;
        if (alarm && elapsed < 6300) bob = -6 * Math.Max(0,Math.Sin(elapsed * Math.PI / 350));
        if (reacting)
        {
            if (frame == 4) bob = -7 * Math.Abs(Math.Sin(elapsed * Math.PI / 380)) * Math.Exp(-elapsed/700.0);
            if (frame == 5) bob = -3 * Math.Sin(elapsed * Math.PI / 1450);
            if (frame == 6) bob = 2 * Math.Sin(elapsed * Math.PI / 1050);
            if (frame == 7)
            {
                sway = 4 * Math.Sin(elapsed * Math.PI / 480);
                bob = -3 * Math.Abs(Math.Sin(elapsed * Math.PI / 480));
            }
        }
        int x = (Width - poses[frame].Width) / 2 + Px(sway);
        int y = Px(61 + bob);
        if (!force && !reacting && !lastEffects && frame == lastFrame && lastSpeech == speech && lastX == x && lastY == y) return;
        lastEffects = reacting;
        lastFrame = frame; lastSpeech = speech; lastX = x; lastY = y;
        using (var g = Graphics.FromImage(surface.Bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var shadow = new SolidBrush(Color.FromArgb(38,47,29,69)))
                g.FillEllipse(shadow, Px(47), Px(196), Px(112), Px(12));
            g.DrawImageUnscaled(poses[frame], x, y);
            if (reacting) DrawEffects(g, frame, elapsed);
            if (speech.Length > 0) DrawSpeech(g, speech, alarm);
            if(screenMode!=""){
                var shade=screenMode=="聆听中"||screenMode=="收音中"?Color.FromArgb(173,64,94):screenMode=="共享中"?Color.FromArgb(24,116,105):Color.FromArgb(93,77,133);
                PetInk.Box(g,Px(68),Px(188),Px(70),Px(24),Px(12),shade);
                PetInk.Write(g,screenMode,textFont,Color.White,new RectangleF(Px(68),Px(188),Px(70),Px(24)),true);
            }
        }
        LastPresentSucceeded = surface.Present(Handle, Location);
    }
    internal bool LastPresentSucceeded { get; private set; }
    private bool lastEffects;

    // The open space on either side of the hair leaves the face and the
    // speech bubble clear. Each motif follows its own short, staggered arc.
    private void DrawEffects(Graphics g, int frame, long elapsed)
    {
        Color tint;
        using (var shape = new GraphicsPath(FillMode.Winding))
        {
            switch (frame)
            {
                case 4:
                    tint = Color.FromArgb(255, 128, 168);
                    shape.AddBezier(0,6, -13,-2, -4,-10, 0,-4);
                    shape.AddBezier(0,-4, 4,-10, 13,-2, 0,6);
                    break;
                case 5:
                    tint = Color.FromArgb(255, 197, 71);
                    shape.AddBezier(0,-9, 1,-2, 2,-1, 7,0);
                    shape.AddBezier(7,0, 2,1, 1,2, 0,9);
                    shape.AddBezier(0,9, -1,2, -2,1, -7,0);
                    shape.AddBezier(-7,0, -2,-1, -1,-2, 0,-9);
                    break;
                case 6:
                    tint = Color.FromArgb(94, 193, 162);
                    shape.AddBezier(-5,6, -7,-1, -3,-5, 5,-6);
                    shape.AddBezier(5,-6, 7,1, 3,6, -5,6);
                    break;
                default:
                    tint = Color.FromArgb(154, 119, 237);
                    shape.AddBezier(0,2, -6,0, -9,7, -4,7);
                    shape.AddBezier(-4,7, 0,7, 2,5, 2,3);
                    shape.AddLine(2,3, 2,-4);
                    shape.AddBezier(2,-4, 4,-4, 6,-3, 6,-1);
                    shape.AddBezier(6,-1, 8,-6, 3,-7, 0,-8);
                    break;
            }
            shape.CloseFigure();
            for (int i=0; i<10; i++)
            {
                double t = (elapsed + 600 - 350*i)/1600.0;
                if (t <= 0 || t >= 1) continue;
                int side = i % 2 == 0 ? 1 : -1;
                double pulse = Math.Sin(Math.PI*t);
                float x = (float)(103 + side * (62 + 15*pulse + 5*Math.Sin(i+t*6)));
                float y = (float)(162 - 100*t + (i%3)*5);
                float size = (float)(scale * (0.47 + pulse*0.58) * (i%3==1 ? 0.73 : 1.0));
                int alpha = (int)(235*pulse);
                var state = g.Save();
                g.TranslateTransform(x*scale,y*scale);
                g.ScaleTransform(size,size);
                g.RotateTransform((float)(side* (frame == 6 ? 140*t-60 : 20*Math.Sin(5*t+i))));
                using (var rim = new Pen(Color.FromArgb(alpha,255,253,255), 2.8f) { LineJoin = LineJoin.Round })
                using (var color = new SolidBrush(Color.FromArgb(alpha,tint)))
                {
                    g.DrawPath(rim,shape);
                    g.FillPath(color,shape);
                    if (frame == 6)
                    {
                        rim.Width = 1.1f;
                        g.DrawLine(rim,-4,5,2,-2);
                    }
                }
                g.Restore(state);
            }
        }
    }

    private void DrawSpeech(Graphics g, string text, bool alarm)
    {
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.LineLimit })
        {
            SizeF required = g.MeasureString(text, textFont, Px(174), format);
            int width = Math.Min(Px(200), Math.Max(Px(92), (int)Math.Ceiling(required.Width) + Px(25)));
            int height = required.Height > Px(24) ? Px(51) : Px(35);
            int left = (Width - width)/2, bottom = Px(53), top = bottom - height, d = Px(28);
            using (var bubble = new GraphicsPath())
            using (var fill = new SolidBrush(alarm ? Color.FromArgb(253,81,60,131) : Color.FromArgb(249,255,253,255)))
            using (var rim = new Pen(alarm ? Color.FromArgb(255,221,167) : Color.FromArgb(209,197,235), 1.15f * scale))
            using (var ink = new SolidBrush(alarm ? Color.White : Color.FromArgb(68,54,103)))
            {
                bubble.AddArc(left,top,d,d,180,90);
                bubble.AddArc(left+width-d,top,d,d,270,90);
                bubble.AddArc(left+width-d,bottom-d,d,d,0,90);
                bubble.AddLine(Width/2 + Px(8),bottom, Width/2, bottom + Px(7));
                bubble.AddLine(Width/2,bottom + Px(7), Width/2 - Px(8),bottom);
                bubble.AddArc(left,bottom-d,d,d,90,90);
                bubble.CloseFigure();
                g.FillPath(fill,bubble);
                g.DrawPath(rim,bubble);
                g.DrawString(text,textFont,ink,new RectangleF(left+Px(9),top+Px(1),width-Px(18),height-Px(2)),format);
            }
        }
    }

    internal Bitmap Snapshot()
    {
        if (surface == null) throw new InvalidOperationException("请先显示桌宠。");
        return (Bitmap)surface.Bitmap.Clone();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            ready = false;
            timer.Dispose();
            menu.Dispose();
            ReleaseImages();
        }
        base.Dispose(disposing);
    }

    // Reuse a single top-down, premultiplied BGRA bitmap. The native memory must
    // outlive the managed Bitmap and be deselected before deleting the GDI handle.
    private sealed class Surface : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            internal uint Size;
            internal int Width, Height;
            internal ushort Planes, Bits;
            internal uint Compression, ImageSize;
            internal int X, Y;
            internal uint Used, Important;
        }
        [StructLayout(LayoutKind.Sequential, Pack=1)]
        private struct Blend { internal byte Op, Flags, Opacity, Alpha; }
        [DllImport("gdi32.dll", SetLastError=true)] private static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll", SetLastError=true)] private static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr data, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr value);
        [DllImport("user32.dll", SetLastError=true)] private static extern bool UpdateLayeredWindow(
            IntPtr hwnd, IntPtr dst, ref Point pos, ref Size size, IntPtr source, ref Point origin, uint key, ref Blend blend, uint flags);
        private IntPtr dc, dib, old;
        internal Bitmap Bitmap;
        internal Surface(Size size)
        {
            try
            {
                dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) throw new Win32Exception();
                Header header = new Header { Size=(uint)Marshal.SizeOf(typeof(Header)), Width=size.Width, Height=-size.Height, Planes=1, Bits=32 };
                IntPtr ptr;
                dib = CreateDIBSection(dc,ref header,0,out ptr,IntPtr.Zero,0);
                if (dib == IntPtr.Zero || ptr == IntPtr.Zero) throw new Win32Exception();
                old = SelectObject(dc,dib);
                if (old == IntPtr.Zero) throw new Win32Exception();
                Bitmap = new Bitmap(size.Width,size.Height,size.Width * 4,PixelFormat.Format32bppPArgb,ptr);
            }
            catch { Dispose(); throw; }
        }
        internal bool Present(IntPtr handle, Point where)
        {
            Point origin = Point.Empty;
            Size size = Bitmap.Size;
            Blend blend = new Blend { Opacity = 255, Alpha = 1 };
#if CHECK_PREVIEW
            blend.Opacity = 0;
#endif
            return UpdateLayeredWindow(handle,IntPtr.Zero,ref where,ref size,dc,ref origin,0,ref blend,2);
        }
        public void Dispose()
        {
            if (Bitmap != null) { Bitmap.Dispose(); Bitmap = null; }
            if (old != IntPtr.Zero) { SelectObject(dc,old); old = IntPtr.Zero; }
            if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
            if (dc != IntPtr.Zero) { DeleteDC(dc); dc = IntPtr.Zero; }
        }
    }
}
