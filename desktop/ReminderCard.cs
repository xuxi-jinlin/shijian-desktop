using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

// This window belongs to the desktop host. Only the host closes it, after it
// has applied an acknowledgement or snooze to the matching reminder.
internal sealed class ReminderCard : Form
{
    private static readonly Color Teal = Color.FromArgb(20, 126, 108);
    private static readonly Color Ink = Color.FromArgb(18, 59, 54);
    private static readonly Color Muted = Color.FromArgb(77, 104, 97);
    private static readonly Color Violet = Color.FromArgb(116, 84, 178);
    private static readonly Color Night = Color.FromArgb(34, 34, 55);
    private static readonly Color Lilac = Color.FromArgb(210, 205, 234);
    private static readonly Lazy<Bitmap> BellPose = new Lazy<Bitmap>(LoadBellPose);
    private const string Caption = "时笺 · 时间到了";
    private readonly string task, detail, petName;
    private readonly bool withPet, allowSnooze;
    private readonly Action<bool> respond;
    private readonly CardButton later, done, dismiss;
    private readonly ToolTip tip = new ToolTip();
    private readonly StringFormat wrap = new StringFormat(StringFormat.GenericTypographic)
    {
        FormatFlags = StringFormatFlags.LineLimit,
        Trimming = StringTrimming.EllipsisCharacter
    };
    private Font headingFont, titleFont, detailFont, actionFont, speechFont;
    private Rectangle titleRect, detailRect;
    private float scale = 1;
    private bool answered;

    // Keep just the bell pose in memory across alarms. The original stream can close.
    private static Bitmap LoadBellPose()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("pet.png"))
        {
            if (stream == null) return null;
            using (var sheet = new Bitmap(stream))
            {
                int w = sheet.Width / 2, h = sheet.Height / 2;
                var sprite = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(sprite))
                    g.DrawImageUnscaled(sheet, 0, -h);
                return sprite;
            }
        }
    }

    private static string Limit(string text, int limit)
    {
        if (text.Length <= limit) return text;
        return text.Substring(0, Char.IsHighSurrogate(text[limit-1]) ? limit-1 : limit) + "…";
    }

    internal ReminderCard(string task, string detail, Action<bool> respond,
                          string petName = null, bool allowSnooze = true)
    {
        if (respond == null) throw new ArgumentNullException("respond");
        this.task = String.IsNullOrWhiteSpace(task) ? "时间到了" : Limit(task.Trim(), 4096);
        this.detail = Limit((detail ?? "").Trim(), 4096);
        this.petName = String.IsNullOrWhiteSpace(petName) ? "小铃" : Limit(petName.Trim(), 20);
        this.withPet = petName != null && BellPose.Value != null;
        this.allowSnooze = allowSnooze;
        this.respond = respond;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = withPet ? Night : Color.White;
        Text = Caption;
        AccessibleName = (withPet ? this.petName + "提醒你" : Caption) + "，" + this.task;
        AccessibleDescription = this.detail;
        AccessibleRole = AccessibleRole.Alert;

        later = new CardButton("5 分钟后再提醒", false, false, withPet);
        done = new CardButton("知道了", true, false, withPet);
        dismiss = new CardButton("关闭提醒", false, true, withPet);
        later.Enabled = later.Visible = allowSnooze;
        later.Click += delegate { Answer(true); };
        done.Click += delegate { Answer(false); };
        dismiss.Click += delegate { Answer(false); };
        Controls.AddRange(new Control[] { later, done, dismiss });
        tip.SetToolTip(dismiss, "知道了并关闭");
        tip.AutoPopDelay = 15000;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            cp.ClassStyle |= 0x00020000;           // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE
        // Respond to a user close command, not the WM_CLOSE sent by Form.Close().
        if (m.Msg == 0x0112 && (m.WParam.ToInt64() & 0xfff0) == 0xf060)
        {
            Answer(false);
            return;
        }
        base.WndProc(ref m);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Alt | Keys.F4)) { Answer(false); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void Answer(bool snooze)
    {
        if (answered || IsDisposed || Disposing || (snooze && !allowSnooze)) return;
        answered = true;
        respond(snooze);
    }

    private int Px(int value) { return (int)Math.Round(value * scale); }
    private Font MakeFont(float pixels, FontStyle style)
    {
        return new Font("Microsoft YaHei UI", pixels * scale, style, GraphicsUnit.Pixel);
    }

    protected override void OnLoad(EventArgs e)
    {
        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        using (Graphics g = CreateGraphics())
        {
            scale = Math.Max(1f, g.DpiX / 96f);
            // Keep both actions on-screen on small or unusually scaled displays.
            scale = Math.Min(scale, Math.Min(work.Width / 378f, work.Height / (withPet ? 362f : 275f)));
            int margin = Px(18);
            int width = Math.Min(Px(424), work.Width - 2 * margin);
            int pad = Px(22), inner = width - 2 * pad;
            headingFont = MakeFont(withPet ? 14 : 15, withPet ? FontStyle.Regular : FontStyle.Bold);
            if (withPet) speechFont = MakeFont(17, FontStyle.Bold);
            titleFont = MakeFont(21, FontStyle.Bold);
            detailFont = MakeFont(14, FontStyle.Regular);
            actionFont = MakeFont(14, FontStyle.Bold);
            int titleHeight = (int)Math.Ceiling(g.MeasureString(task, titleFont,
                new SizeF(inner, 30000), wrap).Height) + Px(4);
            int infoHeight = detail.Length == 0 ? 0 :
                (int)Math.Ceiling(g.MeasureString(detail, detailFont,
                    new SizeF(inner, 30000), wrap).Height) + Px(5);
            int titleY = Px(withPet ? 162 : 65);
            int available = work.Height - 2 * margin - titleY - Px(90);
            int maxInfo = Math.Min(Px(182), Math.Max(Px(25), available - Px(36)));
            int maxTitle = Math.Min(Px(204), Math.Max(Px(35), available - Math.Min(maxInfo, infoHeight)));
            if (titleHeight > maxTitle || infoHeight > maxInfo)
                tip.SetToolTip(this, Limit(task + "\n" + detail, 640));
            infoHeight = Math.Min(infoHeight, maxInfo);
            titleRect = new Rectangle(pad, titleY, inner, Math.Min(maxTitle, Math.Max(Px(33), titleHeight)));
            detailRect = new Rectangle(pad, titleRect.Bottom + Px(5), inner, infoHeight);
            int actionY = detailRect.Bottom + Px(18);
            int gap = Px(11), actionW = (inner - gap) / 2, actionH = Px(45);
            ClientSize = new Size(width, actionY + actionH + Px(20));
            later.Bounds = new Rectangle(pad, actionY, actionW, actionH);
            done.Bounds = allowSnooze
                ? new Rectangle(pad + actionW + gap, actionY, inner - gap - actionW, actionH)
                : new Rectangle(pad, actionY, inner, actionH);
            dismiss.Bounds = withPet
                ? new Rectangle(width - Px(43), Px(5), Px(36), Px(36))
                : new Rectangle(width - Px(53), Px(13), Px(38), Px(38));
            foreach (CardButton b in new[] { later, done, dismiss })
            {
                b.Font = actionFont;
                b.PixelScale = scale;
            }
            using (GraphicsPath path = RoundRect(ClientRectangle, Px(18))) Region = new Region(path);
            Location = new Point(work.Right - Width - margin, work.Bottom - Height - margin);
        }
        base.OnLoad(e);
    }

    private static GraphicsPath RoundRect(Rectangle rect, int radius)
    {
        int d = Math.Min(Math.Min(rect.Width, rect.Height), 2 * radius);
        GraphicsPath p = new GraphicsPath();
        p.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        p.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        p.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        p.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private void Star(Graphics g, int x, int y, int radius)
    {
        float r = Px(radius), s = r * .26f;
        g.FillPolygon(Brushes.Wheat, new [] {
            new PointF(x, y-r),new PointF(x+s, y-s),new PointF(x+r, y),
            new PointF(x+s, y+s),new PointF(x, y+r),new PointF(x-s,y+s),
            new PointF(x-r,y),new PointF(x-s,y-s)
        });
    }

    private void PaintPet(Graphics g)
    {
        Rectangle scene = new Rectangle(0, 0, Width, Px(145));
        using (var b = new LinearGradientBrush(scene, Color.FromArgb(45, 39, 94),
                                                    Color.FromArgb(125, 106, 188), 115f))
            g.FillRectangle(b, scene);
        var state = g.Save();
        g.SetClip(scene, CombineMode.Intersect);
        using (var ribbon = new Pen(Color.FromArgb(65, 232, 215, 255), 5f * scale))
        using (var line = new Pen(Color.FromArgb(145, 226, 213, 255), 1.3f * scale))
        {
            g.DrawBezier(ribbon, -Px(20), Px(117), Px(120), Px(66), Width-Px(96), Px(155), Width+Px(15), Px(157));
            g.DrawBezier(line, -Px(10), Px(152), Px(94), Px(158), Width-Px(80), Px(68), Width+Px(20), Px(123));
        }
        g.Restore(state);
        Star(g, Px(24), Px(36), 9);
        Star(g, Width - Px(74), Px(23), 6);
        Star(g, Width - Px(32), Px(107), 5);
        g.FillEllipse(Brushes.Lavender, Width - Px(128), Px(15), Px(3), Px(3));
        g.FillEllipse(Brushes.Lavender, Width - Px(124), Px(128), Px(3), Px(3));
        int bubbleX = Math.Min(Px(176), Width - Px(208));
        int size = Math.Min(Px(139), bubbleX - Px(9));
        var target = new Rectangle((bubbleX - size) / 2, Px(145) - size, size, size);
        state = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(BellPose.Value, target, 0, 0, BellPose.Value.Width, BellPose.Value.Height, GraphicsUnit.Pixel);
        g.Restore(state);
        int bubbleWidth = Math.Min(Px(198), Width - bubbleX - Px(40));
        Rectangle balloon = new Rectangle(bubbleX, Px(38), bubbleWidth, Px(69));
        using (GraphicsPath shape = RoundRect(balloon, Px(16))) g.FillPath(Brushes.White, shape);
        g.FillPolygon(Brushes.White, new[] {
            new Point(bubbleX + Px(6), Px(72)), new Point(bubbleX - Px(9), Px(89)),
            new Point(bubbleX + Px(6), Px(87))
        });
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        int inset = Px(14), textWidth = bubbleWidth - 2 * inset;
        TextRenderer.DrawText(g, petName, headingFont, new Rectangle(bubbleX + inset, Px(46), textWidth, Px(22)),
                              Color.FromArgb(112, 87, 156), flags);
        TextRenderer.DrawText(g, "叮铃，时间到啦！", speechFont,
                              new Rectangle(bubbleX + inset, Px(67), textWidth, Px(30)),
                              Color.FromArgb(68, 55, 102), flags);
        using (var centered = (StringFormat)wrap.Clone())
        {
            centered.Alignment = StringAlignment.Center;
            g.DrawString(task, titleFont, Brushes.White, titleRect, centered);
            if (detailRect.Height > 0)
            {
                if (detail.IndexOf('\n') >= 0) centered.Alignment = StringAlignment.Near;
                using (var text = new SolidBrush(Lilac))
                    g.DrawString(detail, detailFont, text, detailRect, centered);
            }
        }
        using (GraphicsPath rim = RoundRect(new Rectangle(1, 1, Width - 2, Height - 2), Px(17)))
        using (Pen p = new Pen(Color.FromArgb(120, 168, 154, 214), scale)) g.DrawPath(p, rim);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (titleFont == null) return;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (withPet) { PaintPet(g); return; }
        Rectangle tint = new Rectangle(0, 0, Width, Px(82));
        using (Brush b = new LinearGradientBrush(tint, Color.FromArgb(230, 247, 240), Color.White, 90f))
            g.FillRectangle(b, tint);
        using (GraphicsPath rim = RoundRect(new Rectangle(1, 1, Width - 2, Height - 2), Px(17)))
        using (Pen p = new Pen(Color.FromArgb(175, 210, 199), scale))
            g.DrawPath(p, rim);
        using (GraphicsPath logo = RoundRect(new Rectangle(Px(22), Px(17), Px(30), Px(30)), Px(10)))
        using (Brush b = new SolidBrush(Teal)) g.FillPath(b, logo);
        using (Pen p = new Pen(Color.White, 2f * scale))
        {
            p.StartCap = p.EndCap = LineCap.Round;
            g.DrawArc(p, Px(28), Px(23), Px(18), Px(18), 1, 300);
            g.DrawLines(p, new[] { new Point(Px(37), Px(27)), new Point(Px(37), Px(32)),
                new Point(Px(41), Px(34)) });
        }
        using (Brush b = new SolidBrush(Color.FromArgb(255, 219, 125)))
            g.FillEllipse(b, Px(43), Px(22), Px(5), Px(5));
        TextRenderer.DrawText(g, Caption, headingFont,
            new Rectangle(Px(62), Px(13), Width - Px(120), Px(38)), Teal,
            TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        using (Brush b = new SolidBrush(Ink)) g.DrawString(task, titleFont, b, titleRect, wrap);
        if (detailRect.Height > 0)
            using (Brush b = new SolidBrush(Muted)) g.DrawString(detail, detailFont, b, detailRect, wrap);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tip.Dispose();
            wrap.Dispose();
            foreach (Font f in new[] { headingFont, titleFont, detailFont, actionFont, speechFont })
                if (f != null) f.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class CardButton : Button
    {
        internal float PixelScale = 1;
        private readonly bool primary, cross, pet;
        private bool hovered;

        internal CardButton(string caption, bool primary, bool cross, bool pet)
        {
            this.primary = primary;
            this.cross = cross;
            this.pet = pet;
            Text = AccessibleName = caption;
            Cursor = Cursors.Hand;
            TabStop = !cross;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            UseVisualStyleBackColor = false;
            DoubleBuffered = true;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = primary ? (hovered ? Color.FromArgb(12, 103, 88) : Teal)
                : (hovered ? Color.FromArgb(213, 237, 228) : Color.FromArgb(233, 246, 241));
            if (pet) fill = primary ? (hovered ? Color.FromArgb(130, 101, 197) : Violet)
                : (hovered ? Color.FromArgb(75, 70, 108) : Color.FromArgb(56, 54, 84));
            if (!cross || hovered)
            {
                using (GraphicsPath path = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1),
                    (int)Math.Round(11 * PixelScale)))
                using (Brush b = new SolidBrush(fill)) g.FillPath(b, path);
            }
            if (cross)
            {
                float x = Width / 2f, y = Height / 2f, a = 5.2f * PixelScale;
                using (Pen p = new Pen(pet ? Color.White : Muted, 1.8f * PixelScale))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    g.DrawLine(p, x - a, y - a, x + a, y + a);
                    g.DrawLine(p, x + a, y - a, x - a, y + a);
                }
                return;
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, primary ? Color.White : pet ? Lilac : Teal,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }
}
