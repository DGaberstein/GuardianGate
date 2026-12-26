using System.Drawing;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The programs a parent sees: the setup wizard (GuardianGate-Setup.exe), the settings window
// (Start menu, GuardianGate) and the uninstaller (Apps & features). All need administrator rights;
// without them they restart themselves and Windows asks for an administrator's password.
public static class ParentApp
{
    public static int Setup(string[] args) => Start(args, () => SetupActions.IsInstalled && SetupActions.RunningFromInstallDir ? NewSettings() : new SetupWizard());
    public static int Settings(string[] args) => Start(args, () => SetupActions.IsInstalled ? NewSettings() : new SetupWizard());

    public enum Window { Web, Older }

    // The new settings window (web page in WebView2) when this PC can show it and it started, else the older one.
    public static Window SettingsKind(bool webAvailable, bool webFailed) => webAvailable && !webFailed ? Window.Web : Window.Older;

    public static Form NewSettings() => SettingsKind(WebUi.Available, webFailed: false) == Window.Web
        ? new WebWindow(Txt.S("GuardianGate settings", "GuardianGate-Einstellungen")) : new SettingsForm();
    public static int Uninstall(string[] args) => Start(args, () => new UninstallForm());
    public static int Cleanup(string[] args) => Start(args, () => new UninstallForm(cleanupOnly: true));

    private static int Start(string[] args, Func<Form> make)
    {
        if (!SetupActions.IsAdmin)
        {
            SetupActions.RelaunchElevated(args);
            return 0;
        }
        var ui = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.DpiUnawareGdiScaled); // Windows scales the whole window, text stays sharp
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new WindowSwap(make()));
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        return 0;
    }
}

// Runs the first window. When the new settings window cannot start (WebView2 fails), the older settings window
// becomes the main window in its place, so the parent always gets a settings window.
internal sealed class WindowSwap : ApplicationContext
{
    public WindowSwap(Form first)
    {
        MainForm = first;
        if (first is WebWindow web)
            web.StartFailed += () =>
            {
                if (ParentApp.SettingsKind(webAvailable: true, webFailed: true) != ParentApp.Window.Older) return;
                var older = new SettingsForm();
                MainForm = older; // set before the web window closes, so closing it does not end the program
                older.Show();
                web.Close();
            };
    }
}

// A window with a header, a scrolling page and buttons at the bottom.
internal abstract class ParentWindow : Form, IMessageFilter
{
    // The page scrolls with Windows' own scroll bar, so the wheel, the keys and a finger on a touch screen scroll it
    // as they always do. That bar is not in the look: while it is there, a strip lies over it and shows what the
    // page shows there, and the look's thin thumb (see ScrollStrip).
    private readonly Panel _pagePlace = new() { Dock = DockStyle.Fill, BackColor = Ui.Bg };
    protected readonly Panel Page = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Ui.Bg, Padding = new Padding(32, 24, 32, 24) };
    private readonly ScrollStrip _strip;
    protected readonly Panel Footer = new() { Dock = DockStyle.Bottom, Height = 78, Padding = new Padding(24, 15, 24, 15), BackColor = Ui.Bg };
    protected readonly Label Header = new() { AutoSize = true, Font = Ui.Body(9.5f), ForeColor = Ui.Muted, Location = new Point(62, 38) };
    private readonly Toast _toast = new();

    // The short message after an action, like in the phone app.
    protected void Say(string text, bool error = false) => _toast.Say(this, text, error);

    // True while an install or uninstall runs: the window then refuses to be closed by the person, so the work is
    // never left half done. Windows shutting down still closes it.
    protected bool Busy;

    internal static bool CloseAllowed(bool busy, CloseReason reason) => !(busy && reason == CloseReason.UserClosing);

    // The window never reaches under the taskbar or off the screen: at most the usable area minus a margin.
    // On 1366 x 768, or 1920 x 1080 at 150 %, the bottom buttons stay visible; the page scrolls instead.
    internal const int ScreenMargin = 16;
    internal static Size FitSize(Size wanted, Rectangle work) =>
        new(Math.Min(wanted.Width, Math.Max(320, work.Width - 2 * ScreenMargin)), Math.Min(wanted.Height, Math.Max(320, work.Height - 2 * ScreenMargin)));

    private void FitToScreen()
    {
        var work = Screen.FromControl(this).WorkingArea;
        MinimumSize = FitSize(MinimumSize, work);
        Size = FitSize(Size, work);
        if (StartPosition == FormStartPosition.CenterScreen)
            Location = new Point(work.Left + (work.Width - Width) / 2, work.Top + (work.Height - Height) / 2);
    }

    protected ParentWindow(string title)
    {
        // Our own black title bar (like the child's window) instead of Windows' one: the dotted shield, the name,
        // and buttons to minimise, maximise and close. Drag it to move; double-click to maximise.
        Text = title; Font = Ui.Body(); BackColor = Ui.Bg; StartPosition = FormStartPosition.CenterScreen;
        ForeColor = Ui.Fg; Icon = Logo.Icon; FormBorderStyle = FormBorderStyle.None; Padding = new Padding(Edge);
        Anim.ScaleTree(this); // sizes follow Windows display scaling (125 %, 150 % ...)
        Anim.DarkScrollBars(Page);
        _strip = new ScrollStrip(this) { Visible = false };
        _pagePlace.Controls.Add(Page);
        _pagePlace.Controls.Add(_strip);
        _strip.BringToFront();
        Page.Paint += (_, e) => PaintBackdrop(e.Graphics, e.ClipRectangle);
        Page.Resize += (_, _) => { PlaceStrip(); Centre(); PlaceSpot(); }; // also when the bar comes or goes
        // While the page scrolls it is drawn in one go (off screen), so text and cards arrive together instead of
        // one by one. Only while scrolling: kept on, a blinking text cursor would redraw the whole page.
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(Page, true);
        _scrollEnd.Tick += (_, _) => { _scrollEnd.Stop(); SetComposited(Page, false); };
        Page.Scroll += (_, _) => ScrollStarted();
        Page.MouseWheel += (_, _) => ScrollStarted();
        Page.ControlAdded += (_, e) => HookWheel(e.Control!);
        // The purple dots of the page follow the pointer while this window is the one in use (see FollowPointer).
        Activated += (_, _) => { Watch(true); FollowPointer(); };
        Deactivate += (_, _) => { Watch(false); _pointer = null; PlaceSpot(); };
        FormClosed += (_, _) => { Watch(false); _scrollEnd.Dispose(); };
        FormClosing += (_, e) =>
        {
            if (CloseAllowed(Busy, e.CloseReason)) return;
            e.Cancel = true;
            Say(Txt.S("Please wait until GuardianGate has finished.", "Bitte warte, bis GuardianGate fertig ist."));
        };
        ClientSize = new Size(Anim.S(920), Anim.S(720)); MinimumSize = new Size(Anim.S(800), Anim.S(560));
        Load += (_, _) => FitToScreen();
        var top = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Ui.Bg };
        top.Paint += (_, e) =>
        {
            Anim.Rule(e.Graphics, 0, top.Height - 2, top.Width); // the lower edge is a row of dots, as the website's header has it
            Logo.Draw(e.Graphics, new RectangleF(Anim.S(_logoX), Anim.S(13f), Anim.S(38f), Anim.S(38f))); // the dotted shield
        };
        // The name's box ends where the line under it begins: a label hides what lies under its box, and the box of
        // these letters is higher than they are, so it took the top row off the letters of that line.
        var name = new Label { Text = "GuardianGate", AutoSize = true, MaximumSize = new Size(0, 25), Font = Ui.Display(13.5f), ForeColor = Ui.Fg, Location = new Point(64, 11), BackColor = Color.Transparent };
        Header.Location = new Point(65, 36); Header.BackColor = Color.Transparent;
        var tag = new Label { Text = Txt.S("Protected by your family", "Geschützt von deiner Familie"), AutoSize = true, Font = Ui.Body(9.5f), ForeColor = Ui.Muted, BackColor = Color.Transparent };
        RoundButton Chrome(string what, string label)
        {
            var b = new RoundButton { Size = new Size(36, 36), BackColor = Ui.Panel, ForeColor = Ui.Fg, AccessibleName = label, TabStop = false, Text = "", UseVisualStyleBackColor = false };
            b.Glyph = what == "min" ? Icons.Minimise : what == "max" ? Icons.Maximise : Icons.Close;
            return b;
        }
        var min = Chrome("min", Txt.S("Minimise", "Minimieren"));
        var max = Chrome("max", Txt.S("Maximise", "Maximieren"));
        var close = Chrome("close", Txt.S("Close", "Schließen"));
        min.Click += (_, _) => WindowState = FormWindowState.Minimized;
        max.Click += (_, _) => ToggleMax();
        close.Click += (_, _) => Close();
        top.Controls.AddRange(new Control[] { name, Header, tag, min, max, close });
        // With somewhere to go back to (the preview), a back arrow on the left; this window then takes the place
        // of the one it came from, so there is only ever one GuardianGate window.
        Shown += (_, _) =>
        {
            if (ReturnTo == null) return;
            var back = Chrome("back", Txt.S("Back", "Zurück"));
            back.Glyph = Icons.Back;
            back.Location = new Point(Anim.S(16), (top.Height - back.Height) / 2);
            back.Click += (_, _) => Close();
            top.Controls.Add(back);
            _logoX = 60; name.Left = Anim.S(108); Header.Left = Anim.S(109);
            top.Invalidate();
        };
        void Place()
        {
            int gap = Anim.S(8), y = (top.Height - close.Height) / 2;
            close.Location = new Point(top.Width - close.Width - Anim.S(16), y);
            max.Location = new Point(close.Left - max.Width - gap, y);
            min.Location = new Point(max.Left - min.Width - gap, y);
            tag.Location = new Point(min.Left - tag.Width - Anim.S(16), (top.Height - tag.Height) / 2);
        }
        top.Layout += (_, _) => Place();
        foreach (Control c in new Control[] { top, name, Header, tag })
        {
            c.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left && e.Clicks == 1) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } };
            c.DoubleClick += (_, _) => ToggleMax();
        }
        Footer.Paint += (_, e) => Anim.Rule(e.Graphics, 0, 0, Footer.Width); // and the footer's upper edge
        Controls.Add(_pagePlace);
        Controls.Add(Footer);
        Controls.Add(top);
        Controls.Add(_toast);
        DoubleBuffered = true;
        Shown += (_, _) => ActiveControl = null; // no focus ring on the first button until the keyboard is used
        HandleCreated += (_, _) => { try { var round = 2; DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int)); } catch (Exception) { } }; // round corners (Windows 11)
    }

    private readonly System.Windows.Forms.Timer _scrollEnd = new() { Interval = 220 };
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);

    private void ScrollStarted()
    {
        if (!_scrollEnd.Enabled) SetComposited(Page, true);
        _scrollEnd.Stop(); _scrollEnd.Start();
    }

    // The page has moved under the window (the wheel, the thumb, the keys, a control that came into view). Windows
    // moves the picture of the page; what stays where it is in the window is drawn again: the purple dots around
    // their spot, and the strip with the thumb.
    private void PageMoved()
    {
        if (!Page.IsHandleCreated) return;
        var spot = _spot ?? RestSpot();
        Page.Invalidate(new Rectangle(spot.X - SpotReach - Grid, 0, (SpotReach + Grid) * 2, Page.ClientSize.Height), true);
        _strip.Invalidate();
    }

    // the wheel over a card or button scrolls the page too
    private void HookWheel(Control c)
    {
        c.MouseWheel += (_, _) => ScrollStarted();
        c.ControlAdded += (_, e) => HookWheel(e.Control!);
        foreach (Control child in c.Controls) HookWheel(child);
    }

    private static void SetComposited(Control c, bool on)
    {
        if (!c.IsHandleCreated) return;
        var ex = GetWindowLong(c.Handle, -20);
        var next = on ? ex | 0x02000000 : ex & ~0x02000000;
        if (next != ex) SetWindowLong(c.Handle, -20, next);
    }

    private const int Edge = 5; // a thin edge to grab for resizing
    private float _logoX = 16;
    public Form? ReturnTo { get; set; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void ToggleMax()
    {
        MaximizedBounds = Screen.FromHandle(Handle).WorkingArea; // keep the taskbar visible
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
    }

    // A soft shadow around the window, and resizing from its edges (it has no Windows frame).
    protected override CreateParams CreateParams
    {
        // No sizing frame style: with it, Windows draws its own light title strip whenever the window is not in front
        // (after opening another window, or during Win+Shift+S). Resizing still works through the edges below.
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; /* drop shadow */ cp.Style |= 0x00020000; /* minimise from the taskbar */ return cp; }
    }

    protected override void WndProc(ref Message m)
    {
        const int NcHitTest = 0x84;
        base.WndProc(ref m);
        if (m.Msg != NcHitTest || WindowState == FormWindowState.Maximized) return;
        var p = PointToClient(new Point(unchecked((short)(long)m.LParam), unchecked((short)((long)m.LParam >> 16))));
        bool l = p.X < Edge, r = p.X >= Width - Edge, t = p.Y < Edge, b = p.Y >= Height - Edge;
        m.Result = (IntPtr)(t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : b ? 15 : (int)m.Result);
    }
    // Behind the page: the website's dot grid (design/gg.css, body::before and body::after). Faint white dots every
    // 22 px, which scroll with the page, and purple dots around one spot: where the pointer is while this window is
    // the one in use, else at the upper right, where the website has them at rest. When the spot moves, only the
    // two places that change are drawn again.
    private const int Grid = DesignTokens.Grid;
    private const int GridAlpha = 17;   // the faint dots: rgba(255, 255, 255, .065), from 0 to 255
    private const int SpotReach = 216;  // the purple dots: a circle of 300 px that is clear from 72 % of it on,
    private const int SpotAlpha = 153;  // and lets 60 % through in its middle
    private const int SpotPause = 33;   // ms from one place of the purple dots to the next: the page is not drawn more often
    private Point? _pointer;            // where the pointer is, in the page; null while it is elsewhere
    private Point? _spot;               // where the purple dots are drawn
    private long _spotMoved;            // when the pointer last moved them
    private bool _watching;

    private int PageWidth => _pagePlace.ClientSize.Width; // the width of the page as it is seen, the strip included

    // Windows tells when the pointer moves over a window of this program or leaves one, and this window listens
    // while it is the one in use. No timer asks where the pointer is, so a window that is left alone does no work
    // for what is behind its page.
    private void Watch(bool on)
    {
        if (on == _watching) return;
        _watching = on;
        if (on) Application.AddMessageFilter(this); else Application.RemoveMessageFilter(this);
    }

    bool IMessageFilter.PreFilterMessage(ref Message m)
    {
        // what the mouse does in a window (0x0200 to 0x020E: it moves, a button, the wheel), a move over a frame
        // (0x00A0), and the pointer resting in a window or leaving one (0x02A0 to 0x02A3)
        if (m.Msg is (>= 0x0200 and <= 0x020E) or 0x00A0 or (>= 0x02A0 and <= 0x02A3)) FollowPointer();
        return false; // seen, not taken
    }

    private void FollowPointer()
    {
        if (!Page.IsHandleCreated || !Visible) return;
        var p = Page.PointToClient(Cursor.Position);
        if (!new Rectangle(0, 0, PageWidth, Page.ClientSize.Height).Contains(p) || !Anim.Motion)
        {
            _pointer = null; // off the page: the dots go back to their place at once
            PlaceSpot();
            return;
        }
        var now = Environment.TickCount64;
        if (now - _spotMoved < SpotPause) return; // too soon after the last move: the next one brings the dots up
        _pointer = p;
        _spotMoved = now;
        PlaceSpot();
    }

    private Point RestSpot() => new(PageWidth * 72 / 100, Page.ClientSize.Height * 18 / 100);

    // Moves the purple dots to where they belong now.
    private void PlaceSpot()
    {
        if (!Page.IsHandleCreated) return;
        var to = _pointer ?? RestSpot();
        if (to == _spot) return;
        foreach (var s in new[] { _spot, to })
            if (s is Point c) Page.Invalidate(new Rectangle(c.X - SpotReach - Grid, c.Y - SpotReach - Grid, (SpotReach + Grid) * 2, (SpotReach + Grid) * 2), true);
        _strip.Invalidate();
        _spot = to;
    }

    private static Bitmap? _dotTile;
    private static readonly SolidBrush?[] SpotBrushes = new SolidBrush?[SpotAlpha + 1]; // one for each strength, made when first used

    // Draws what is behind the page into `clip`, measured from the page's upper left corner: the grid, and the
    // purple dots of it that lie within reach of the spot.
    private void PaintBackdrop(Graphics g, Rectangle clip)
    {
        _dotTile ??= MakeTile();
        int ox = Page.AutoScrollPosition.X, oy = Page.AutoScrollPosition.Y;
        using (var brush = new TextureBrush(_dotTile) { WrapMode = System.Drawing.Drawing2D.WrapMode.Tile })
        {
            brush.TranslateTransform(((ox % Grid) + Grid) % Grid, ((oy % Grid) + Grid) % Grid);
            g.FillRectangle(brush, clip);
        }
        if (Ui.HighContrast) return;
        var s = _spot ?? RestSpot();
        int x0 = Math.Max(s.X - SpotReach, clip.Left - 2), x1 = Math.Min(s.X + SpotReach, clip.Right + 2);
        int y0 = Math.Max(s.Y - SpotReach, clip.Top - 2), y1 = Math.Min(s.Y + SpotReach, clip.Bottom + 2);
        if (x0 > x1 || y0 > y1) return;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        var startX = x0 - (((x0 - ox) % Grid) + Grid) % Grid + Grid / 2;
        var startY = y0 - (((y0 - oy) % Grid) + Grid) % Grid + Grid / 2;
        for (var y = startY; y <= y1; y += Grid)
            for (var x = startX; x <= x1; x += Grid)
            {
                var d = MathF.Sqrt((x - s.X) * (x - s.X) + (y - s.Y) * (y - s.Y)) / SpotReach;
                var a = (int)(SpotAlpha * (1 - d));
                if (a < 4) continue;
                // a dot as the stylesheet's gradient gives it (1.3 px to 1.8 px): two by two pixels and a fainter rim
                var core = SpotBrushes[a] ??= new SolidBrush(Anim.Alpha(Ui.Accent, a));
                var rim = SpotBrushes[a * 44 / 100] ??= new SolidBrush(Anim.Alpha(Ui.Accent, a * 44 / 100));
                g.FillRectangle(core, x - 1, y - 1, 2, 2);
                g.FillRectangle(rim, x - 1, y - 2, 2, 1); g.FillRectangle(rim, x - 1, y + 1, 2, 1);
                g.FillRectangle(rim, x - 2, y - 1, 1, 2); g.FillRectangle(rim, x + 1, y - 1, 1, 2);
            }
    }

    private static Bitmap MakeTile()
    {
        var tile = new Bitmap(Grid, Grid);
        using var g = Graphics.FromImage(tile);
        g.Clear(Ui.Bg);
        if (Ui.HighContrast) return tile;
        // a dot as the stylesheet's gradient gives it (1 px to 1.4 px): two by two pixels in the middle of the cell
        using var dot = new SolidBrush(Anim.Alpha(Color.White, GridAlpha));
        g.FillRectangle(dot, Grid / 2 - 1, Grid / 2 - 1, 2, 2);
        return tile;
    }

    private const int ThumbWidth = 6, ThumbGap = 4, ThumbShortest = 36;

    // The thumb of a strip `view` px high, for a page `all` px long of which `moved` px lie above the window: how far
    // down it begins and how long it is. It is as long, of the way it can go, as the window shows of the page, but
    // never too short to hold. No thumb while the whole page is seen.
    internal static (int Top, int Length)? ThumbPlace(int view, int all, int moved)
    {
        var way = view - 2 * ThumbGap;
        if (all <= view || way <= ThumbShortest) return null;
        var length = Math.Max(ThumbShortest, (int)((long)way * view / all));
        return (ThumbGap + (int)((long)Math.Clamp(moved, 0, all - view) * (way - length) / (all - view)), length);
    }

    // The other way round: how far the page is moved when the thumb begins `top` px down.
    internal static int MovedFor(int view, int all, int top)
    {
        if (ThumbPlace(view, all, 0) is not { } thumb) return 0;
        var way = view - 2 * ThumbGap - thumb.Length;
        return way <= 0 ? 0 : Math.Clamp((int)((long)(top - ThumbGap) * (all - view) / way), 0, all - view);
    }
    // The strip over Windows' scroll bar. It shows what the page shows there, and the look's thumb: thin, with no
    // track under it, in the grey of an edge that can be seen (3:1), lighter while it is pointed at or held. Like
    // the bar, it is there only while the page is longer than the window. Holding the thumb moves the page; a click
    // above or below it moves the page by one window; the wheel works on the strip as on the page.
    private sealed class ScrollStrip : Control
    {
        private readonly ParentWindow _window;
        private bool _hot;   // pointed at
        private int? _grab;  // while the thumb is held: how far down in it

        public ScrollStrip(ParentWindow window)
        {
            _window = window;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false; BackColor = Ui.Bg;
        }

        private Panel Page => _window.Page;
        private int View => Page.ClientSize.Height;                                 // how much of the page the window shows
        private int All => Page.DisplayRectangle.Height + Page.Padding.Vertical;    // how long the page is, its padding included

        private Rectangle Thumb() =>
            ThumbPlace(View, All, -Page.AutoScrollPosition.Y) is { } thumb ? new Rectangle(Width - ThumbGap - ThumbWidth, thumb.Top, ThumbWidth, thumb.Length) : Rectangle.Empty;

        private void ScrollTo(int y)
        {
            _window.ScrollStarted(); // drawn in one go, as when Windows' bar moves the page
            Page.AutoScrollPosition = new Point(-Page.AutoScrollPosition.X, Math.Max(0, y));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // the page's backdrop goes on under the strip without a seam: it is drawn in the page's measure
            var g = e.Graphics;
            var state = g.Save();
            g.TranslateTransform(-Left, -Top);
            var clip = e.ClipRectangle;
            clip.Offset(Left, Top);
            _window.PaintBackdrop(g, clip);
            g.Restore(state);
            var thumb = Thumb();
            if (thumb.IsEmpty) return;
            Anim.Crisp(g);
            Anim.Plate(g, thumb, ThumbWidth / 2f, _hot || _grab != null ? Ui.EdgeHover : Ui.Edge, null);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var thumb = Thumb();
            if (e.Button != MouseButtons.Left || thumb.IsEmpty) return;
            if (e.Y >= thumb.Top && e.Y < thumb.Bottom) { _grab = e.Y - thumb.Top; Invalidate(); }
            else ScrollTo(-Page.AutoScrollPosition.Y + (e.Y < thumb.Top ? -1 : 1) * View);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_grab is int grab) ScrollTo(MovedFor(View, All, e.Y - grab));
            else if (!_hot) { _hot = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (_grab != null) { _grab = null; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hot) { _hot = false; Invalidate(); } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x020A /* WM_MOUSEWHEEL */ && Page.IsHandleCreated) { SendMessage(Page.Handle, m.Msg, m.WParam, m.LParam); return; }
            base.WndProc(ref m);
        }
    }

    // Puts the strip where Windows' scroll bar is: beside the page, as high as the page is seen. No bar, no strip.
    private void PlaceStrip()
    {
        var bar = Page.Width - Page.ClientSize.Width;
        if (bar > 0) _strip.Bounds = new Rectangle(Page.Left + Page.ClientSize.Width, Page.Top, bar, Page.ClientSize.Height);
        _strip.Visible = bar > 0;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, int w, int l);

    // Stops drawing while a page is rebuilt, then shows the finished page at once (no half-drawn cards).
    protected void Frozen(Control c, Action build)
    {
        if (!c.IsHandleCreated) { build(); return; }
        SendMessage(c.Handle, 0x000B /* WM_SETREDRAW */, 0, 0);
        try { build(); }
        finally
        {
            SendMessage(c.Handle, 0x000B, 1, 0);
            c.Invalidate(true);
            c.Update();
        }
    }

    protected void ShowPage(params Control[] content)
    {
        Frozen(Page, () =>
        {
            Page.SuspendLayout();
            foreach (var old in Page.Controls.Cast<Control>().ToList()) old.Dispose();
            Page.Controls.Clear();
            var column = Ui.Column(760);
            column.Controls.AddRange(content);
            column.Margin = new Padding(0, 0, 0, Page.Padding.Bottom);
            column.LocationChanged += (_, _) => PageMoved();        // the page was scrolled
            column.SizeChanged += (_, _) => _strip.Invalidate();    // the page got longer or shorter: so did the thumb
            Page.Controls.Add(column); // scaled on joining
            Page.ResumeLayout();
            Page.AutoScrollPosition = new Point(0, 0);
            Centre();
        });
        PlaceStrip();
        _strip.Invalidate();
    }

    // On a wide (or maximised) window the page sits in the middle instead of in a strip on the left. The middle is
    // that of the page as it is seen, so a page with a scroll bar stands where one without it stands.
    private void Centre()
    {
        if (Page.Controls.Count == 0) return;
        var column = Page.Controls[0];
        var left = Math.Max(Page.Padding.Left, (PageWidth - column.Width) / 2);
        column.Location = new Point(left, Page.Padding.Top + Page.AutoScrollPosition.Y);
    }
    protected void Buttons(params Button[] buttons)
    {
        // The first button is the main one, on the right (Continue, Save); the others (Cancel, Back, Close)
        // go to the left edge, so the two are never mixed up.
        Footer.Controls.Clear();
        var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty };
        var left = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty };
        foreach (var b in buttons) b.MinimumSize = new Size(108, 48);
        for (var i = 0; i < buttons.Length; i++)
        {
            if (i == 0) { buttons[i].Margin = Padding.Empty; right.Controls.Add(buttons[i]); }
            else { buttons[i].Margin = new Padding(0, 0, 10, 0); left.Controls.Add(buttons[i]); }
        }
        Footer.Controls.Add(right);
        Footer.Controls.Add(left);
    }

    protected static string Err(Exception ex) => ex is System.ComponentModel.Win32Exception w ? $"{w.Message} ({w.NativeErrorCode})" : ex.Message;
}

internal sealed class SetupWizard : ParentWindow
{
    private sealed class Choice
    {
        public required WinAccount Account;
        public bool Selected;
        public bool MakeStandard = true;
        public ChildLink? Link;
    }

    private readonly AccountService _accounts = new();
    private readonly SettingsStore _store = new();
    private readonly bool _update = SetupActions.IsInstalled;
    private List<Choice> _choices = new();
    private int _ruleIndex;
    private RulesEditor? _editor;

    public SetupWizard() : base(Txt.S("Set up GuardianGate", "GuardianGate einrichten"))
    {
        Shown += (_, _) => Welcome();
    }

    private void Step(int n, int of, string name) =>
        Header.Text = Txt.S($"Step {n} of {of} · {name}", $"Schritt {n} von {of} · {name}");

    private int Steps => _update ? 3 : 5;

    // ---------- 1. welcome and the parent's password ----------

    private void Welcome()
    {
        Step(1, Steps, Txt.S("Welcome", "Willkommen"));
        var me = Preview.On ? Preview.ParentName : Environment.UserName; // never the real account name in the preview
        var content = new List<Control>
        {
            Ui.Heading(_update ? Txt.S("Update GuardianGate", "GuardianGate aktualisieren") : Txt.S("Set up GuardianGate", "GuardianGate einrichten"), 22f),
        };
        if (_update)
        {
            content.Add(Ui.Text(Txt.S($"This installs version {SetupActions.Version}. Your children, their rules, the time they used and your phones stay as they are.",
                                      $"Das installiert Version {SetupActions.Version}. Deine Kinder, ihre Regeln, die genutzte Zeit und deine Handys bleiben, wie sie sind."), 11f));
        }
        else
        {
            content.Add(Ui.Text(Txt.S("GuardianGate is open, not hidden: your child sees that it is there and what the rules are. It does not take screenshots, log keys or read chats.",
                                      "GuardianGate ist offen, nicht versteckt: Dein Kind sieht, dass es da ist und welche Regeln gelten. Es macht keine heimlichen Screenshots, zeichnet keine Tasten auf und liest keine Chats."), 11f));
            content.Add(Ui.List(new[]
            {
                (Txt.S("Only you change the rules", "Nur du änderst die Regeln"),
                 Txt.S("You keep this administrator account. Only you can change rules, turn protection off or uninstall.",
                       "Du behältst dieses Administrator-Konto. Nur du kannst Regeln ändern, den Schutz ausschalten oder deinstallieren.")),
                (Txt.S("Children use standard accounts", "Kinder nutzen Standard-Konten"),
                 Txt.S("So they cannot switch GuardianGate off.", "So können sie GuardianGate nicht ausschalten.")),
                (Txt.S("Works without internet", "Funktioniert ohne Internet"),
                 Txt.S("The rules run on this PC.", "Die Regeln laufen auf diesem PC.")),
                (Txt.S("Unlock with your password", "Mit deinem Passwort entsperren"),
                 Txt.S("When time is up, your child sees a notice. You can unlock or give more time there.",
                       "Wenn die Zeit um ist, sieht dein Kind einen Hinweis. Dort kannst du entsperren oder mehr Zeit geben.")),
            }.Select(x => Ui.ListRow(x.Item1, x.Item2))));
        }

        var next = Ui.Button(Txt.S("Continue", "Weiter"), primary: true);
        next.Click += (_, _) => { if (_update) Install(); else Children(); };
        var cancel = Ui.Button(Txt.S("Cancel", "Abbrechen"));
        cancel.Click += (_, _) => Close();

        bool blank;
        try { blank = SetupActions.HasBlankPassword(me); } catch { blank = false; }
        if (blank)
        {
            next.Enabled = false;
            content.Add(Ui.Notice(Txt.S($"Your account \"{me}\" has no password. Then a child could pass the Windows admin prompt just by clicking Yes. Please set one now:",
                                        $"Dein Konto \"{me}\" hat kein Passwort. Dann könnte ein Kind die Windows-Admin-Abfrage einfach mit Ja bestätigen. Bitte lege jetzt eins fest:"), warning: true));
            var p1 = new Field(260); p1.Box.UseSystemPasswordChar = true;
            var p2 = new Field(260); p2.Box.UseSystemPasswordChar = true;
            var msg = Ui.Text("", 9.5f, Ui.Danger);
            var set = Ui.Button(Txt.S("Set password", "Passwort festlegen"), primary: true);
            set.Click += (_, _) =>
            {
                if (p1.Box.Text.Length < 4) { msg.Text = Txt.S("At least 4 characters.", "Mindestens 4 Zeichen."); return; }
                if (p1.Box.Text != p2.Box.Text) { msg.Text = Txt.S("The two passwords are not the same.", "Die beiden Passwörter sind nicht gleich."); return; }
                try { SetupActions.SetPassword(SetupActions.CurrentUserSid, p1.Box.Text); }
                catch (Exception ex) { msg.Text = Err(ex); return; }
                p1.Box.Text = p2.Box.Text = "";
                msg.ForeColor = Ui.Accent; msg.Text = Txt.S("Done. Remember this password: you need it to unlock your child's PC.", "Erledigt. Merke dir das Passwort: Du brauchst es, um den PC deines Kindes zu entsperren.");
                next.Enabled = true; set.Enabled = false;
            };
            var form = Ui.Column(640);
            form.Controls.AddRange(new Control[] { Ui.Text(Txt.S("New password", "Neues Passwort"), 9.5f), p1, Ui.Text(Txt.S("Repeat it", "Wiederholen"), 9.5f), p2, msg, set });
            content.Add(Ui.Boxed(form));
        }
        else
        {
            content.Add(Ui.Notice(Txt.S($"You are signed in as \"{me}\", an administrator. This is the parent account.",
                                        $"Du bist als \"{me}\" angemeldet, ein Administrator. Das ist das Eltern-Konto."), warning: false));
        }
        ShowPage(content.ToArray());
        Buttons(next, cancel);
    }

    // ---------- 2. which accounts are children ----------

    private void Children()
    {
        Step(2, Steps, Txt.S("Children", "Kinder"));
        if (_choices.Count == 0) LoadChoices();
        var list = Ui.Column(680);
        void Fill()
        {
            list.Controls.Clear();
            if (_choices.Count == 0)
                list.Controls.Add(Ui.Text(Txt.S("There is no other account on this PC yet. Create one for your child below.",
                                                "Auf diesem PC gibt es noch kein anderes Konto. Lege unten eins für dein Kind an."), 10.5f, Ui.Fg));
            var rows = new List<Control>();
            foreach (var c in _choices)
            {
                // The design's list: name and account type on the left, the switch on the right.
                var pick = new Toggle { Checked = c.Selected, AccessibleName = c.Account.Name, Margin = Padding.Empty };
                pick.CheckedChanged += (_, _) => c.Selected = pick.Checked;
                rows.Add(Ui.ListRow(c.Account.Name,
                    c.Account.IsAdministrator ? Txt.S("Administrator: could switch GuardianGate off", "Administrator: könnte GuardianGate ausschalten") : Txt.S("Standard account", "Standard-Konto"),
                    pick));
                if (c.Account.IsAdministrator)
                {
                    var std = new Toggle
                    {
                        Checked = c.MakeStandard, Margin = new Padding(0, 10, 0, 10), ForeColor = Ui.Fg, TextWidth = 520,
                        Text = Txt.S($"Make {c.Account.Name} a standard account (recommended)", $"{c.Account.Name} in ein Standard-Konto umwandeln (empfohlen)"),
                    };
                    std.CheckedChanged += (_, _) => c.MakeStandard = std.Checked;
                    rows.Add(std);
                }
            }
            if (rows.Count > 0) list.Controls.Add(Ui.List(rows));
        }
        Fill();

        var add = Ui.Button(Txt.S("+ New account for a child", "+ Neues Konto für ein Kind"));
        add.Click += (_, _) =>
        {
            using var dlg = new NewAccountDialog();
            if (dlg.ShowDialog(this) != DialogResult.OK || dlg.NewAccount == null) return;
            _choices.Add(new Choice { Account = dlg.NewAccount, Selected = true, MakeStandard = false });
            Fill();
        };
        var error = Ui.Text("", 10f, Ui.Danger);
        ShowPage(Ui.Heading(Txt.S("Who uses this PC?", "Wer nutzt diesen PC?"), 20f),
             Ui.Text(Txt.S("Tick the accounts of your children. Your own account is not listed: it is never limited.",
                           "Hake die Konten deiner Kinder an. Dein eigenes Konto steht nicht in der Liste: Es wird nie eingeschränkt."), 10.5f),
             list, add, error);

        var next = Ui.Button(Txt.S("Continue", "Weiter"), primary: true);
        next.Click += (_, _) =>
        {
            if (!_choices.Any(c => c.Selected)) { error.Text = Txt.S("Tick at least one child.", "Hake mindestens ein Kind an."); return; }
            _ruleIndex = 0;
            Rules();
        };
        var back = Ui.Button(Txt.S("Back", "Zurück"));
        back.Click += (_, _) => Welcome();
        Buttons(next, back);
    }

    private void LoadChoices()
    {
        var me = Preview.On ? Preview.ParentSid : SetupActions.CurrentUserSid; // the preview shows sample accounts only
        var linked = _store.Load().Links;
        _choices = _accounts.ListAccounts()
            .Where(a => a.Sid != me && !IsBuiltIn(a))
            .Select(a => new Choice { Account = a, Selected = linked.Any(l => l.Sid == a.Sid), Link = linked.FirstOrDefault(l => l.Sid == a.Sid) })
            .ToList();
    }

    // The built-in Administrator (RID 500) and Guest (501) accounts.
    private static bool IsBuiltIn(WinAccount a) => a.Sid.EndsWith("-500") || a.Sid.EndsWith("-501");

    // ---------- 3. rules for each child ----------

    private void Rules()
    {
        var picked = _choices.Where(c => c.Selected).ToList();
        var c = picked[_ruleIndex];
        c.Link ??= WeekModel.ToLink(new ChildLink(Guid.NewGuid().ToString("N")[..8], c.Account.Name, c.Account.Sid, 120, Web: new WebFilterSettings()),
            Presets.Week(Presets.All[1]));
        Step(3, Steps, Txt.S("Rules", "Regeln"));
        _editor = new RulesEditor();
        _editor.Load(c.Link);
        ShowPage(Ui.Heading(picked.Count > 1 ? Txt.S($"Rules for {c.Account.Name} ({_ruleIndex + 1} of {picked.Count})", $"Regeln für {c.Account.Name} ({_ruleIndex + 1} von {picked.Count})")
                                         : Txt.S($"Rules for {c.Account.Name}", $"Regeln für {c.Account.Name}"), 20f),
             Ui.Text(Txt.S("A starting point: you can change every rule later in GuardianGate settings.",
                           "Ein Startpunkt: Du kannst jede Regel später in den GuardianGate-Einstellungen ändern."), 10.5f),
             _editor);

        var last = _ruleIndex == picked.Count - 1;
        var next = Ui.Button(last ? Txt.S("Install and protect", "Installieren und schützen") : Txt.S("Next child", "Nächstes Kind"), primary: true);
        next.Click += (_, _) =>
        {
            c.Link = _editor.Apply(c.Link);
            if (last) Install(); else { _ruleIndex++; Rules(); }
        };
        var back = Ui.Button(Txt.S("Back", "Zurück"));
        back.Click += (_, _) =>
        {
            c.Link = _editor.Apply(c.Link);
            if (_ruleIndex == 0) Children(); else { _ruleIndex--; Rules(); }
        };
        Buttons(next, back);
    }

    // ---------- 4. install ----------

    private async void Install()
    {
        Step(_update ? 2 : 4, Steps, Txt.S("Installing", "Installation"));
        var log = Ui.Column(680);
        var bar = new ProgressBar { Style = ProgressBarStyle.Marquee, Width = 600, Height = 8, Margin = new Padding(0, 6, 0, 14) };
        ShowPage(Ui.Heading(Txt.S("Setting up protection…", "Schutz wird eingerichtet…"), 20f), bar, log);
        Buttons();
        var progress = new Progress<string>(line => log.Controls.Add(Ui.Text("✓  " + line, 10.5f, Ui.Fg)));
        var picked = _choices.Where(c => c.Selected).ToList();
        var current = SetupOrder.Install;
        Busy = true;
        try
        {
            if (Preview.On)
            {
                // Shows the steps without doing them.
                IProgress<string> p = progress;
                foreach (var line in new[]
                {
                    Txt.S("Copying the program", "Programm wird kopiert"), Txt.S("Setting up the GuardianGate service", "GuardianGate-Dienst wird eingerichtet"),
                    Txt.S("Adding GuardianGate to the Start menu and Apps", "GuardianGate wird ins Startmenü und zu den Apps hinzugefügt"), Txt.S("Starting protection", "Schutz wird gestartet"),
                    Txt.S("Saving the rules (preview: not saved)", "Regeln werden gespeichert (Vorschau: nicht gespeichert)"),
                })
                { p.Report(line); await Task.Delay(450); }
                Done();
                return;
            }
            await Task.Run(() =>
            {
                IProgress<string> p = progress;
                // Install and start first (SetupOrder), so accounts are changed only once protection is running.
                foreach (var step in SetupOrder.Steps(_update))
                {
                    current = step;
                    switch (step)
                    {
                        case SetupOrder.Install:
                            SetupActions.Install(p);
                            Thread.Sleep(3000); // the service applies the Safe Mode and time zone protection as it starts
                            break;
                        case SetupOrder.SaveRules:
                            p.Report(Txt.S("Saving the rules", "Regeln werden gespeichert"));
                            _store.Update(s => s with
                            {
                                Links = s.Links.Where(l => picked.All(c => c.Account.Sid != l.Sid)).Concat(picked.Select(c => c.Link!)).ToList(),
                            });
                            break;
                        case SetupOrder.MakeStandard:
                            foreach (var c in picked.Where(c => c.Account.IsAdministrator && c.MakeStandard))
                            {
                                p.Report(Txt.S($"Making {c.Account.Name} a standard account", $"{c.Account.Name} wird ein Standard-Konto"));
                                _accounts.DemoteToStandard(c.Account.Sid);
                            }
                            break;
                    }
                }
            });
            Done();
        }
        catch (Exception ex)
        {
            bar.Visible = false;
            var report = CrashLog.Write(ex, "setup: " + current);
            // Whatever failed, the service that was there before (or the one just installed) should run again.
            await Task.Run(() => { try { SetupActions.StartService(); } catch (Exception) { } });
            log.Controls.Add(Ui.Notice(FailedText(current), warning: true));
            var retry = Ui.Button(Txt.S("Try again", "Nochmal versuchen"), primary: true);
            retry.Click += (_, _) => Install();
            var close = Ui.Button(Txt.S("Close", "Schließen"));
            close.Click += (_, _) => Close();
            if (report != null)
            {
                var show = Ui.Button(Txt.S("Problem report", "Problembericht"));
                show.Click += (_, _) => CrashLog.Show(report);
                Buttons(retry, show, close);
            }
            else Buttons(retry, close);
        }
        finally { Busy = false; }
    }

    // What a failed step means for the PC, in plain words. The details are in the problem report.
    private static string FailedText(string step) => step switch
    {
        SetupOrder.Install => Txt.S("GuardianGate could not be installed. No account was changed. Try again, or open the problem report.",
                                    "GuardianGate konnte nicht installiert werden. Kein Konto wurde geändert. Versuche es nochmal oder öffne den Problembericht."),
        SetupOrder.SaveRules => Txt.S("Protection is running, but the rules could not be saved. No account was changed. Try again, or open the problem report.",
                                      "Der Schutz läuft, aber die Regeln konnten nicht gespeichert werden. Kein Konto wurde geändert. Versuche es nochmal oder öffne den Problembericht."),
        _ => Txt.S("Protection is running and the rules are saved, but an account could not be made a standard account. Try again, or open the problem report.",
                   "Der Schutz läuft und die Regeln sind gespeichert, aber ein Konto konnte nicht zum Standard-Konto gemacht werden. Versuche es nochmal oder öffne den Problembericht."),
    };

    // ---------- 5. done ----------

    private void Done()
    {
        Step(Steps, Steps, Txt.S("Done", "Fertig"));
        var checks = ProtectionChecks.Run();
        ShowPage(Ui.Heading(checks.All(c => c.Ok) ? Txt.S("This PC is protected", "Dieser PC ist geschützt") : Txt.S("Almost done", "Fast fertig"), 22f),
             Ui.List(checks.Select(c => Ui.CheckRow(c.Ok, c.Text))),
             Ui.Text(Txt.S("Children who are signed in right now should sign out and in once, so every rule applies.",
                           "Kinder, die gerade angemeldet sind, sollten sich einmal ab- und wieder anmelden, damit alle Regeln gelten."), 10.5f, Ui.Fg),
             Ui.Text(Txt.S("To change rules later: Start menu, GuardianGate. Windows asks for your password.",
                           "Regeln später ändern: Startmenü, GuardianGate. Windows fragt nach deinem Passwort."), 10.5f, Ui.Fg));
        var finish = Ui.Button(Txt.S("Finish", "Fertig"), primary: true);
        finish.Click += (_, _) => Close();
        var settings = Ui.Button(Txt.S("Open settings", "Einstellungen öffnen"));
        settings.Click += (_, _) =>
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SetupActions.InstalledExe, "--settings") { UseShellExecute = true });
            Close();
        };
        Buttons(finish, settings);
    }
}

// The same checks as "gg check", as lines for the screens.
internal static class ProtectionChecks
{
    public static List<(bool Ok, string Text)> Run()
    {
        if (Preview.On) return Preview.SampleChecks();
        var result = new List<(bool, string)>();
        bool running;
        try { running = SetupActions.ProtectionOn; } catch { running = false; }
        result.Add((running, running ? Txt.S("Protection is on", "Der Schutz ist an") : Txt.S("Protection is off", "Der Schutz ist aus")));
        try
        {
            var hs = SystemHardening.Check();
            result.Add((hs.SafeModeProtected, hs.SafeModeProtected ? Txt.S("Also works in Safe Mode", "Wirkt auch im abgesicherten Modus")
                                                                   : Txt.S("Does not run in Safe Mode yet", "Läuft noch nicht im abgesicherten Modus")));
            result.Add((!hs.UsersCanChangeTimeZone, !hs.UsersCanChangeTimeZone ? Txt.S("Children cannot change the time zone", "Kinder können die Zeitzone nicht ändern")
                                                                              : Txt.S("Children can still change the time zone", "Kinder können die Zeitzone noch ändern")));
        }
        catch (Exception ex) { result.Add((false, ex.Message)); }
        var dns = DnsFilter.Normalize(new SettingsStore().Load().DnsFilter);
        if (dns != DnsFilter.Off)
        {
            bool inPlace;
            try { inPlace = DnsFilter.InPlace(dns); } catch { inPlace = false; }
            result.Add((inPlace, inPlace ? Txt.S("The web filter for the whole PC is on", "Der Webfilter für den ganzen PC ist an")
                                         : Txt.S("The web filter for the whole PC is not in place yet (it is applied within a minute)", "Der Webfilter für den ganzen PC wirkt noch nicht (er wird in einer Minute gesetzt)")));
        }
        string me;
        try { me = SetupActions.CurrentUserSid; } catch { me = ""; }
        result.AddRange(AccountRows(new AccountService().ListAccounts(), new SettingsStore().Load().Links, me));
        return result;
    }

    // One row per child, and a warning for every other standard account (Guest too) that has no rules: a child
    // could simply use it. An administrator child is never OK. Other administrators are parents, not listed.
    public static List<(bool Ok, string Text)> AccountRows(List<WinAccount> accounts, List<ChildLink> links, string currentSid)
    {
        var result = new List<(bool, string)>();
        foreach (var l in links)
        {
            var a = accounts.FirstOrDefault(x => x.Sid == l.Sid);
            if (a == null) result.Add((false, Txt.S($"{l.ChildName}: the account no longer exists", $"{l.ChildName}: Das Konto gibt es nicht mehr")));
            else result.Add((!a.IsAdministrator, a.IsAdministrator
                ? Txt.S($"{l.ChildName} is an administrator and could switch GuardianGate off", $"{l.ChildName} ist Administrator und könnte GuardianGate ausschalten")
                : Txt.S($"{l.ChildName} uses a standard account", $"{l.ChildName} nutzt ein Standard-Konto")));
        }
        foreach (var a in accounts.Where(a => !a.IsAdministrator && a.Sid != currentSid && links.All(l => l.Sid != a.Sid)))
            result.Add((false, Txt.S($"{a.Name} can use this PC without any limits", $"{a.Name} kann diesen PC ohne Grenzen nutzen")));
        return result;
    }
}

internal sealed class NewAccountDialog : Form
{
    private readonly Field _name = new(300);
    private readonly Field _p1 = new(300);
    private readonly Field _p2 = new(300);
    private readonly Label _error = Ui.Text("", 9.5f, Ui.Danger, 360);
    public WinAccount? NewAccount { get; private set; }

    public NewAccountDialog()
    {
        Text = Txt.S("New account for a child", "Neues Konto für ein Kind");
        _name.Box.MaxLength = 20; _p1.Box.UseSystemPasswordChar = true; _p2.Box.UseSystemPasswordChar = true;
        _error.Visible = false; // takes no room until there is something to say
        _error.TextChanged += (_, _) => _error.Visible = _error.Text != "";
        var ok = Ui.Button(Txt.S("Create account", "Konto anlegen"), primary: true);
        var cancel = Ui.Button(Txt.S("Cancel", "Abbrechen"));
        ok.Click += (_, _) =>
        {
            if (_p1.Box.Text != _p2.Box.Text) { _error.Text = Txt.S("The two passwords are not the same.", "Die beiden Passwörter sind nicht gleich."); return; }
            try { NewAccount = SetupActions.CreateChildAccount(_name.Box.Text, _p1.Box.Text); DialogResult = DialogResult.OK; }
            catch (Exception ex) { _error.Text = ex.Message; }
        };
        Label Caption(string text) { var l = Ui.Text(text, 9.75f, Ui.Muted); l.Font = Ui.Body(9.75f, FontStyle.Bold); l.Margin = new Padding(0, 6, 0, 4); return l; }
        var col = Ui.Column(380);
        col.Controls.AddRange(new Control[]
        {
            Ui.Text(Txt.S("A standard account: your child can use the PC but not change Windows settings or install programs for everyone.",
                          "Ein Standard-Konto: Dein Kind kann den PC nutzen, aber keine Windows-Einstellungen ändern oder Programme für alle installieren."), 10f, null, 360),
            Caption(Txt.S("Name (what your child sees on the sign-in screen)", "Name (so sieht dein Kind es beim Anmelden)")), _name,
            Caption(Txt.S("Password (leave empty for none)", "Passwort (leer lassen für keins)")), _p1,
            Caption(Txt.S("Repeat the password", "Passwort wiederholen")), _p2,
            _error,
        });
        _name.Width = _p1.Width = _p2.Width = 360;
        Ui.Dialog(this, Text, col, ok, cancel);
    }
}

internal sealed class UninstallForm : ParentWindow
{
    // One line per item: nothing left, removed now, or could not be removed (with what to do).
    private static void ShowLeftovers(FlowLayoutPanel log, List<SetupActions.Leftover> items, bool keptData)
    {
        var col = Ui.Column(640);
        col.Controls.Add(Ui.Heading(Txt.S("Checked for leftovers", "Auf Reste geprüft"), 13f));
        foreach (var i in items)
        {
            var (mark, color, note) = i switch
            {
                { WasLeft: false } => ("✓", Ui.Accent, Txt.S("nothing left", "nichts übrig")),
                { Error: null } => ("✓", Ui.Accent, Txt.S("was left, removed now", "war übrig, jetzt entfernt")),
                _ => ("!", Ui.Danger, i.Error!),
            };
            col.Controls.Add(Ui.Text($"{mark}  {i.What}: {note}", 10f, color));
        }
        var failed = items.Count(i => i.Error != null);
        log.Controls.Add(Ui.Boxed(col));
        log.Controls.Add(Ui.Notice(UninstallText.Done(keptData, failed), warning: failed > 0));
    }

    private bool _uninstalled;

    private void CleanupOnly()
    {
        Header.Text = Txt.S("Clean up", "Aufräumen");
        var log = Ui.Column(640);
        ShowPage(Ui.Heading(Txt.S("Remove what GuardianGate left behind", "Reste von GuardianGate entfernen"), 20f),
             Ui.Text(Txt.S("Checks the service, Safe Mode entry, time zone right, DNS settings, browser policies, firewall rule, Start menu, Apps entry and PATH, and puts back whatever is still there. Your rules and used time are not touched.",
                           "Prüft Dienst, Eintrag für den abgesicherten Modus, Zeitzonen-Recht, DNS-Einstellungen, Browser-Richtlinien, Firewall-Regel, Startmenü, Apps-Eintrag und PATH und setzt zurück, was noch da ist. Regeln und genutzte Zeit bleiben unberührt."), 10.5f, Ui.Fg),
             log);
        var go = Ui.Button(Txt.S("Check and clean up", "Prüfen und aufräumen"), primary: true);
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        close.Click += (_, _) => Close();
        go.Click += async (_, _) =>
        {
            go.Enabled = false;
            log.Controls.Clear();
            Busy = true;
            try { ShowLeftovers(log, await Task.Run(SetupActions.CleanupLeftovers), keptData: true); }
            finally { Busy = false; }
            go.Enabled = true;
        };
        Buttons(go, close);
    }

    public UninstallForm(bool cleanupOnly = false) : base(Txt.S("Uninstall GuardianGate", "GuardianGate deinstallieren"))
    {
        ClientSize = new Size(720, 560);
        if (cleanupOnly) { CleanupOnly(); return; }
        Header.Text = Txt.S("Uninstall", "Deinstallieren");
        var keep = new Toggle
        {
            AutoSize = true, Checked = true, ForeColor = Ui.Fg, Font = Ui.Body(10.5f),
            Text = Txt.S("Keep the rules and used time, in case GuardianGate is installed again", "Regeln und genutzte Zeit behalten, falls GuardianGate wieder installiert wird"),
        };
        var log = Ui.Column(640);
        ShowPage(Ui.Heading(Txt.S("Remove GuardianGate from this PC?", "GuardianGate von diesem PC entfernen?"), 20f),
             Ui.Text(UninstallText.Intro(), 10.5f, Ui.Fg),
             keep, log);
        FormClosed += (_, _) => { if (_uninstalled) SetupActions.RemoveProgramFolderLater(); };
        var go = Ui.Button(Txt.S("Uninstall", "Deinstallieren"), primary: true);
        go.BackColor = Ui.Danger; go.ForeColor = Ui.OnDanger; go.FlatAppearance.BorderColor = Ui.Danger;
        var cancel = Ui.Button(Txt.S("Cancel", "Abbrechen"));
        cancel.Click += (_, _) => Close();
        go.Click += async (_, _) =>
        {
            go.Enabled = cancel.Enabled = keep.Enabled = false;
            var progress = new Progress<string>(line => log.Controls.Add(Ui.Text("✓  " + line, 10.5f, Ui.Fg)));
            Busy = true;
            try
            {
                var keptData = keep.Checked;
                var leftovers = await Task.Run(() => SetupActions.Uninstall(!keptData, progress));
                _uninstalled = true;
                ShowLeftovers(log, leftovers, keptData);
            }
            catch (Exception ex) { log.Controls.Add(Ui.Notice(Err(ex), warning: true)); }
            finally { Busy = false; }
            var close = Ui.Button(Txt.S("Close", "Schließen"), primary: true);
            close.Click += (_, _) => Close();
            Buttons(close);
        };
        Buttons(go, cancel);
    }
}

// The uninstall texts, so they can be checked against what the uninstall really does.
internal static class UninstallText
{
    public static string Intro() => Txt.S(
        "Your children's accounts stay as they are. Time limits, bedtime and website rules stop. GuardianGate also removes the web filter for the whole PC (DNS), the browser rules, the firewall rule for the home Wi-Fi link, the gg command in PATH and the Start menu entry. The Safe Mode and time zone settings go back to the Windows defaults.",
        "Die Konten deiner Kinder bleiben, wie sie sind. Zeitlimits, Schlafenszeit und Webseiten-Regeln enden. GuardianGate entfernt auch den Webfilter für den ganzen PC (DNS), die Browser-Regeln, die Firewall-Regel für die direkte WLAN-Verbindung, den Befehl gg im PATH und den Eintrag im Startmenü. Abgesicherter Modus und Zeitzone kommen auf die Windows-Standards zurück.");

    public static string Done(bool keptData, int failed, string? dataDir = null)
    {
        if (failed > 0)
            return Txt.S("Some things could not be removed. Restart the PC and run GuardianGate-Setup.exe --cleanup, or use the restore point.",
                         "Einiges konnte nicht entfernt werden. Starte den PC neu und führe GuardianGate-Setup.exe --cleanup aus, oder nutze den Wiederherstellungspunkt.");
        var dir = dataDir ?? ProtectedFolder.Dir;
        return keptData
            ? Txt.S($"GuardianGate is removed. The rules, used time and phone keys stay in {dir}, in case GuardianGate is installed again. The program folder goes a few seconds after this window closes.",
                    $"GuardianGate ist entfernt. Regeln, genutzte Zeit und Handy-Schlüssel bleiben in {dir}, falls GuardianGate wieder installiert wird. Der Programmordner verschwindet einige Sekunden, nachdem dieses Fenster geschlossen ist.")
            : Txt.S("GuardianGate is removed. Nothing is left on this PC once this window is closed.",
                    "GuardianGate ist entfernt. Sobald dieses Fenster geschlossen ist, ist auf diesem PC nichts mehr übrig.");
    }
}
