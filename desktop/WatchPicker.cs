using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Candidate = WindowWatcher.Candidate;

// A browser window is selected before enumerating any of its tabs. Display
// titles are only used for filtering. Revalidation always uses the original ID.
internal sealed class WatchPicker : Form
{
    private static readonly Color Ink = Color.FromArgb(23,55,51);
    private static readonly Color Subtle = Color.FromArgb(78,105,99);
    private static readonly Color Teal = Color.FromArgb(20,126,108);
    private static readonly Color Fog = Color.FromArgb(232,246,241);
    private static readonly Color Error = Color.FromArgb(166,72,24);
    private readonly Font normal, header, small, bold;
    private readonly float scale;
    private readonly ListBox rows = new ListBox();
    private readonly ComboBox browsers = new ComboBox();
    private readonly TextBox search = new TextBox();
    private readonly ToolTip tip = new ToolTip();
    private readonly Button apps, pages, confirm, refresh, browserPick;
    private readonly Label hint, sourceLabel, searchLabel, status, help;
    private readonly Label waiting;
    private List<Candidate> windows = new List<Candidate>();
    private List<BrowserTab> tabs = new List<BrowserTab>();
    private bool tabMode, changing, loading, verifying;
    private int generation;
    private string notice;
    private int hover = -1;
    private BrowserLink pendingLink;
    internal Candidate Selection { get; private set; }
    internal BrowserTab SelectedTab { get; private set; }
    internal BrowserLink SelectedLink { get; private set; }

    private int Px(int value) { return (int)Math.Round(value*scale); }
    private static bool Same(Candidate a, Candidate b)
    {
        return a!=null && b!=null && a.Handle==b.Handle && a.Pid==b.Pid && a.Tid==b.Tid;
    }

    internal WatchPicker(IWin32Window owner)
    {
        Text = "时笺 · 选择监视对象";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = owner==null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        ShowInTaskbar = ShowIcon = MaximizeBox = MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        BackColor = Color.White;
        Rectangle work = owner==null ? Screen.FromPoint(Cursor.Position).WorkingArea : Screen.FromHandle(owner.Handle).WorkingArea;
        using (Graphics graphics = CreateGraphics())
            scale = Math.Min(Math.Max(1f,graphics.DpiX/96f),Math.Min(work.Width/644f,work.Height/602f));
        normal = Face(14,FontStyle.Regular);
        header = Face(20,FontStyle.Bold);
        small = Face(13,FontStyle.Regular);
        bold = Face(14,FontStyle.Bold);
        Font = normal;
        ClientSize = new Size(Px(604),Px(542));
        Caption("选择要监视的窗口或标签页",24,15,450,34,header,Ink);
        hint = Caption("",24,50,556,26,normal,Subtle);
        apps = ButtonAt("应用窗口",24,86,170,38);
        pages = ButtonAt("浏览器标签页",196,86,170,38);
        refresh = ButtonAt("刷新列表",474,86,106,38);
        apps.Click += delegate { SwitchMode(false); };
        pages.Click += delegate { SwitchMode(true); };
        refresh.Click += delegate { Reload(); };
        sourceLabel = Caption("浏览器窗口",24,136,87,32,normal,Ink);
        browsers.AccessibleName = "选择浏览器窗口";
        browsers.DropDownStyle = ComboBoxStyle.DropDownList;
        browsers.DrawMode = DrawMode.OwnerDrawFixed;
        browsers.ItemHeight = Px(24);
        browsers.SetBounds(Px(116),Px(136),Px(464),Px(32));
        browsers.DrawItem += PaintSource;
        browsers.SelectedIndexChanged += delegate {
            if (!changing && tabMode) { search.Clear(); LoadTabs(null); }
        };
        Controls.Add(browsers);
        searchLabel = Caption("搜索标题",24,176,85,30,normal,Ink);
        search.AccessibleName = "按标题筛选";
        search.MaxLength = 256;
        search.TextChanged += delegate { if (!changing && !loading && !verifying) Filter(rows.SelectedItem); };
        search.KeyDown += delegate(object sender,KeyEventArgs args) {
            if (args.KeyCode==Keys.Down && rows.Enabled && rows.Items.Count>0) {
                args.SuppressKeyPress=true;
                if (rows.SelectedIndex<0) rows.SelectedIndex=0;
                rows.Focus();
            }
        };
        Controls.Add(search);
        rows.BorderStyle = BorderStyle.None;
        rows.IntegralHeight = false;
        rows.BackColor = Color.FromArgb(246,249,248);
        rows.DrawMode = DrawMode.OwnerDrawFixed;
        rows.ItemHeight = Px(40);
        rows.DrawItem += PaintRow;
        rows.SelectedIndexChanged += delegate { UpdateConfirm(); };
        rows.MouseDoubleClick += delegate(object sender, MouseEventArgs args) {
            if (args.Button==MouseButtons.Left && rows.IndexFromPoint(args.Location)>=0) Choose();
        };
        rows.MouseMove += delegate(object sender, MouseEventArgs args) {
            int index=rows.IndexFromPoint(args.Location);
            if (index==hover) return;
            hover=index;
            tip.SetToolTip(rows,index<0 ? "" : TitleOf(rows.Items[index]));
        };
        Controls.Add(rows);
        waiting=Caption("",24,214,556,200,normal,Subtle);
        waiting.BackColor=rows.BackColor;
        waiting.TextAlign=ContentAlignment.MiddleCenter;
        waiting.Visible=false;
        waiting.BringToFront();
        status = Caption("",24,419,556,28,small,Subtle);
        help = Caption("",24,448,556,26,small,Subtle);
        browserPick=ButtonAt("在浏览器中选",24,486,176,38);
        browserPick.Click += delegate { ChooseInBrowser(); };
        var cancel=ButtonAt("取消",324,486,106,38);
        cancel.DialogResult=DialogResult.Cancel;
        CancelButton=cancel;
        confirm=ButtonAt("确认选择",442,486,138,38);
        StyleButton(confirm,true);
        confirm.Enabled=false;
        confirm.Click += delegate { Choose(); };
        AcceptButton=confirm;
        KeyDown += delegate(object sender, KeyEventArgs args) {
            if (args.KeyCode==Keys.F5) { args.SuppressKeyPress=true; Reload(); }
            if (args.Control && args.KeyCode==Keys.F) { args.SuppressKeyPress=true; search.Focus(); search.SelectAll(); }
        };
        LayoutMode();
        Shown += delegate { Reload(); };
    }

    private Font Face(float size,FontStyle style) { return new Font("Microsoft YaHei UI",size*scale,style,GraphicsUnit.Pixel); }
    private Label Caption(string text,int x,int y,int w,int h,Font font,Color color)
    {
        var label = new Label { Text=text,Font=font,ForeColor=color,UseMnemonic=false,
            TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true };
        label.SetBounds(Px(x),Px(y),Px(w),Px(h));
        Controls.Add(label);
        return label;
    }
    private Button ButtonAt(string text,int x,int y,int w,int h)
    {
        var b=new Button { Text=text,Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat };
        b.FlatAppearance.BorderSize=0;
        b.SetBounds(Px(x),Px(y),Px(w),Px(h));
        StyleButton(b,false);
        Controls.Add(b);
        return b;
    }
    private void StyleButton(Button b,bool active)
    {
        b.BackColor=active ? Teal : Fog;
        b.ForeColor=active ? Color.White : Teal;
        b.Font=active ? bold : normal;
    }
    private void LayoutMode()
    {
        StyleButton(apps,!tabMode);
        StyleButton(pages,tabMode);
        hint.Text=tabMode ? "从列表直接选择无需共享画面。监视期间，请将选中的标签页留在原窗口。" :
            "关闭所选窗口时提醒。只想等一个网页关闭，请选「浏览器标签页」。";
        help.Text=tabMode ? "列表为空时可在浏览器中选，需要共享单个标签页给本机辅助页。" :
            "切换或最小化窗口不会触发提醒。时笺不录屏、不录音。";
        browsers.Visible=sourceLabel.Visible=tabMode;
        browserPick.Visible=tabMode;
        waiting.Visible=false;
        searchLabel.Top=Px(tabMode?176:136);
        search.SetBounds(Px(116),Px(tabMode?178:138),Px(464),Px(30));
        rows.SetBounds(Px(24),Px(tabMode?214:174),Px(556),rows.ItemHeight*(tabMode?5:6));
        rows.AccessibleName=tabMode ? "可选择的浏览器标签页" : "可选择的应用窗口";
    }
    private void SwitchMode(bool tabsWanted)
    {
        if (tabMode==tabsWanted) return;
        tabMode=tabsWanted;
        changing=true;
        search.Clear();
        changing=false;
        LayoutMode();
        Reload();
    }
    private const TextFormatFlags Line = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    private void PaintSource(object sender,DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index<0 || e.Index>=browsers.Items.Count) return;
        var item=(Candidate)browsers.Items[e.Index];
        var box=Rectangle.Inflate(e.Bounds,-Px(5),0);
        TextRenderer.DrawText(e.Graphics,(e.Index+1)+" · "+item.Browser+"   "+item.Title,normal,box,e.ForeColor,Line);
        e.DrawFocusRectangle();
    }
    private static string TitleOf(object item)
    {
        var tab=item as BrowserTab;
        return tab!=null ? (String.IsNullOrWhiteSpace(tab.Title)?"无标题标签页":tab.Title) : ((Candidate)item).Title;
    }
    private void PaintRow(object sender,DrawItemEventArgs e)
    {
        if (e.Index<0 || e.Index>=rows.Items.Count) return;
        var item=rows.Items[e.Index];
        var tab=item as BrowserTab;
        var win=item as Candidate;
        bool selected=(e.State & DrawItemState.Selected)!=0;
        var bounds=e.Bounds;
        using (var bg=new SolidBrush(selected ? Teal : rows.BackColor)) e.Graphics.FillRectangle(bg,bounds);
        int left=bounds.Left+Px(12),right=bounds.Right-Px(12);
        if (tab!=null) {
            TextRenderer.DrawText(e.Graphics,tab.Index.ToString(),small,new Rectangle(left,bounds.Top,Px(32),bounds.Height),
                selected ? Color.White : Subtle,Line | TextFormatFlags.HorizontalCenter);
            left+=Px(40);
        }
        string tag=tab!=null ? (tab.Selected?"当前标签":"") :
            (!String.IsNullOrEmpty(win.Browser)?"整个窗口":win.Minimized?"已最小化":"");
        if (tag.Length>0) {
            TextRenderer.DrawText(e.Graphics,tag,small,new Rectangle(right-Px(76),bounds.Top,Px(76),bounds.Height),
                selected ? Color.White : Teal,Line | TextFormatFlags.Right);
            right-=Px(84);
        }
        TextRenderer.DrawText(e.Graphics,TitleOf(item),normal,new Rectangle(left,bounds.Top,right-left,bounds.Height),
            selected ? Color.White : Ink,Line);
        if ((e.State & DrawItemState.Focus)!=0) e.DrawFocusRectangle();
    }

    private void UpdateConfirm()
    {
        confirm.Enabled=!loading && !verifying && rows.SelectedIndex>=0;
        if (!tabMode) {waiting.Visible=false;return;}
        var source=browsers.SelectedItem as Candidate;
        bool supported=source!=null && BrowserLink.Supported(source);
        waiting.Visible=pendingLink!=null || rows.Items.Count==0;
        waiting.Text=pendingLink!=null?"请切换到浏览器中的时笺辅助页\r\n\r\n选择目标标签页并确认共享后，监视将自动开始。":
            loading?"正在读取标签页…":
            tabs.Count>0?"未找到匹配的标题，请修改搜索内容。":
            supported?"浏览器没有提供标签页列表\r\n\r\n点击左下角「在浏览器中选」，用浏览器自己的选择框指定网页。":
            source==null?"请打开浏览器，再点击右上角「刷新列表」。":"请展开标签组或恢复浏览器窗口，再刷新列表。";
        browserPick.Enabled=pendingLink!=null || (!verifying && browsers.Enabled && supported);
        browserPick.Text=pendingLink==null ? "在浏览器中选" : "取消浏览器选择";
        StyleButton(browserPick,browserPick.Enabled && pendingLink==null && !loading && tabs.Count==0);
        help.Text=pendingLink!=null ? "在本机辅助页中只共享目标标签页。关闭标签或停止共享都会结束活动。" :
            supported ? "列表为空时可在浏览器中选，需要共享单个标签页给本机辅助页。" :
            "「在浏览器中选」支持 Edge 和 Chrome，需共享单个标签页给本机辅助页。";
    }
    // The dialog owns a pending connection. Only a successful selection transfers
    // ownership to WindowWatcher. Retire the request before Dispose wakes a waiter.
    private void RetireRequest()
    {
        ++generation;
        var link=pendingLink;
        pendingLink=null;
        if (link!=null) link.Dispose();
    }
    private async void ChooseInBrowser()
    {
        if (pendingLink!=null) { LoadTabs(rows.SelectedItem as BrowserTab); return; }
        var source=browsers.SelectedItem as Candidate;
        if (!tabMode || verifying || !browserPick.Enabled || source==null || !BrowserLink.Supported(source)) return;
        if (!source.Matches()) { Message("所选浏览器窗口已关闭，请刷新列表。",true); return; }
        int request=++generation;
        loading=false;
        verifying=true;
        search.Enabled=rows.Enabled=false;
        bool linked=false;
        BrowserLink link=null;
        try {
            link=new BrowserLink();
            pendingLink=link;
            UpdateConfirm();
            Message("请在浏览器打开的本机辅助页中选择要监视的标签页。",false);
            link.Open(source);
            linked=await link.WaitAsync();
        }
        catch { linked=false; }
        if (!Current(request)) return;
        if (linked && link!=null) {
            pendingLink=null;
            Selection=source;
            SelectedTab=null;
            SelectedLink=link;
            DialogResult=DialogResult.OK;
            return;
        }
        RetireRequest();
        verifying=false;
        search.Enabled=rows.Enabled=true;
        UpdateConfirm();
        Message("未连接到标签页。请点击「在浏览器中选」重试，或刷新列表。",true);
    }
    private bool Current(int request) { return request==generation && !IsDisposed && !Disposing && Visible; }
    private void Message(string text,bool warning)
    {
        status.Text=text;
        status.ForeColor=warning ? Error : Subtle;
    }
    private int BeginRead(string text)
    {
        RetireRequest();
        loading=true;
        verifying=false;
        search.Enabled=rows.Enabled=true;
        rows.Items.Clear();
        notice=null;
        tabs=new List<BrowserTab>();
        hover=-1;
        tip.SetToolTip(rows,"");
        Message(text,false);
        UpdateConfirm();
        return generation;
    }
    private void Filter(object previous)
    {
        string query=search.Text.Trim();
        var source=tabMode ? tabs.Cast<object>() : windows.Cast<object>();
        hover=-1;
        tip.SetToolTip(rows,"");
        rows.BeginUpdate();
        try {
            rows.Items.Clear();
            foreach (var item in source) {
                if (TitleOf(item).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)<0) continue;
                int i=rows.Items.Add(item);
                if (tabMode ? previous is BrowserTab && ((BrowserTab)item).Id==((BrowserTab)previous).Id :
                    Same(item as Candidate,previous as Candidate)) rows.SelectedIndex=i;
            }
        }
        finally { rows.EndUpdate(); }
        int count=rows.Items.Count;
        if (!String.IsNullOrEmpty(notice)) Message(notice,true);
        else if (count==0) Message("没有匹配的标题，请修改搜索内容或刷新列表。",false);
        else Message("共 "+count+(tabMode?" 个标签页":" 个窗口")+"。选中后确认，或双击直接选择。",false);
        UpdateConfirm();
    }
    private async void Reload()
    {
        object previous=rows.SelectedItem;
        var old=browsers.SelectedItem as Candidate;
        browsers.Enabled=false;
        int request=BeginRead("正在查找已打开的窗口…");
        windows=new List<Candidate>();
        List<Candidate> fresh;
        try { fresh=await Task.Run(()=>WindowWatcher.Candidates()); }
        catch { fresh=null; }
        if (!Current(request)) return;
        windows=fresh ?? new List<Candidate>();
        if (tabMode) {
            changing=true;
            browsers.Items.Clear();
            foreach (var entry in windows)
                if (!String.IsNullOrWhiteSpace(entry.Browser)) browsers.Items.Add(entry);
            var match=browsers.Items.Cast<Candidate>().FirstOrDefault(c=>Same(c,old));
            if (browsers.Items.Count>0) browsers.SelectedItem=match ?? browsers.Items[0];
            changing=false;
            browsers.Enabled=browsers.Items.Count>0;
            if (browsers.Enabled) { LoadTabs(match!=null ? previous as BrowserTab : null); return; }
            notice="没有找到浏览器窗口。请打开浏览器后刷新列表。";
        }
        else if (windows.Count==0) notice="未找到可选窗口。请打开游戏或应用后刷新列表。";
        if (fresh==null) notice="暂时无法读取窗口列表，请刷新重试。";
        loading=false;
        Filter(previous);
    }
    private async void LoadTabs(BrowserTab previous)
    {
        var source=browsers.SelectedItem as Candidate;
        if (source==null) return;
        int request=BeginRead("正在读取这个窗口的标签页…");
        List<BrowserTab> found;
        try { found=await BrowserTabs.ListAsync(source.Handle); }
        catch { found=null; }
        if (!Current(request)) return;
        if (!source.Matches()) notice="这个窗口已关闭。请刷新列表，选择其他浏览器窗口。";
        else if (found==null || found.Count==0) notice=BrowserLink.Supported(source)
            ? "也可以展开标签组、恢复窗口，再刷新列表。"
            : "暂时无法读取标签页。请展开标签组、恢复窗口后刷新，或改选应用窗口。";
        else tabs=found;
        loading=false;
        Filter(previous);
    }
    private async void Choose()
    {
        if (!confirm.Enabled || loading || verifying) return;
        var win=tabMode ? browsers.SelectedItem as Candidate : rows.SelectedItem as Candidate;
        var tab=rows.SelectedItem as BrowserTab;
        if (win==null || (tabMode && tab==null)) return;
        if (!win.Matches()) {
            rows.ClearSelected();
            Message("所选窗口已关闭，请刷新列表。",true);
            return;
        }
        if (tabMode) {
            int request=++generation;
            verifying=true;
            search.Enabled=rows.Enabled=false;
            UpdateConfirm();
            Message("正在确认标签页是否仍然打开…",false);
            List<BrowserTab> fresh;
            try { fresh=await BrowserTabs.ListAsync(win.Handle); }
            catch { fresh=null; }
            if (!Current(request)) return;
            verifying=false;
            search.Enabled=rows.Enabled=true;
            var target=fresh==null ? null : fresh.FirstOrDefault(t=>t.Id==tab.Id);
            if (!win.Matches() || target==null) {
                tabs=fresh ?? new List<BrowserTab>();
                notice=tabs.Count==0 ? "暂时无法确认该标签页，请刷新列表重试。" : null;
                Filter(null);
                if (notice==null) Message("所选标签页已关闭或移动，请重新选择。",true);
                return;
            }
            tab=target;
        }
        Selection=win;
        SelectedTab=tab;
        DialogResult=DialogResult.OK;
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel) RetireRequest();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) RetireRequest();
        base.Dispose(disposing);
        if (disposing) { tip.Dispose(); normal.Dispose(); header.Dispose(); small.Dispose(); bold.Dispose(); }
    }
}
