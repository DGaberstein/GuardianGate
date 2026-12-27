using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The WCAG contrast ratio of two colours (1 to 21): 3 is needed for edges of controls, 4.5 for text.
internal static class Contrast
{
    public static double Ratio(Color a, Color b)
    {
        static double Channel(int v) { var c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}

// The look of every GuardianGate screen is the website's (design/gg.css; DesignTokens carries its colours and
// sizes): near-black panels with a thin line, buttons that are small dot panels, titles and numbers drawn in dots,
// dotted dividing lines. Every control answers the pointer, a press and the keyboard. Nothing glows and nothing
// loops: what moves, moves once.
internal static class Anim
{
    public static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static Color Darker(Color c, float by) => Blend(c, Color.Black, by);
    public static bool IsLight(Color c) => c.GetBrightness() > 0.6f;
    public static Color Alpha(Color c, int a) => Color.FromArgb(Math.Clamp(a, 0, 255), c.R, c.G, c.B);

    // The purple that can be seen on a light panel: the accent a little darker.
    public static Color AccentOnLight => Darker(Ui.Accent, 0.12f);

    // The solid colour behind a control (see-through panels pass it up to their parent).
    public static Color Behind(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent) if (p.BackColor.A == 255) return p.BackColor;
        return Ui.Bg;
    }

    // Paints what is behind a control (the page's dot grid, a panel) into it, so rounded controls sit on it cleanly.
    // The two methods are the control's own protected InvokePaintBackground and InvokePaint.
    public static void PaintParent(Control c, Graphics g, Action<Control, PaintEventArgs> background, Action<Control, PaintEventArgs> paint)
    {
        var p = c.Parent;
        if (p == null) { g.Clear(Ui.Bg); return; }
        var state = g.Save();
        g.TranslateTransform(-c.Left, -c.Top);
        var pe = new PaintEventArgs(g, new Rectangle(c.Left, c.Top, c.Width, c.Height));
        background(p, pe);
        paint(p, pe);
        g.Restore(state);
    }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        radius = Math.Max(0.5f, Math.Min(radius, Math.Min(r.Width, r.Height) / 2f));
        var d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // ---------- parts of the look ----------

    // Drawing that falls on whole pixels: a plate from (0, 0) to its width and height fills exactly its pixels, and
    // a line one pixel wide just inside it is one pixel, not two faint ones.
    public static void Crisp(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half; }

    private static RectangleF Inner(RectangleF r, float by) => new(r.X + by, r.Y + by, r.Width - 2 * by, r.Height - 2 * by);

    // A rounded plate that fills its bounds, and a line of one pixel just inside them. Without a colour, or with a
    // clear one, that part is left out. Call Crisp first.
    public static void Plate(Graphics g, RectangleF bounds, float radius, Color? fill, Color? edge)
    {
        if (fill is Color f && f.A > 0) { using var path = Rounded(bounds, radius); using var b = new SolidBrush(f); g.FillPath(b, path); }
        if (edge is Color e && e.A > 0) { using var line = Rounded(Inner(bounds, 0.5f), radius - 0.5f); using var pen = new Pen(e); g.DrawPath(pen, line); }
    }

    // A panel (.panel): the surface with a thin line around it. `hover` (0 to 1) turns the line up, for a panel
    // that can be pressed.
    public static void Glass(Graphics g, RectangleF bounds, float radius, Color? fill = null, float hover = 0)
    {
        Crisp(g);
        Plate(g, bounds, radius, fill ?? Ui.Surface, Blend(Ui.Border, Ui.BorderStrong, hover));
    }

    // A panel that is a display (.panel.screen): the panel, and on it a field of purple dots every 9 px that comes
    // in from the middle towards the right edge. Drawn once for each size, then only copied: the controls on the
    // panel paint it behind themselves, so it must be cheap.
    private static readonly Dictionary<string, Bitmap> CardCache = new();
    private const int ScreenDotAlpha = 134; // rgba(160, 118, 255, .75) at opacity .7, from 0 to 255

    public static void Glow(Graphics g, RectangleF bounds, float radius, GlowTone tone)
    {
        int w = (int)Math.Ceiling(bounds.Width), h = (int)Math.Ceiling(bounds.Height);
        if (w < 4 || h < 4) return;
        var key = $"{w}x{h}|{radius}|{tone.Dots.ToArgb()}";
        if (!CardCache.TryGetValue(key, out var bmp))
        {
            if (CardCache.Count > 80) { foreach (var old in CardCache.Values) old.Dispose(); CardCache.Clear(); }
            bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var bg = Graphics.FromImage(bmp))
            {
                var all = new RectangleF(0, 0, w, h);
                Crisp(bg);
                Plate(bg, all, radius, Ui.Surface, null);
                if (!Ui.HighContrast)
                {
                    // The stylesheet lets the dots through a gradient at 100 degrees that is clear until 52 % of its
                    // way and would be solid at 135 %: nothing on the left half, the most at the lower right corner.
                    // A dot is a small cross of five pixels with fainter corners, as its gradient gives it there.
                    const int step = 9, first = 5;
                    float dx = MathF.Sin(100 * MathF.PI / 180), dy = -MathF.Cos(100 * MathF.PI / 180);
                    var length = Math.Abs(w * dx) + Math.Abs(h * dy);
                    using var clip = Rounded(all, radius);
                    bg.SetClip(clip);
                    bg.SmoothingMode = SmoothingMode.None;
                    for (var y = first; y < h; y += step)
                        for (var x = first; x < w; x += step)
                        {
                            var at = ((x + 0.5f - w / 2f) * dx + (y + 0.5f - h / 2f) * dy) / length + 0.5f;
                            var a = (int)(Math.Clamp((at - 0.52f) / (1.35f - 0.52f), 0f, 1f) * ScreenDotAlpha);
                            if (a < 3) continue;
                            using var dot = new SolidBrush(Alpha(tone.Dots, a));
                            bg.FillRectangle(dot, x - 1, y, 3, 1);
                            bg.FillRectangle(dot, x, y - 1, 1, 1);
                            bg.FillRectangle(dot, x, y + 1, 1, 1);
                            using var corner = new SolidBrush(Alpha(tone.Dots, a * 17 / 100));
                            foreach (var (cx, cy) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) }) bg.FillRectangle(corner, x + cx, y + cy, 1, 1);
                        }
                    bg.ResetClip();
                    Crisp(bg);
                }
                Plate(bg, all, radius, null, Ui.Border);
            }
            CardCache[key] = bmp;
        }
        g.DrawImageUnscaled(bmp, (int)Math.Floor(bounds.X), (int)Math.Floor(bounds.Y));
    }

    // One cell of a dot field, as the stylesheet draws a dot: a round gradient in the middle of the cell, at full
    // strength up to `solid` pixels from the middle and gone from `clear` on. In a cell of 6 px that is a square of
    // two by two pixels, with a faint rim when the gradient reaches further.
    public static Bitmap DotCell(int cell, Color colour, float solid, float clear)
    {
        var bmp = new Bitmap(cell, cell, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        for (var y = 0; y < cell; y++)
            for (var x = 0; x < cell; x++)
            {
                float dx = x + 0.5f - cell / 2f, dy = y + 0.5f - cell / 2f;
                var strength = Math.Clamp((clear - MathF.Sqrt(dx * dx + dy * dy)) / (clear - solid), 0f, 1f);
                bmp.SetPixel(x, y, Alpha(colour, (int)MathF.Round(colour.A * strength)));
            }
        return bmp;
    }

    // The bar of dots (.bar): at most 24 dots of 8 px, 3 px apart. The lit ones have the given colour, the others
    // are faint. Any part above nothing lights at least one dot.
    public const int BarDots = 24;
    private const int BarOffAlpha = 38; // rgba(255, 255, 255, .15)

    public static void DotBar(Graphics g, RectangleF r, float part, Color lit)
    {
        Crisp(g);
        var size = Math.Max(3f, Math.Min(r.Height, 8f));
        var step = size + 3f;
        var count = Math.Clamp((int)((r.Width + 3f) / step), 1, BarDots);
        var on = LitDots(part, count);
        using var bright = new SolidBrush(lit);
        using var dim = new SolidBrush(Ui.HighContrast ? SystemColors.GrayText : Alpha(Color.White, BarOffAlpha));
        var y = r.Y + (r.Height - size) / 2f;
        for (var i = 0; i < count; i++) g.FillEllipse(i < on ? bright : dim, r.X + i * step, y, size, size);
    }

    internal static int LitDots(float part, int count) => part <= 0 ? 0 : Math.Clamp((int)Math.Round(count * Math.Min(part, 1f)), 1, count);

    // The dividing line (--rule): a row of small square dots, two wide and four apart.
    private const int RuleAlpha = 77; // rgba(255, 255, 255, .3)

    public static void Rule(Graphics g, float x, float y, float width)
    {
        var smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.None;
        using var dot = new SolidBrush(Ui.White(RuleAlpha));
        for (var at = x; at < x + width; at += 6) g.FillRectangle(dot, at, y, Math.Min(2, x + width - at), 2);
        g.SmoothingMode = smoothing;
    }

    // A line of round dots, two pixels wide: the focus ring (the stylesheet's `outline: 2px dotted`) and the frame
    // of a note.
    public static Pen Dotted(Color color) => new(color, 2f) { DashStyle = DashStyle.Custom, DashPattern = new[] { 0.01f, 2f }, DashCap = DashCap.Round };

    // The focus ring of a control. The website draws it around the control; here it takes the place of the edge,
    // because a control cannot draw outside itself. On a light panel it is the darker purple. Call Crisp first.
    public static void FocusRing(Graphics g, RectangleF bounds, float radius, bool onLight = false)
    {
        using var path = Rounded(Inner(bounds, 1f), Math.Max(1f, radius - 1f));
        using var pen = Dotted(onLight ? AccentOnLight : Ui.AccentHi);
        g.DrawPath(pen, path);
    }

    // ---------- motion ----------
    // Nothing moves while pictures are taken, or when Windows animations are turned off (Settings, Accessibility,
    // Visual effects, Animation effects): then every change is shown at once and no timer is started for it.
    public static bool Motion => MotionWhen(Preview.Shooting, SystemInformation.UIEffectsEnabled, ClientAnimation());
    internal static bool MotionWhen(bool shooting, bool uiEffects, bool clientAnimation) => !shooting && uiEffects && clientAnimation;

    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint param, ref int value, uint change);

    // The Windows setting "Animation effects". When Windows cannot say, animations count as on.
    private static bool ClientAnimation()
    {
        try { var on = 1; return !SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, ref on, 0) || on != 0; }
        catch (Exception) { return true; }
    }

    // A value from 0 to 1 in a number of equal jumps (the stylesheet's steps(n, end)).
    internal static float Steps(float t, int steps) => t >= 1 ? 1f : MathF.Floor(Math.Max(0f, t) * steps) / steps;

    // Runs step(0..1) over the given time with an ease-out curve, on the UI thread, then done(). Without motion the
    // end is shown at once.
    public static void Run(Control owner, int ms, Action<float> step, Action? done = null) => Run(owner, ms, step, done, Motion);

    internal static void Run(Control owner, int ms, Action<float> step, Action? done, bool motion)
    {
        if (!motion || ms <= 0) { step(1f); done?.Invoke(); return; }
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        var start = Environment.TickCount64;
        timer.Tick += (_, _) =>
        {
            if (owner.IsDisposed || owner.Disposing) { timer.Stop(); timer.Dispose(); return; }
            var t = Math.Min(1f, (Environment.TickCount64 - start) / (float)ms);
            try
            {
                step(1 - (1 - t) * (1 - t) * (1 - t));
                if (t >= 1) { timer.Stop(); timer.Dispose(); done?.Invoke(); }
            }
            catch (ObjectDisposedException) { timer.Stop(); timer.Dispose(); } // the window closed meanwhile
        };
        timer.Start();
    }

    // ---------- display scaling ----------
    // Windows display scaling (125 %, 150 % ...). The program starts with HighDpiMode.DpiUnawareGdiScaled
    // (ApplicationHighDpiMode in the csproj, SetupUi.cs, ChildWindow.cs): Windows then reports 96 dpi to it, so this factor is always 1 and the code below
    // does nothing; Windows itself draws the finished window larger (GDI text stays sharp, dot headings and icons
    // are stretched). The scaling code is kept for a later switch to per-monitor scaling.
    public static readonly float Dpi = ReadDpi();
    private static float ReadDpi()
    {
        try { using var g = Graphics.FromHwnd(IntPtr.Zero); return Math.Max(1f, g.DpiX / 96f); } catch (Exception) { return 1f; }
    }
    public static int S(int v) => (int)Math.Round(v * Dpi);
    public static float S(float v) => v * Dpi;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> Scaled = new();

    // Scales a window's controls now and every control added later (pages, rows, cards), each one once.
    public static void ScaleTree(Control root)
    {
        if (Dpi <= 1.01f) return;
        Mark(root);
    }

    private static void Mark(Control c)
    {
        if (Scaled.TryGetValue(c, out _)) return;
        Scaled.Add(c, true);
        c.ControlAdded += (_, e) => Join(e.Control!);
        foreach (Control child in c.Controls) Mark(child);
    }

    private static void Join(Control c)
    {
        if (Scaled.TryGetValue(c, out _)) return; // already scaled (for example removed and added again)
        c.Scale(new SizeF(Dpi, Dpi));
        Mark(c);
    }

    // ---------- Windows' own parts ----------
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string app, string? id);

    // Dark scroll bars on a scrolling panel (Windows 10 1809 and later).
    public static void DarkScrollBars(Control c)
    {
        void Apply() { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch (Exception) { } }
        if (c.IsHandleCreated) Apply(); else c.HandleCreated += (_, _) => Apply();
    }

    // Windows' own title bar in dark, to match (Windows 10 2004 and later; older ones keep the light bar).
    public static void DarkTitleBar(Form f)
    {
        void Apply() { try { var on = 1; DwmSetWindowAttribute(f.Handle, 20, ref on, sizeof(int)); } catch (Exception) { } }
        if (f.IsHandleCreated) Apply(); else f.HandleCreated += (_, _) => Apply();
    }

    // Round corners and the look's thin line for a window without a frame, such as a menu (Windows 11; older
    // ones keep square corners).
    public static void RoundCorners(Control c)
    {
        void Apply()
        {
            try
            {
                var round = 2; DwmSetWindowAttribute(c.Handle, 33, ref round, sizeof(int));
                if (Ui.HighContrast) return;
                var line = Blend(Ui.Surface, Color.White, DesignTokens.Line2Alpha / 255f);
                var colour = line.R | line.G << 8 | line.B << 16; DwmSetWindowAttribute(c.Handle, 34, ref colour, sizeof(int));
            }
            catch (Exception) { }
        }
        if (c.IsHandleCreated) Apply(); else c.HandleCreated += (_, _) => Apply();
    }
}

// The colour of a display panel's dot field (Anim.Glow). There is one: the purple.
internal sealed record GlowTone(Color Dots)
{
    public static readonly GlowTone Violet = new(Ui.Accent);
}

// A value that runs from 0 to 1 while the pointer is on a control and back when it leaves, evenly, in the given
// time. Its timer runs only while the value changes; without motion (Anim.Motion) the value jumps.
internal sealed class Hover
{
    private readonly Control _owner;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private readonly int _ms;
    private float _target;
    private long _last;
    public float Value { get; private set; }

    public Hover(Control owner, int ms = DesignTokens.SpeedMs)
    {
        _owner = owner; _ms = Math.Max(1, ms);
        _timer.Tick += (_, _) => Step();
        owner.MouseEnter += (_, _) => To(1);
        owner.MouseLeave += (_, _) => To(0);
        owner.Disposed += (_, _) => _timer.Dispose();
    }

    public void To(float v)
    {
        _target = v;
        if (_owner.IsDisposed) return;
        if (!Anim.Motion) { _timer.Stop(); Value = v; _owner.Invalidate(); return; }
        if (Value == v) { _timer.Stop(); return; }
        if (!_timer.Enabled) { _last = Environment.TickCount64; _timer.Start(); }
    }

    private void Step()
    {
        var now = Environment.TickCount64;
        var by = (now - _last) / (float)_ms;
        _last = now;
        Value = _target > Value ? Math.Min(_target, Value + by) : Math.Max(_target, Value - by);
        if (Value == _target) _timer.Stop();
        if (!_owner.IsDisposed) _owner.Invalidate();
    }
}

// A button (design/gg.css, .btn): a small display panel. A field of unlit dots with none under the label, a thin
// edge, the label in plain bold letters. Pointing at it lights the dots from the left, a few columns at a time; a
// press or the keyboard lights all of them at once. Nothing lifts and nothing glows.
// BackColor is the panel: dark for most buttons, light (Ui.Fg) for the one main action, Ui.Danger for the one
// final removal.
internal sealed class RoundButton : Button
{
    // The dots: one every 6 px, the first cell 3 px in (the edge of 1 px and the stylesheet's 2 px). A button whose
    // width and height are a whole number of cells has the same room around its dots on every side.
    public const int Pitch = 6;
    private const int Inset = 3;
    // Their strengths are the stylesheet's, from 0 to 255.
    private const int DotAlpha = 31, DotOffAlpha = 13, LitAlpha = 158;            // .btn: --dot .12, disabled .05, --lit .62
    private const int DarkDotAlpha = 33, DarkDotOffAlpha = 20, DarkLitAlpha = 77; // on a light panel: --dot .13, disabled .08; the final removal's --lit .3
    // The lit dots of a dark panel are the stylesheet's rgba(176, 140, 255, .62): the accent, not quite half the
    // way to the lighter accent.
    private static readonly Color Lit = Anim.Alpha(Anim.Blend(Ui.Accent, Ui.AccentHi, 0.45f), LitAlpha);
    // On the light panel the stylesheet lights rgba(112, 66, 232, .6), a purple that is no token. The darker accent
    // at three quarters gives the same dot there.
    private static readonly Color LitOnLight = Anim.Alpha(Anim.AccentOnLight, 191);

    private readonly Hover _hover;
    private bool _pressed;
    public int Radius { get; set; } = DesignTokens.Radius;
    public bool AlignLeft { get; set; }
    public bool Quiet { get; set; }   // an entry of a menu, or a sign to press: no panel, no dots, no edge
    public bool Current { get; set; } // the open entry of a menu: the purple dot in front of it
    // A sign (drawn in the colour of the letters into a 20 by 20 box): centred when there is no text, else left of it.
    public Action<Graphics, RectangleF, Color>? Glyph { get; set; }

    public RoundButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        BackColor = Ui.Panel; ForeColor = Ui.Fg;
        _hover = new Hover(this, DesignTokens.SweepMs);
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _pressed = false; }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    // As wide as a whole number of dots.
    public override Size GetPreferredSize(Size proposed)
    {
        var size = base.GetPreferredSize(proposed);
        return Quiet ? size : new Size(Pitch * (int)Math.Ceiling(size.Width / (float)Pitch), size.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        Anim.Crisp(g);
        var light = Anim.IsLight(BackColor); // the main action, or the final removal
        var removal = light && BackColor.ToArgb() == Ui.Danger.ToArgb();
        var focus = Focused && ShowFocusCues;
        var pressed = _pressed && Enabled;
        var point = Math.Min(1f, _hover.Value * DesignTokens.SweepMs / DesignTokens.SpeedMs); // colours change at the look's one speed
        var radius = Math.Max(0, Radius);
        var bounds = new RectangleF(0, 0, Width, Height);

        Color panel, text, edge;
        if (Quiet)
        {
            panel = pressed ? Ui.Surface : Color.Transparent;
            text = !Enabled ? Anim.Blend(ForeColor, Anim.Behind(this), 0.5f) : pressed ? Ui.Dot : Anim.Blend(ForeColor, Ui.Fg, point);
            edge = Color.Transparent;
        }
        else if (!Enabled)
        {
            // .btn[disabled]: soft letters and the faintest line; .btn-main[disabled]: #c9c9ce with the letters #46464d
            panel = light ? Anim.Blend(Ui.BodyFg, Ui.Muted, 0.1f) : BackColor;
            text = light ? Anim.Blend(Ui.Edge, Ui.Panel, 0.45f) : Ui.Muted;
            edge = light ? panel : Ui.Border;
        }
        else
        {
            // a press turns the light panel to #dcdce2 (the red one to #e86172), and the edge takes the colour of the letters
            panel = !pressed || !light ? BackColor : removal ? Anim.Darker(BackColor, 0.09f) : Anim.Blend(Ui.Fg, Ui.BodyFg, 0.55f);
            text = ForeColor;
            edge = pressed ? text : light ? Anim.Blend(BackColor, Ui.Dot, point) : Anim.Blend(Ui.BorderHover, Ui.BorderStrong, point);
            if (Ui.HighContrast) edge = pressed || point > 0.5f ? SystemColors.Highlight : SystemColors.WindowText;
        }
        Anim.Plate(g, bounds, radius, panel, null);

        // where the sign and the words go
        var glyphBox = Glyph == null ? RectangleF.Empty
            : string.IsNullOrEmpty(Text) ? new RectangleF((Width - 20) / 2f, (Height - 20) / 2f, 20, 20)
            : new RectangleF(AlignLeft ? 18 : 14, (Height - 20) / 2f, 20, 20);
        var toLeft = AlignLeft || Glyph != null;
        var left = Glyph != null ? (int)glyphBox.Right + 12 : AlignLeft ? 16 : 0;
        var textBox = string.IsNullOrEmpty(Text) ? Rectangle.Empty : new Rectangle(left, 0, toLeft ? Width - left : Width, Height);

        if (!Quiet && !Ui.HighContrast)
        {
            var state = g.Save();
            using (var clip = Anim.Rounded(bounds, radius)) g.SetClip(clip, CombineMode.Intersect);
            var label = LabelArea(g, glyphBox, textBox, toLeft);
            if (!label.IsEmpty) g.ExcludeClip(label);
            var field = bounds;
            FillDots(g, light ? Anim.Alpha(Color.Black, Enabled ? DarkDotAlpha : DarkDotOffAlpha) : Anim.Alpha(Color.White, Enabled ? DotAlpha : DotOffAlpha), false, field);
            var lit = !Enabled ? 0f : pressed || focus ? 1f : Anim.Steps(_hover.Value, DesignTokens.SweepSteps);
            if (lit > 0)
            {
                if (lit < 1) field.Width = Inset + Pitch * MathF.Round((lit * Width - Inset) / Pitch); // ends between two dots
                FillDots(g, removal ? Anim.Alpha(Color.Black, DarkLitAlpha) : light ? LitOnLight : Lit, true, field);
            }
            g.Restore(state);
        }

        if (focus) Anim.FocusRing(g, bounds, radius, light && !Quiet);
        else Anim.Plate(g, bounds, radius, null, edge);

        if (Current) using (var lamp = new SolidBrush(Ui.Accent)) g.FillEllipse(lamp, string.IsNullOrEmpty(Text) ? 2 : 5, Height / 2f - 3, 6, 6);
        Glyph?.Invoke(g, glyphBox, text);
        if (!textBox.IsEmpty)
            TextRenderer.DrawText(g, Text, Font, textBox, text,
                (toLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    // Where the sign and the words are: no dot is drawn there (on the website the letters blot out the dots around
    // them). The area ends between two dots, so none is cut in half.
    private Rectangle LabelArea(Graphics g, RectangleF glyphBox, Rectangle textBox, bool toLeft)
    {
        var area = glyphBox.IsEmpty ? RectangleF.Empty : RectangleF.Inflate(glyphBox, 2, 2);
        if (!textBox.IsEmpty)
        {
            var width = Math.Min(TextRenderer.MeasureText(g, Text, Font).Width, textBox.Width);
            var half = Font.Height * 0.36f + 2;
            var words = new RectangleF(toLeft ? textBox.X : textBox.X + (textBox.Width - width) / 2f, Height / 2f - half, width, half * 2);
            area = area.IsEmpty ? words : RectangleF.Union(area, words);
        }
        if (area.IsEmpty) return Rectangle.Empty;
        static int Down(float v) => Inset + Pitch * (int)MathF.Floor((v - Inset) / Pitch);
        static int Up(float v) => Inset + Pitch * (int)MathF.Ceiling((v - Inset) / Pitch);
        return Rectangle.FromLTRB(Down(area.Left), Down(area.Top), Up(area.Right), Up(area.Bottom));
    }

    // The cells of the dot fields, one for every colour in use: unlit dots are the stylesheet's gradient from 1 px
    // to 1.5 px, lit ones from 1.15 px to 1.65 px.
    private static readonly Dictionary<(int Colour, bool Lit), Bitmap> Cells = new();

    private static void FillDots(Graphics g, Color colour, bool lit, RectangleF where)
    {
        if (!Cells.TryGetValue((colour.ToArgb(), lit), out var cell))
            Cells[(colour.ToArgb(), lit)] = cell = lit ? Anim.DotCell(Pitch, colour, 1.15f, 1.65f) : Anim.DotCell(Pitch, colour, 1f, 1.5f);
        using var brush = new TextureBrush(cell, WrapMode.Tile);
        brush.TranslateTransform(Inset, Inset);
        g.FillRectangle(brush, where);
    }
}

// The switch (design/gg.css, .sw): a track with a knob that slides. Off: a raised track with an edge that can be
// seen (3:1) and a soft knob. On: the light track with a dark knob. A CheckBox underneath.
internal sealed class Toggle : CheckBox
{
    private const int TrackWidth = 46, TrackHeight = 28, Knob = 20, Travel = 18, TextAt = TrackWidth + 13;
    private const TextFormatFlags Flags = TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.NoPrefix;
    private float _pos;
    private bool _pressed;
    private readonly Hover _hover;
    public int TextWidth { get; set; } = 520;
    public override bool AutoSize { get => false; set { } } // sized to its text by Fit()

    public Toggle()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand; Font = Ui.Body(10.5f); ForeColor = Ui.Fg; Margin = new Padding(0, 4, 0, 6); BackColor = Color.Transparent;
        _hover = new Hover(this);
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        var from = _pos; var to = Checked ? 1f : 0f;
        if (!IsHandleCreated) { _pos = to; return; }
        Anim.Run(this, DesignTokens.SpeedMs, t => { _pos = from + (to - from) * t; Invalidate(); });
    }

    protected override void OnCreateControl() { base.OnCreateControl(); _pos = Checked ? 1 : 0; Fit(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _pressed = false; }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    private void Fit()
    {
        var text = string.IsNullOrEmpty(Text) ? Size.Empty : TextRenderer.MeasureText(Text, Font, new Size(TextWidth, 0), Flags);
        Size = new Size(text.Width > 0 ? TextAt + text.Width : TrackWidth, Math.Max(TrackHeight, text.Height + 4));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        Anim.Crisp(g);
        var track = new RectangleF(0, (Height - TrackHeight) / 2, TrackWidth, TrackHeight);
        var fill = Anim.Blend(Ui.RaisedHi, Ui.Fg, _pos);
        // the off switch keeps an edge that can be seen; a press turns the edge white; the on switch is all light
        var edge = _pressed && Enabled ? Ui.Dot : Anim.Blend(Anim.Blend(Ui.Edge, Ui.EdgeHover, _hover.Value), Ui.Fg, _pos);
        var knob = Anim.Blend(Ui.Muted, Ui.Panel, _pos);
        if (!Enabled)
        {
            // a switch that cannot be used now is dimmed (button.sw[disabled]: opacity .45)
            var behind = Anim.Behind(this);
            fill = Anim.Blend(fill, behind, 0.55f); edge = Anim.Blend(edge, behind, 0.55f); knob = Anim.Blend(knob, behind, 0.55f);
        }
        var focus = Focused && ShowFocusCues;
        Anim.Plate(g, track, TrackHeight / 2f, fill, focus ? null : edge);
        if (focus) Anim.FocusRing(g, track, TrackHeight / 2f, _pos > 0.5f);
        var gap = (TrackHeight - Knob) / 2f;
        using (var k = new SolidBrush(knob)) g.FillEllipse(k, track.X + gap + Travel * _pos, track.Y + gap, Knob, Knob);
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, new Rectangle(TextAt, 0, Width - TextAt, Height), Enabled ? ForeColor : Ui.Muted, Flags);
    }
}

// One of several choices: a ring that can be seen (3:1) on the dark panel of a field; chosen, a light ring with a
// light dot inside. A RadioButton underneath.
internal sealed class Radio : RadioButton
{
    private readonly Hover _hover;

    public Radio()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand; Font = Ui.Body(10.5f); ForeColor = Ui.Fg; Margin = new Padding(0, 4, 18, 6); BackColor = Color.Transparent;
        _hover = new Hover(this);
    }
    public override bool AutoSize { get => false; set { } }

    protected override void OnCreateControl() { base.OnCreateControl(); Fit(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); }
    protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
    private void Fit()
    {
        if (string.IsNullOrEmpty(Text)) return;
        var t = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix);
        Size = new Size(t.Width + 36, Math.Max(26, t.Height + 4));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        Anim.Crisp(g);
        var y = (Height - 20) / 2;
        using (var fill = new SolidBrush(Ui.Panel)) g.FillEllipse(fill, 2, y, 20, 20);
        if (Focused && ShowFocusCues) { using var focus = Anim.Dotted(Ui.AccentHi); g.DrawEllipse(focus, 3, y + 1, 18, 18); }
        else { using var ring = new Pen(!Enabled ? Ui.BorderHover : Checked ? Ui.Fg : Anim.Blend(Ui.Edge, Ui.EdgeHover, _hover.Value), 1.5f); g.DrawEllipse(ring, 2.75f, y + 0.75f, 18.5f, 18.5f); }
        if (Checked) using (var dot = new SolidBrush(Enabled ? Ui.Fg : Ui.Muted)) g.FillEllipse(dot, 7, y + 5, 10, 10);
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, new Rectangle(32, 0, Width - 32, Height), Enabled ? ForeColor : Ui.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}

// A field that opens a list of choices (design/gg.css, .field): the dark panel of a button, an edge that can be
// seen (3:1), mono letters.
internal sealed class ChoiceBox : Control
{
    private readonly List<(string Text, int Value)> _items = new();
    private int _index = -1;
    private readonly Hover _hover;
    private bool _open;
    public event EventHandler? SelectedIndexChanged;

    public ChoiceBox(int width = 150)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(width, 40); Cursor = Cursors.Hand; TabStop = true; Font = Ui.Mono(10.5f, FontStyle.Regular); Margin = new Padding(0, 0, 8, 0);
        BackColor = Color.Transparent; ForeColor = Ui.Fg;
        _hover = new Hover(this);
        Click += (_, _) => Open();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Enter or Keys.Space or Keys.F4) Open();
            if (e.KeyCode == Keys.Down && _index < _items.Count - 1) SelectedIndex = _index + 1;
            if (e.KeyCode == Keys.Up && _index > 0) SelectedIndex = _index - 1;
        };
        GotFocus += (_, _) => Invalidate();
        LostFocus += (_, _) => Invalidate();
        EnabledChanged += (_, _) => Invalidate();
    }

    public void SetItems(IEnumerable<(string Text, int Value)> items) { _items.Clear(); _items.AddRange(items); Invalidate(); }
    public int Count => _items.Count;
    public int SelectedIndex
    {
        get => _index;
        set { if (value == _index || value < -1 || value >= _items.Count) return; _index = value; AccessibleName = SelectedText; Invalidate(); SelectedIndexChanged?.Invoke(this, EventArgs.Empty); }
    }
    public int SelectedValue => _index >= 0 ? _items[_index].Value : 0;
    public string SelectedText => _index >= 0 ? _items[_index].Text : "";
    public void SelectValue(int value) { var i = _items.FindIndex(x => x.Value == value); if (i < 0) i = _items.Select((x, n) => (Math.Abs(x.Value - value), n)).Min().n; SelectedIndex = i; }

    private void Open()
    {
        if (!Enabled || _items.Count == 0) return;
        var menu = new ContextMenuStrip { MaximumSize = new Size(0, 340), AutoClose = true };
        MenuLook.Apply(menu, Font);
        for (var i = 0; i < _items.Count; i++)
        {
            var n = i;
            // "&" is a letter of the name here, not the sign for a shortcut key
            var item = new ToolStripMenuItem(_items[i].Text.Replace("&", "&&")) { Checked = i == _index };
            item.Click += (_, _) => SelectedIndex = n;
            menu.Items.Add(item);
        }
        // as wide as the field, or as the longest line needs
        var width = Math.Max(Width - 2, menu.Items.Cast<ToolStripItem>().Max(x => x.GetPreferredSize(Size.Empty).Width));
        foreach (ToolStripItem item in menu.Items) { item.AutoSize = false; item.Size = new Size(width, 34); }
        menu.Opened += (_, _) => { if (_index >= 0 && _index < menu.Items.Count) menu.Items[_index].Select(); };
        menu.Closed += (_, _) => { _open = false; if (!IsDisposed) Invalidate(); BeginInvoke(menu.Dispose); };
        _open = true; Invalidate();
        menu.Show(this, new Point(0, Height + 4));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        Anim.Crisp(g);
        var h = _open ? 1 : _hover.Value;
        var bounds = new RectangleF(0, 0, Width, Height);
        var focus = Focused && ShowFocusCues;
        // a field that cannot be used now has soft letters and a faint edge (.field[disabled])
        Anim.Plate(g, bounds, DesignTokens.Radius, Ui.Panel, focus ? null : Enabled ? Anim.Blend(Ui.Edge, Ui.EdgeHover, h) : Ui.BorderHover);
        if (focus) Anim.FocusRing(g, bounds, DesignTokens.Radius);
        TextRenderer.DrawText(g, SelectedText, Font, new Rectangle(13, 0, Width - 37, Height), Enabled ? Ui.Fg : Ui.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        using var chevron = new Pen(Enabled ? Anim.Blend(Ui.Muted, Ui.Fg, h) : Ui.Edge, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float cx = Width - 19, cy = Height / 2f;
        if (_open) g.DrawLines(chevron, new[] { new PointF(cx - 5, cy + 2), new PointF(cx, cy - 3), new PointF(cx + 5, cy + 2) });
        else g.DrawLines(chevron, new[] { new PointF(cx - 5, cy - 2), new PointF(cx, cy + 3), new PointF(cx + 5, cy - 2) });
    }
}

// The look of every menu (the list of a choice box, the menus of the two icons beside the clock): a dark panel
// with a thin line. The line under the pointer is raised; the chosen one has the purple dot of an open tab.
internal sealed class MenuLook : ToolStripProfessionalRenderer
{
    private MenuLook() : base(new Colors()) { RoundedEdges = false; }

    // Gives a menu this look: the body font (the list of a choice box brings its own), and lines high enough to hit.
    public static void Apply(ToolStripDropDownMenu menu, Font? font = null)
    {
        menu.Renderer = new MenuLook();
        menu.BackColor = Ui.Surface; menu.ForeColor = Ui.Fg;
        menu.Font = font ?? Ui.Body(10f);
        foreach (ToolStripItem item in menu.Items) Pad(item);
        menu.ItemAdded += (_, e) => Pad(e.Item);
        Anim.RoundCorners(menu);
    }

    private static void Pad(ToolStripItem? item) { if (item is ToolStripMenuItem) item.Padding = new Padding(0, 5, 8, 5); }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (!e.Item.Enabled)
        {
            // A line that only tells something (the state in a tray menu) has soft letters. Windows' own grey for a
            // line that cannot be chosen is too faint to read on the dark panel.
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, Ui.Muted, e.TextFormat);
            return;
        }
        e.TextColor = e.Item.Selected || e.Item is ToolStripMenuItem { Checked: true } ? Ui.Fg : Ui.BodyFg;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        Anim.Crisp(e.Graphics);
        var r = e.ImageRectangle;
        using var lamp = new SolidBrush(Ui.Accent);
        e.Graphics.FillEllipse(lamp, r.X + (r.Width - 6) / 2, r.Y + (r.Height - 6) / 2, 6, 6);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        Anim.Crisp(e.Graphics);
        Anim.Plate(e.Graphics, new RectangleF(3, 1, e.Item.Width - 6, e.Item.Height - 2), 6, Ui.RaisedHi, null);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) => Anim.Rule(e.Graphics, 10, e.Item.Height / 2 - 1, e.Item.Width - 20);

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Ui.Muted; base.OnRenderArrow(e); }

    private sealed class Colors : ProfessionalColorTable
    {
        public Colors() { UseSystemColors = false; }
        public override Color ToolStripDropDownBackground => Ui.Surface;
        public override Color MenuItemSelected => Ui.RaisedHi;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuBorder => Ui.BorderHover;
        public override Color ImageMarginGradientBegin => ToolStripDropDownBackground;
        public override Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
        public override Color ImageMarginGradientEnd => ToolStripDropDownBackground;
    }
}

// A text box inside the website's field (design/gg.css, .field): the dark panel of a button, an edge that can be
// seen (3:1), mono letters. Pointing at it turns the edge up; while it is typed in, its edge is the focus ring.
internal sealed class Field : Panel
{
    public TextBox Box { get; }
    private bool _focused;
    private readonly Hover _hover;

    public Field(int width, bool multiline = false, int height = 40)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(width, multiline ? height : 40); Margin = new Padding(0, 0, 0, 8); Padding = new Padding(13, 11, 12, multiline ? 6 : 4);
        Box = new TextBox
        {
            BorderStyle = BorderStyle.None, Font = Ui.Mono(10.5f, FontStyle.Regular), Dock = DockStyle.Fill, Multiline = multiline, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
            BackColor = Ui.Panel, ForeColor = Ui.Fg,
        };
        Box.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        Box.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        Controls.Add(Box);
        if (multiline) Anim.DarkScrollBars(Box);
        BackColor = Ui.Panel;
        _hover = new Hover(this);
        Box.MouseEnter += (_, _) => _hover.To(1);
        Box.MouseLeave += (_, _) => _hover.To(0);
        Cursor = Cursors.IBeam;
        Click += (_, _) => Box.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        Anim.Crisp(g);
        var bounds = new RectangleF(0, 0, Width, Height);
        Anim.Plate(g, bounds, DesignTokens.Radius, BackColor, _focused ? null : Enabled ? Anim.Blend(Ui.Edge, Ui.EdgeHover, _hover.Value) : Ui.BorderHover);
        if (_focused) Anim.FocusRing(g, bounds, DesignTokens.Radius);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { } // all painted in OnPaint
}

// A panel (design/gg.css, .panel): the surface with a thin line. With a tone it is a display (.panel.screen), with
// the dot field of Anim.Glow.
internal class CardPanel : Panel
{
    public GlowTone? Tone { get; set; }
    public int Radius { get; set; } = DesignTokens.RadiusLarge;

    public CardPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e); // what is behind (the page)
        var bounds = new RectangleF(0, 0, Width, Height);
        if (Tone != null) Anim.Glow(e.Graphics, bounds, Radius, Tone);
        else Anim.Glass(e.Graphics, bounds, Radius);
    }

    protected override void OnPaint(PaintEventArgs e) { }
}

// A row of a list (see Ui.ListRow): text on the left, a status or a button on the right, and under it the dotted
// dividing line.
internal sealed class ListRowPanel : Panel
{
    public Control? Lead, Side;
    public bool LastRow { get; set; }

    public ListRowPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; Margin = Padding.Empty; Height = 50;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Lead == null || Side == null) return;
        var inner = Math.Max(Lead.PreferredSize.Height, Side.PreferredSize.Height);
        var h = inner + 26;
        if (Height != h) Height = h;
        Lead.Location = new Point(0, (h - 2 - Lead.PreferredSize.Height) / 2);
        Side.Location = new Point(Width - Side.PreferredSize.Width, (h - 2 - Side.PreferredSize.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!LastRow) Anim.Rule(e.Graphics, 0, Height - 2, Width);
    }
}

// The dotted dividing line on its own, between blocks that are no list rows.
internal sealed class RuleLine : Control
{
    public RuleLine(int width)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent; Size = new Size(width, 2); Margin = Padding.Empty;
    }

    protected override void OnPaint(PaintEventArgs e) => Anim.Rule(e.Graphics, 0, 0, Width);
}

// A status (design/gg.css, .state): a small raised plate with a thin edge and, in front of the words, a lamp. The
// lamp is the only place for green, orange and red. Without a lamp it is a plain plate ("Protected by your family").
internal sealed class PillLabel : Label
{
    public const int LampRoom = 17; // the lamp of 8 px and the gap after it: left padding to add for a status
    public Color Fill { get; set; } = Ui.Raised;
    public Color? Lamp { get; set; }

    public PillLabel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.Crisp(g);
        Anim.Plate(g, new RectangleF(0, 0, Width, Height), DesignTokens.Radius, Fill, Ui.BorderHover);
        if (Lamp is Color lamp) using (var b = new SolidBrush(lamp)) g.FillEllipse(b, Padding.Left - LampRoom, (Height - 8) / 2, 8, 8);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Padding.Left, 0, Width - Padding.Horizontal, Height), ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}

// A note set apart from the page by a frame of dots, with a lamp in front: purple for information, orange for a
// warning.
internal sealed class NoticeLabel : Label
{
    public Color Tint { get; set; } = Ui.Accent;

    // Wrap inside the padding, so a long message gets its second line.
    public override Size GetPreferredSize(Size proposed)
    {
        var max = MaximumSize.Width > 0 ? MaximumSize.Width : proposed.Width > 0 ? proposed.Width : 600;
        var inner = Math.Max(60, max - Padding.Horizontal);
        var s = TextRenderer.MeasureText(Text, Font, new Size(inner, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        return new Size(Math.Min(max, s.Width + Padding.Horizontal + 2), s.Height + Padding.Vertical);
    }

    public NoticeLabel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.Crisp(g);
        using (var path = Anim.Rounded(new RectangleF(1, 1, Width - 2, Height - 2), DesignTokens.RadiusLarge - 1))
        using (var frame = Anim.Dotted(Ui.BorderHover)) g.DrawPath(frame, path);
        using (var lamp = new SolidBrush(Tint)) g.FillEllipse(lamp, Padding.Left - 20, Padding.Top + Font.Height / 2 - 4, 8, 8);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Padding.Left, Padding.Top, Width - Padding.Horizontal, Height - Padding.Vertical), ForeColor,
            TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }
}

// Big numbers drawn as dots, like the phone app's "29°" and "7h42m": digits, ":", "h", "m", "+", "-" and "%".
internal sealed class DotText : Control
{
    public static readonly Dictionary<char, string[]> Glyphs = new()
    {
        ['0'] = new[] { " ### ", "#   #", "#  ##", "# # #", "##  #", "#   #", " ### " },
        ['1'] = new[] { "  #  ", " ##  ", "  #  ", "  #  ", "  #  ", "  #  ", " ### " },
        ['2'] = new[] { " ### ", "#   #", "    #", "   # ", "  #  ", " #   ", "#####" },
        ['3'] = new[] { "#####", "   # ", "  #  ", "   # ", "    #", "#   #", " ### " },
        ['4'] = new[] { "   # ", "  ## ", " # # ", "#  # ", "#####", "   # ", "   # " },
        ['5'] = new[] { "#####", "#    ", "#### ", "    #", "    #", "#   #", " ### " },
        ['6'] = new[] { "  ## ", " #   ", "#    ", "#### ", "#   #", "#   #", " ### " },
        ['7'] = new[] { "#####", "    #", "   # ", "  #  ", " #   ", " #   ", " #   " },
        ['8'] = new[] { " ### ", "#   #", "#   #", " ### ", "#   #", "#   #", " ### " },
        ['9'] = new[] { " ### ", "#   #", "#   #", " ####", "    #", "   # ", " ##  " },
        [':'] = new[] { " ", " ", "#", " ", "#", " ", " " },
        ['h'] = new[] { "    ", "#   ", "#   ", "### ", "#  #", "#  #", "#  #" },
        ['m'] = new[] { "     ", "     ", "     ", "#### ", "# # #", "# # #", "# # #" },
        ['+'] = new[] { "     ", "  #  ", "  #  ", "#####", "  #  ", "  #  ", "     " },
        ['-'] = new[] { "     ", "     ", "     ", "#####", "     ", "     ", "     " },
        ['%'] = new[] { "##   ", "##  #", "   # ", "  #  ", " #   ", "#  ##", "   ##" },
        [' '] = new[] { "  ", "  ", "  ", "  ", "  ", "  ", "  " },
        ['A'] = new[] { " ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #" },
        ['B'] = new[] { "#### ", "#   #", "#   #", "#### ", "#   #", "#   #", "#### " },
        ['C'] = new[] { " ### ", "#   #", "#    ", "#    ", "#    ", "#   #", " ### " },
        ['D'] = new[] { "#### ", "#   #", "#   #", "#   #", "#   #", "#   #", "#### " },
        ['E'] = new[] { "#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####" },
        ['F'] = new[] { "#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#    " },
        ['G'] = new[] { " ### ", "#   #", "#    ", "# ###", "#   #", "#   #", " ####" },
        ['H'] = new[] { "#   #", "#   #", "#   #", "#####", "#   #", "#   #", "#   #" },
        ['I'] = new[] { "###", " # ", " # ", " # ", " # ", " # ", "###" },
        ['J'] = new[] { "  ###", "   # ", "   # ", "   # ", "   # ", "#  # ", " ##  " },
        ['K'] = new[] { "#   #", "#  # ", "# #  ", "##   ", "# #  ", "#  # ", "#   #" },
        ['L'] = new[] { "#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####" },
        ['M'] = new[] { "#   #", "## ##", "# # #", "# # #", "#   #", "#   #", "#   #" },
        ['N'] = new[] { "#   #", "#   #", "##  #", "# # #", "#  ##", "#   #", "#   #" },
        ['O'] = new[] { " ### ", "#   #", "#   #", "#   #", "#   #", "#   #", " ### " },
        ['P'] = new[] { "#### ", "#   #", "#   #", "#### ", "#    ", "#    ", "#    " },
        ['Q'] = new[] { " ### ", "#   #", "#   #", "#   #", "# # #", "#  # ", " ## #" },
        ['R'] = new[] { "#### ", "#   #", "#   #", "#### ", "# #  ", "#  # ", "#   #" },
        ['S'] = new[] { " ####", "#    ", "#    ", " ### ", "    #", "    #", "#### " },
        ['T'] = new[] { "#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  " },
        ['U'] = new[] { "#   #", "#   #", "#   #", "#   #", "#   #", "#   #", " ### " },
        ['V'] = new[] { "#   #", "#   #", "#   #", "#   #", "#   #", " # # ", "  #  " },
        ['W'] = new[] { "#   #", "#   #", "#   #", "# # #", "# # #", "# # #", " # # " },
        ['X'] = new[] { "#   #", "#   #", " # # ", "  #  ", " # # ", "#   #", "#   #" },
        ['Y'] = new[] { "#   #", "#   #", " # # ", "  #  ", "  #  ", "  #  ", "  #  " },
        ['Z'] = new[] { "#####", "    #", "   # ", "  #  ", " #   ", "#    ", "#####" },
        ['Ä'] = new[] { " # # ", "     ", " ### ", "#   #", "#####", "#   #", "#   #" },
        ['Ö'] = new[] { " # # ", "     ", " ### ", "#   #", "#   #", "#   #", " ### " },
        ['Ü'] = new[] { " # # ", "     ", "#   #", "#   #", "#   #", "#   #", " ### " },
        ['.'] = new[] { " ", " ", " ", " ", " ", " ", "#" },
        [','] = new[] { "  ", "  ", "  ", "  ", " #", " #", "# " },
        ['?'] = new[] { " ### ", "#   #", "    #", "   # ", "  #  ", "     ", "  #  " },
        ['!'] = new[] { "#", "#", "#", "#", "#", " ", "#" },
        ['\''] = new[] { "#", "#", " ", " ", " ", " ", " " },
        ['('] = new[] { " #", "# ", "# ", "# ", "# ", "# ", " #" },
        [')'] = new[] { "# ", " #", " #", " #", " #", " #", "# " },
        ['/'] = new[] { "    #", "    #", "   # ", "  #  ", " #   ", "#    ", "#    " },
        ['&'] = new[] { " ##  ", "#  # ", "# #  ", " #   ", "# # #", "#  # ", " ## #" },
        ['·'] = new[] { " ", " ", " ", "#", " ", " ", " " },
        ['–'] = new[] { "     ", "     ", "     ", "#####", "     ", "     ", "     " },
    };

    private float _dot = 6f;
    public float Dot { get => _dot; set { _dot = value * Anim.Dpi; Fit(); } }
    public Color DotColor { get; set; } = Ui.Dot;

    public DotText()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; Margin = new Padding(0, 4, 0, 8);
    }

    private float Cell => _dot * 1.55f;
    private IEnumerable<string[]> Shapes => (Text ?? "").Select(c => Glyphs.TryGetValue(c, out var s) ? s : Glyphs[' ']);

    private void Fit()
    {
        if (!DotFont.CanDraw(Text))
        {
            using var f = DotFont.Fallback(_dot);
            var size = TextRenderer.MeasureText(Text ?? "", f, Size.Empty, TextFormatFlags.NoPrefix);
            Size = new Size(size.Width + 4, Math.Max(size.Height, (int)Math.Ceiling(7 * Cell + 4)));
            AccessibleName = Text;
            return;
        }
        var cols = Shapes.Sum(s => s[0].Length + 1) - 1;
        Size = new Size((int)Math.Ceiling(Math.Max(1, cols) * Cell + 4), (int)Math.Ceiling(7 * Cell + 4));
        AccessibleName = Text;
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); Invalidate(); }

    // centred when the control is wider than the text (a countdown keeps one width while the digits change)
    protected override void OnPaint(PaintEventArgs e)
    {
        if (!DotFont.CanDraw(Text))
        {
            using var f = DotFont.Fallback(_dot);
            TextRenderer.DrawText(e.Graphics, Text ?? "", f, ClientRectangle, DotColor, TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        Draw(e.Graphics, Text ?? "", _dot, Math.Max(2, (Width - Measure(Text ?? "", _dot).Width) / 2f), 2, DotColor);
    }

    // Draws text as dots at (x, y), the top left corner; Measure gives the size it takes. Plain dots, as the website
    // draws them: nothing glows around them.
    public static void Draw(Graphics g, string text, float dot, float x, float y, Color color)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var cell = dot * 1.55f;
        using var lit = new SolidBrush(color);
        foreach (var s in text.Select(c => Glyphs.TryGetValue(c, out var shape) ? shape : Glyphs[' ']))
        {
            for (var row = 0; row < 7; row++)
                for (var col = 0; col < s[row].Length; col++)
                {
                    if (s[row][col] != '#') continue;
                    var cx = x + col * cell + cell / 2f;
                    var cy = y + row * cell + cell / 2f;
                    g.FillEllipse(lit, cx - dot / 2f, cy - dot / 2f, dot, dot);
                }
            x += (s[0].Length + 1) * cell;
        }
    }

    public static SizeF Measure(string text, float dot)
    {
        var cols = text.Select(c => Glyphs.TryGetValue(c, out var s) ? s : Glyphs[' ']).Sum(s => s[0].Length + 1) - 1;
        return new SizeF(Math.Max(1, cols) * dot * 1.55f, 7 * dot * 1.55f);
    }
    // "1 h 35 min" as dots: "1h35m"; under an hour "25m".
    public static string Duration(int minutes) => minutes >= 60 ? $"{minutes / 60}h{minutes % 60:00}m" : $"{minutes}m";
}

// The dotted shield on whatever is behind it: the program's mark on its tile, or (Plain) the website's shield,
// which is only its white dots (.shield).
internal sealed class LogoBox : Control
{
    public bool Plain { get; set; }

    public LogoBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!Plain) { Logo.Draw(e.Graphics, new RectangleF(0, 0, Width, Height)); return; }
        // the shield fills the control: its dots from the first column and row that have one to the last
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var dots = Logo.Dots(Math.Min(Width, Height) <= 72 ? 13 : 17).ToList();
        int left = dots.Min(d => d.Col), top = dots.Min(d => d.Row);
        int columns = dots.Max(d => d.Col) - left + 1, rows = dots.Max(d => d.Row) - top + 1;
        var cell = Math.Min(Width / (float)columns, Height / (float)rows);
        var dot = cell * 0.7f;
        float x = (Width - columns * cell) / 2f, y = (Height - rows * cell) / 2f;
        using var lit = new SolidBrush(Ui.Dot);
        foreach (var (col, row) in dots)
            g.FillEllipse(lit, x + (col - left + 0.5f) * cell - dot / 2f, y + (row - top + 0.5f) * cell - dot / 2f, dot, dot);
    }
}

// A panel to press (design/gg.css, .panel): a title, one line of help and an arrow drawn in dots. Pointing at it
// turns its line up and lights the arrow; a press raises it.
internal sealed class ClickCard : Control
{
    private readonly Hover _hover;
    private bool _pressed;
    private readonly string _title, _hint;

    public ClickCard(string title, string hint, Action open)
    {
        _title = title; _hint = hint;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(680, 72); Cursor = Cursors.Hand; Margin = new Padding(0, 0, 0, 10); TabStop = true; BackColor = Color.Transparent;
        AccessibleName = title; AccessibleDescription = hint; AccessibleRole = AccessibleRole.PushButton;
        _hover = new Hover(this);
        Click += (_, _) => open();
        KeyDown += (_, e) => { if (e.KeyCode is Keys.Enter or Keys.Space) open(); };
        MouseDown += (_, _) => { _pressed = true; Invalidate(); };
        MouseUp += (_, _) => { _pressed = false; Invalidate(); };
        GotFocus += (_, _) => Invalidate();
        LostFocus += (_, _) => Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        var h = _hover.Value;
        var bounds = new RectangleF(0, 0, Width, Height);
        var focus = Focused && ShowFocusCues;
        Anim.Glass(g, bounds, DesignTokens.RadiusLarge, _pressed ? Ui.Raised : null, h);
        if (focus) Anim.FocusRing(g, bounds, DesignTokens.RadiusLarge);
        else if (_pressed) Anim.Plate(g, bounds, DesignTokens.RadiusLarge, null, Ui.Fg);
        using var titleFont = Ui.Body(11f, FontStyle.Bold);
        using var hintFont = Ui.Body(9.5f);
        TextRenderer.DrawText(g, _title, titleFont, new Rectangle(20, 14, Width - 84, 24), Ui.Fg, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _hint, hintFont, new Rectangle(20, 38, Width - 84, 22), Ui.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        Icons.Right(g, new RectangleF(Width - 42, (Height - 20) / 2, 20, 20), Anim.Blend(Ui.Muted, Ui.AccentHi, _pressed ? 1 : h));
    }
}

// The short message after an action ("Saved"; design/gg.css, .ph-toast): a light plate with dark bold words that
// rises into place once and goes after a moment. An error has a red lamp in front of the words.
internal sealed class Toast : Control
{
    private string _text = "";
    private float _alpha;
    private bool _error;
    private int _version;

    public Toast()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; Visible = false;
    }

    public void Say(Form host, string text, bool error = false)
    {
        _text = text;
        _error = error;
        using var font = Ui.Body(10.5f, FontStyle.Bold);
        var size = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPrefix);
        Size = new Size(Math.Min(size.Width + 28 + (error ? 18 : 0), host.ClientSize.Width - 60), size.Height + 22);
        var finalTop = host.ClientSize.Height - Height - 90;
        Left = (host.ClientSize.Width - Width) / 2;
        Top = finalTop + 10;
        Visible = true;
        BringToFront();
        var version = ++_version;
        Anim.Run(this, 350, t => { Top = (int)(finalTop + 10 * (1 - t)); _alpha = t; Invalidate(); }, () =>
        {
            var wait = new System.Windows.Forms.Timer { Interval = 2600 };
            wait.Tick += (_, _) =>
            {
                wait.Stop(); wait.Dispose();
                if (version != _version || IsDisposed) return;
                Anim.Run(this, 260, t => { _alpha = 1 - t; Invalidate(); }, () => { if (version == _version && !IsDisposed) Visible = false; });
            };
            wait.Start();
        });
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        Anim.Crisp(g);
        var shown = (int)(255 * _alpha);
        Anim.Plate(g, new RectangleF(0, 0, Width, Height), DesignTokens.Radius, Anim.Alpha(Ui.Fg, shown), null);
        var left = 14;
        if (_error)
        {
            using var lamp = new SolidBrush(Anim.Alpha(Ui.Danger, shown));
            g.FillEllipse(lamp, left, (Height - 8) / 2, 8, 8);
            left += 18;
        }
        using var font = Ui.Body(10.5f, FontStyle.Bold);
        // the words come in with the plate: from its colour to the dark of the letters
        TextRenderer.DrawText(g, _text, font, new Rectangle(left, 0, Width - left - 14, Height), Anim.Blend(Ui.Fg, Ui.Panel, _alpha),
            (_error ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

// Dot icons (in the spirit of "Doticons"): each one a 9 by 9 grid of dots, drawn in a 20 by 20 box.
internal static class Icons
{
    private static void Dots(Graphics g, RectangleF r, Color c, params string[] rows)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var cell = r.Width / rows.Length;
        var size = cell * 0.78f;
        using var b = new SolidBrush(c);
        for (var y = 0; y < rows.Length; y++)
            for (var x = 0; x < rows[y].Length; x++)
                if (rows[y][x] == '#') g.FillEllipse(b, r.X + x * cell + (cell - size) / 2, r.Y + y * cell + (cell - size) / 2, size, size);
    }

    public static void Children(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "         ", " ##   ## ", "#  # #  #", " ##   ## ", "         ", " ##   ## ", "#  # #  #", "#  # #  #", "         ");
    public static void Activity(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "       # ", "       # ", "   #   # ", "   #   # ", "   # # # ", " # # # # ", " # # # # ", " # # # # ", "         ");
    public static void Phones(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "  #####  ", "  #   #  ", "  #   #  ", "  #   #  ", "  #   #  ", "  #   #  ", "  # # #  ", "  #####  ", "         ");
    public static void Protection(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "   ###   ", " ##   ## ", " #     # ", " #   # # ", " # # #  #".Substring(0, 9), " #  #  # ", "  #   #  ", "   # #   ", "    #    ");
    public static void Menu(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "         ", " ####### ", "         ", "         ", " ####### ", "         ", "         ", " ####### ", "         ");
    public static void Fold(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "         ", "    #  # ", "   #   # ", "  #    # ", " #     # ", "  #    # ", "   #   # ", "    #  # ", "         ");
    public static void Back(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "       ", "  #    ", " #     ", "#######", " #     ", "  #    ", "       ");
    // the website's sign for "on to this" (its dots.js, ICONS.right)
    public static void Right(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "         ", "     #   ", "      #  ", "       # ", "#########", "       # ", "      #  ", "     #   ", "         ");
    public static void Minimise(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "       ", "       ", "       ", " ##### ", "       ", "       ", "       ");
    public static void Maximise(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "       ", " ##### ", " #   # ", " #   # ", " #   # ", " ##### ", "       ");
    public static void Close(Graphics g, RectangleF r, Color c) => Dots(g, r, c,
        "       ", " #   # ", "  # #  ", "   #   ", "  # #  ", " #   # ", "       ");
}
// Whether the dot font has every letter of a text (A to Z, digits, Ä Ö Ü and a few signs). A name like "Zoé",
// or one in another script is drawn in the normal bold font instead, so no letter goes missing.
internal static class DotFont
{
    public static string Upper(string s) => s.ToUpper(System.Globalization.CultureInfo.CurrentCulture).Replace("ß", "SS").Replace("ẞ", "SS");

    public static bool CanDraw(string? text) =>
        Upper(text ?? "").All(c => char.IsWhiteSpace(c) || DotText.Glyphs.ContainsKey(c) || c is '"' or '“' or '”' or '„');

    // The normal bold font about as tall as dots of this size.
    public static Font Fallback(float dot) => new(Ui.Family, Math.Max(8f, 7 * dot * 1.55f * 0.8f), FontStyle.Bold, GraphicsUnit.Pixel);
}

// A title written in dots (the dot-matrix headings). In capitals; wraps at word ends to MaximumSize.
// Text the dot font cannot draw (DotFont.CanDraw) is written in the normal bold font, as typed.
internal sealed class DotLabel : Label
{
    private float _dot = 3f;
    public float Dot { get => _dot; set { _dot = value * Anim.Dpi; Rewrap(); } }

    public DotLabel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; AutoSize = false; UseMnemonic = false;
    }

    private bool Plain => !DotFont.CanDraw(Text);
    private const TextFormatFlags PlainFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left;

    private string Upper => Clean(Text ?? "");

    private static string Clean(string s)
    {
        var u = DotFont.Upper(s);
        return new string(u.Select(c => DotText.Glyphs.ContainsKey(c) ? c : c is '"' or '“' or '”' or '„' ? '\'' : ' ').ToArray());
    }

    private List<string> Lines()
    {
        var max = MaximumSize.Width > 0 ? MaximumSize.Width : int.MaxValue;
        var lines = new List<string>();
        var line = "";
        foreach (var word in Upper.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var test = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && DotText.Measure(test, _dot).Width > max) { lines.Add(line); line = word; }
            else line = test;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    private float LineHeight => 7 * _dot * 1.55f * 1.42f; // a line of dots and the website's gap under it (.dots: .42 of the height)

    private void Rewrap()
    {
        if (Plain)
        {
            using var f = DotFont.Fallback(_dot);
            var max = MaximumSize.Width > 0 ? MaximumSize.Width : int.MaxValue;
            var size = TextRenderer.MeasureText(Text ?? "", f, new Size(max, int.MaxValue), PlainFlags);
            Size = new Size(Math.Min(max, size.Width + 4), size.Height + 2);
            AccessibleName = Text;
            Invalidate();
            return;
        }
        var lines = Lines();
        var w = lines.Count == 0 ? 1 : lines.Max(l => DotText.Measure(l, _dot).Width);
        Size = new Size((int)Math.Ceiling(w + 4), (int)Math.Ceiling(Math.Max(1, lines.Count) * LineHeight));
        AccessibleName = Text;
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposed) { Rewrap(); return Size; }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Rewrap(); }
    protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); Rewrap(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Plain)
        {
            using var f = DotFont.Fallback(_dot);
            var flags = PlainFlags | (TextAlign is ContentAlignment.MiddleCenter or ContentAlignment.TopCenter ? TextFormatFlags.HorizontalCenter : 0);
            TextRenderer.DrawText(e.Graphics, Text ?? "", f, new Rectangle(1, 1, Width - 2, Height - 1), ForeColor, flags);
            return;
        }
        var lines = Lines();
        var y = 1f;
        foreach (var l in lines)
        {
            var w = DotText.Measure(l, _dot).Width;
            var x = TextAlign is ContentAlignment.MiddleCenter or ContentAlignment.TopCenter ? (Width - w) / 2f : 1f;
            DotText.Draw(e.Graphics, l, _dot, x, y, ForeColor);
            y += LineHeight;
        }
    }
}