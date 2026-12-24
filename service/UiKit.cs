using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The look of every GuardianGate screen: near-black glass, cards that glow in soft colour gradients, white pill
// buttons for the main action and dark pills for the rest, big numbers drawn as dots. Every control has a hover,
// a pressed state and a visible focus ring, and changes animate.
internal static class Anim
{
    public static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static Color Darker(Color c, float by) => Blend(c, Color.Black, by);
    public static Color Lighter(Color c, float by) => Blend(c, Color.White, by);
    public static bool IsLight(Color c) => c.GetBrightness() > 0.6f;
    public static Color Alpha(Color c, int a) => Color.FromArgb(Math.Clamp(a, 0, 255), c.R, c.G, c.B);

    // The solid colour behind a control (see-through panels pass it up to their parent).
    public static Color Behind(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent) if (p.BackColor.A == 255) return p.BackColor;
        return Ui.Bg;
    }

    // Paints what is behind a control (a glowing card, a gradient) into it, so rounded controls sit on it cleanly.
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

    // A soft round light: full colour in the middle, fading to nothing at the edge.
    public static void Blob(Graphics g, RectangleF e, Color c, float strength)
    {
        if (e.Width < 2 || e.Height < 2) return;
        using var p = new GraphicsPath();
        p.AddEllipse(e);
        using var brush = new PathGradientBrush(p)
        {
            CenterColor = Alpha(c, (int)(255 * Math.Clamp(strength, 0f, 1f))),
            SurroundColors = new[] { Alpha(c, 0) },
        };
        g.FillEllipse(brush, e);
    }

    // A glowing card: a dark tinted base with two coloured lights in it, a faint light edge.
    public static void Glow(Graphics g, RectangleF r, float radius, GlowTone tone, float boost = 1f, float phase = float.NaN)
    {
        if (float.IsNaN(phase)) phase = GlowClock.Phase;
        // the two lights drift slowly in circles, so the card seems to breathe
        float dx1 = MathF.Sin(phase * 0.9f) * 0.10f, dy1 = MathF.Cos(phase * 0.7f) * 0.10f;
        float dx2 = MathF.Cos(phase * 0.6f + 1.3f) * 0.12f, dy2 = MathF.Sin(phase * 0.8f + 0.4f) * 0.10f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Rounded(r, radius);
        using (var b = new SolidBrush(tone.Base)) g.FillPath(b, path);
        var state = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        Blob(g, new RectangleF(r.X + r.Width * (dx1 - 0.25f), r.Y + r.Height * (dy1 - 0.55f), r.Width * 0.95f, r.Height * 1.5f), tone.A, 0.80f * boost);
        Blob(g, new RectangleF(r.X + r.Width * (0.40f + dx2), r.Y + r.Height * (0.10f + dy2), r.Width * 0.85f, r.Height * 1.45f), tone.B, 0.62f * boost);
        // a darker floor at the bottom keeps small text readable
        using (var floor = new LinearGradientBrush(new RectangleF(r.X, r.Y + r.Height * 0.55f, r.Width, r.Height * 0.45f + 1), Alpha(Color.Black, 0), Alpha(Color.Black, 70), 90f))
            g.FillRectangle(floor, r.X, r.Y + r.Height * 0.55f, r.Width, r.Height * 0.45f + 1);
        g.Restore(state);
        using var edge = new Pen(Alpha(Color.White, (int)(34 + 14 * (boost - 1) * 4)));
        g.DrawPath(edge, path);
    }

    // The flowing "liquid" gradient of the bars: blue, aqua, violet, pink, moving slowly along. Amber when over.
    public static Brush Liquid(float width, float height, bool warm = false)
    {
        var span = Math.Max(60f, width * 1.6f);
        var brush = new LinearGradientBrush(new RectangleF(0, 0, span, Math.Max(1, height)), Color.White, Color.White, 0f) { WrapMode = WrapMode.TileFlipX };
        brush.InterpolationColors = warm
            ? new ColorBlend { Colors = new[] { Color.FromArgb(255, 179, 107), Color.FromArgb(255, 111, 181), Color.FromArgb(255, 179, 107) }, Positions = new[] { 0f, 0.5f, 1f } }
            : new ColorBlend { Colors = new[] { Color.FromArgb(79, 139, 255), Color.FromArgb(46, 230, 214), Color.FromArgb(139, 76, 255), Color.FromArgb(255, 111, 181) }, Positions = new[] { 0f, 0.35f, 0.7f, 1f } };
        brush.TranslateTransform(-(GlowClock.Phase * 70f % (span * 2)), 0);
        return brush;
    }

    // A plain glass card: dark surface, faint light edge.
    public static void Glass(Graphics g, RectangleF r, float radius, Color? fill = null, float hover = 0)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Rounded(r, radius);
        using (var b = new SolidBrush(Blend(fill ?? Ui.Surface, Ui.Raised, hover))) g.FillPath(b, path);
        using var edge = new Pen(Blend(Ui.Border, Ui.BorderHover, hover));
        g.DrawPath(edge, path);
    }

    // Runs step(0..1) over the given time with an ease-out curve, on the UI thread.
    public static void Run(Control owner, int ms, Action<float> step, Action? done = null)
    {
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        var start = Environment.TickCount64;
        timer.Tick += (_, _) =>
        {
            if (owner.IsDisposed) { timer.Dispose(); return; }
            var t = Math.Min(1f, (Environment.TickCount64 - start) / (float)ms);
            step(1 - (1 - t) * (1 - t) * (1 - t));
            if (t >= 1) { timer.Stop(); timer.Dispose(); done?.Invoke(); }
        };
        timer.Start();
    }

    // Windows' own title bar in dark, to match (Windows 10 2004 and later; older ones keep the light bar).
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string app, string? id);

    // Dark scroll bars on a scrolling panel (Windows 10 1809 and later).
    public static void DarkScrollBars(Control c)
    {
        void Apply() { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch (Exception) { } }
        if (c.IsHandleCreated) Apply(); else c.HandleCreated += (_, _) => Apply();
    }

    public static void DarkTitleBar(Form f)
    {
        void Apply() { try { var on = 1; DwmSetWindowAttribute(f.Handle, 20, ref on, sizeof(int)); } catch (Exception) { } }
        if (f.IsHandleCreated) Apply(); else f.HandleCreated += (_, _) => Apply();
    }
}

// One slow clock for every moving glow: about 12 frames a second (the motion is slow, so that is enough), only for glows that can be seen,
// and none at all when Windows animations are turned off (Settings, Accessibility, Visual effects).
internal static class GlowClock
{
    private static readonly List<WeakReference<Control>> Watchers = new();
    private static System.Windows.Forms.Timer? _timer;
    private static readonly long Start = Environment.TickCount64;
    public static bool Moving => SystemInformation.UIEffectsEnabled && !Preview.Shooting;
    public static float Phase => Moving ? (Environment.TickCount64 - Start) / 1000f * 0.55f : 0.8f;

    public static void Watch(Control c)
    {
        if (!Moving) return;
        Watchers.Add(new WeakReference<Control>(c));
        if (_timer != null) return;
        _timer = new System.Windows.Forms.Timer { Interval = 80 };
        _timer.Tick += (_, _) =>
        {
            Watchers.RemoveAll(w => !w.TryGetTarget(out var c) || c.IsDisposed);
            foreach (var w in Watchers)
            {
                if (!w.TryGetTarget(out var c) || !c.IsHandleCreated || !c.Visible) continue;
                var f = c.FindForm();
                // only the window in use moves (a dialog on top, or a window in the back, stays still)
                if (f == null || !f.Visible || f.WindowState == FormWindowState.Minimized || f != Form.ActiveForm) continue;
                c.Invalidate(true); // with the text on it
            }
            if (Watchers.Count == 0) { _timer!.Stop(); _timer.Dispose(); _timer = null; }
        };
        _timer.Start();
    }
}

// The colours of a glowing card.
internal sealed record GlowTone(Color Base, Color A, Color B)
{
    public static readonly GlowTone Violet = new(Color.FromArgb(30, 18, 58), Color.FromArgb(139, 76, 255), Color.FromArgb(206, 116, 255));
    public static readonly GlowTone Pink = new(Color.FromArgb(52, 20, 38), Color.FromArgb(226, 72, 148), Color.FromArgb(255, 150, 190));
    public static readonly GlowTone Blue = new(Color.FromArgb(14, 22, 64), Color.FromArgb(56, 92, 255), Color.FromArgb(118, 164, 255));
    public static readonly GlowTone Teal = new(Color.FromArgb(14, 40, 38), Color.FromArgb(44, 176, 140), Color.FromArgb(120, 214, 196));
    public static readonly GlowTone Gold = new(Color.FromArgb(48, 34, 12), Color.FromArgb(206, 150, 52), Color.FromArgb(240, 196, 110));
    public static readonly GlowTone Red = new(Color.FromArgb(50, 16, 22), Color.FromArgb(232, 78, 96), Color.FromArgb(255, 140, 120));
}

// A soft animated 0..1 value for hover effects.
internal sealed class Hover
{
    private readonly Control _owner;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private float _target;
    public float Value { get; private set; }

    public Hover(Control owner)
    {
        _owner = owner;
        _timer.Tick += (_, _) =>
        {
            Value += (_target - Value) * 0.25f;
            if (Math.Abs(_target - Value) < 0.02f) { Value = _target; _timer.Stop(); }
            if (!_owner.IsDisposed) _owner.Invalidate();
        };
        owner.MouseEnter += (_, _) => To(1);
        owner.MouseLeave += (_, _) => To(0);
        owner.Disposed += (_, _) => _timer.Dispose();
    }

    public void To(float v) { _target = v; if (!_owner.IsDisposed) _timer.Start(); }
}

// A pill button. BackColor is its resting colour: white for the main action, dark glass for the others.
// Hover lightens (or on white, dims a little), pressing pushes it in, focus shows a ring.
internal sealed class RoundButton : Button
{
    private readonly Hover _hover;
    private bool _pressed;
    public bool Filled { get; set; } = true; // kept for older call sites; every button is filled now
    public int Radius { get; set; } = -1;    // -1: fully round ends
    public bool AlignLeft { get; set; }
    public bool Quiet { get; set; }          // a text link: no fill until hovered
    // An icon (drawn in the text colour into a 20 by 20 box): centred when there is no text, else left of it.
    public Action<Graphics, RectangleF, Color>? Glyph { get; set; }

    public RoundButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        BackColor = Ui.Raised; ForeColor = Ui.Fg;
        _hover = new Hover(this);
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _pressed = false; }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rest = BackColor;
        var light = Anim.IsLight(rest);
        var h = _hover.Value;
        Color fill;
        if (Quiet) fill = Anim.Alpha(Ui.Fg, (int)(22 * h));
        else fill = light ? Anim.Blend(rest, Color.FromArgb(214, 214, 222), h * 0.55f) : Anim.Blend(rest, Anim.Lighter(rest, 0.10f), h);
        if (_pressed) fill = Quiet ? Anim.Alpha(Ui.Fg, 34) : Anim.Darker(fill, light ? 0.12f : 0.18f);
        if (!Enabled) fill = Quiet ? Color.Transparent : Anim.Blend(rest, Ui.Bg, 0.6f);
        var inset = _pressed ? 2f : 0.5f;
        var r = new RectangleF(inset, inset, Width - 1 - inset * 2, Height - 1 - inset * 2);
        var radius = Radius < 0 ? r.Height / 2f : Radius;
        using (var path = Anim.Rounded(r, radius))
        {
            using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
            if (!light && !Quiet && Enabled)
            {
                using var pen = new Pen(Anim.Blend(Ui.Border, Ui.BorderHover, h));
                g.DrawPath(pen, path);
            }
        }
        if (Focused && ShowFocusCues)
        {
            using var ring = Anim.Rounded(new RectangleF(1.5f, 1.5f, Width - 4, Height - 4), Radius < 0 ? (Height - 4) / 2f : Radius);
            using var pen = new Pen(Ui.Accent, 2f);
            g.DrawPath(pen, ring);
        }
        var text = Enabled ? ForeColor : Anim.Blend(ForeColor, fill.A == 0 ? Ui.Bg : fill, 0.55f);
        var left = AlignLeft ? 16 : 0;
        if (Glyph != null)
        {
            var box = string.IsNullOrEmpty(Text) ? new RectangleF((Width - 20) / 2f, (Height - 20) / 2f + (_pressed ? 1 : 0), 20, 20) : new RectangleF(14, (Height - 20) / 2f + (_pressed ? 1 : 0), 20, 20);
            Glyph(g, box, text);
            if (!string.IsNullOrEmpty(Text)) left = 46;
        }
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left, _pressed ? 1 : 0, AlignLeft || Glyph != null ? Width - left : Width, Height), text,
                (AlignLeft || Glyph != null ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

// The switch: a pill with a knob that slides. On: white with a dark knob. A CheckBox underneath.
internal sealed class Toggle : CheckBox
{
    private float _pos;
    private readonly Hover _hover;
    public Color On { get; set; } = Ui.Fg;
    public Color OffColor { get; set; } = Ui.Raised;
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
        Anim.Run(this, 180, t => { _pos = from + (to - from) * t; Invalidate(); });
    }

    protected override void OnCreateControl() { base.OnCreateControl(); _pos = Checked ? 1 : 0; Fit(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); }

    private void Fit()
    {
        var text = string.IsNullOrEmpty(Text) ? Size.Empty : TextRenderer.MeasureText(Text, Font, new Size(TextWidth, 0), TextFormatFlags.WordBreak);
        Size = new Size(46 + (text.Width > 0 ? text.Width + 12 : 0), Math.Max(26, text.Height + 4));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var track = new RectangleF(1, (Height - 24) / 2f, 42, 24);
        var off = Anim.Blend(OffColor, Anim.Lighter(OffColor, 0.08f), _hover.Value);
        var color = Anim.Blend(off, On, _pos);
        if (!Enabled) color = Anim.Blend(color, Ui.Bg, 0.55f);
        using (var path = Anim.Rounded(track, 12))
        {
            using (var b = new SolidBrush(color)) g.FillPath(b, path);
            using var edge = new Pen(Anim.Alpha(Color.White, (int)(30 * (1 - _pos))));
            g.DrawPath(edge, path);
        }
        var knob = new RectangleF(track.X + 3 + 18 * _pos, track.Y + 3, 18, 18);
        using (var k = new SolidBrush(Anim.Blend(Ui.Muted, Ui.Bg, _pos))) g.FillEllipse(k, knob);
        if (Focused && ShowFocusCues) using (var ring = new Pen(Ui.Accent, 2f)) using (var p = Anim.Rounded(new RectangleF(-1, track.Y - 2, 46, 28), 14)) g.DrawPath(ring, p);
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, new Rectangle(56, 0, Width - 56, Height), Enabled ? ForeColor : Ui.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.Left);
    }
}

// A round choice dot: a ring, white when chosen with a white dot inside. A RadioButton underneath.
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
        var t = TextRenderer.MeasureText(Text, Font);
        Size = new Size(t.Width + 36, Math.Max(26, t.Height + 4));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var y = (Height - 20) / 2f;
        var ring = Checked ? Ui.Fg : Anim.Blend(Ui.BorderHover, Ui.Muted, _hover.Value);
        using (var fill = new SolidBrush(Anim.Blend(Ui.Raised, Anim.Lighter(Ui.Raised, 0.08f), _hover.Value))) g.FillEllipse(fill, 2, y, 20, 20);
        using (var pen = new Pen(ring, 1.6f)) g.DrawEllipse(pen, 2, y, 20, 20);
        if (Checked) using (var dot = new SolidBrush(Ui.Fg)) g.FillEllipse(dot, 7, y + 5, 10, 10);
        if (Focused && ShowFocusCues) using (var focus = new Pen(Ui.Accent, 2f)) g.DrawEllipse(focus, 0, y - 2, 24, 24);
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, new Rectangle(32, 0, Width - 32, Height), Enabled ? ForeColor : Ui.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

// A rounded field that opens a list of choices (in place of the old dropdown and the time spinner).
internal sealed class ChoiceBox : Control
{
    private readonly List<(string Text, int Value)> _items = new();
    private int _index = -1;
    private readonly Hover _hover;
    private bool _open;
    public event EventHandler? SelectedIndexChanged;
    public bool Dark { get; set; } // every field is dark now; kept for older call sites

    public ChoiceBox(int width = 150)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(width, 36); Cursor = Cursors.Hand; TabStop = true; Font = Ui.Body(10.5f); Margin = new Padding(0, 0, 8, 0);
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
        var menu = new ContextMenuStrip { Renderer = new MenuLook(), ShowImageMargin = false, Font = Font, MaximumSize = new Size(0, 340), AutoClose = true, BackColor = Ui.Surface, ForeColor = Ui.Fg };
        for (var i = 0; i < _items.Count; i++)
        {
            var n = i;
            var item = new ToolStripMenuItem(_items[i].Text) { Checked = i == _index, Padding = new Padding(8, 4, 8, 4), AutoSize = false, Size = new Size(Width - 4, 32), ForeColor = Ui.Fg };
            item.Click += (_, _) => SelectedIndex = n;
            menu.Items.Add(item);
        }
        menu.Opened += (_, _) => { if (_index >= 0 && _index < menu.Items.Count) menu.Items[_index].Select(); };
        menu.Closed += (_, _) => { _open = false; Invalidate(); menu.Dispose(); };
        _open = true; Invalidate();
        menu.Show(this, new Point(0, Height + 4));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var h = _open ? 1 : _hover.Value;
        var fill = Anim.Blend(Ui.Raised, Anim.Lighter(Ui.Raised, 0.07f), h);
        var focus = Focused && ShowFocusCues;
        var border = focus ? Ui.Accent : Anim.Blend(Ui.Border, Ui.BorderHover, h);
        if (!Enabled) fill = Anim.Blend(fill, Ui.Bg, 0.5f);
        using (var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 12))
        {
            using var b = new SolidBrush(fill); g.FillPath(b, path);
            using var p = new Pen(border, focus ? 2f : 1f); g.DrawPath(p, path);
        }
        TextRenderer.DrawText(g, SelectedText, Font, new Rectangle(14, 0, Width - 38, Height), Enabled ? Ui.Fg : Ui.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        using var chevron = new Pen(Anim.Blend(Ui.Muted, Ui.Fg, h), 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float cx = Width - 20, cy = Height / 2f;
        if (_open) g.DrawLines(chevron, new[] { new PointF(cx - 5, cy + 2), new PointF(cx, cy - 3), new PointF(cx + 5, cy + 2) });
        else g.DrawLines(chevron, new[] { new PointF(cx - 5, cy - 2), new PointF(cx, cy + 3), new PointF(cx + 5, cy - 2) });
    }

    // The opened list: a dark glass menu, the chosen line in bold, hover lightens.
    private sealed class MenuLook : ToolStripProfessionalRenderer
    {
        public MenuLook() : base(new Colors()) { RoundedEdges = true; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = Ui.Fg;
            if (e.Item is ToolStripMenuItem { Checked: true }) e.TextFont = new Font(e.TextFont ?? e.Item.Font, FontStyle.Bold);
            base.OnRenderItemText(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Anim.Rounded(new RectangleF(3, 1, e.Item.Width - 6, e.Item.Height - 2), 8);
            using var b = new SolidBrush(Ui.Raised);
            e.Graphics.FillPath(b, path);
        }
        private sealed class Colors : ProfessionalColorTable
        {
            public Colors() { UseSystemColors = false; }
            public override Color ToolStripDropDownBackground => Ui.Surface;
            public override Color MenuItemSelected => Ui.Raised;
            public override Color MenuItemBorder => Color.Transparent;
            public override Color MenuBorder => Ui.Border;
            public override Color ImageMarginGradientBegin => ToolStripDropDownBackground;
            public override Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
            public override Color ImageMarginGradientEnd => ToolStripDropDownBackground;
        }
    }
}

// A text box inside a rounded dark field. Hover lightens the edge, typing shows the accent edge.
internal sealed class Field : Panel
{
    public TextBox Box { get; }
    private bool _focused;
    private readonly Hover _hover;
    public bool Dark { get; set; } = true;

    public Field(int width, bool multiline = false, int height = 36)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(width, multiline ? height : 36); Margin = new Padding(0, 0, 0, 8); Padding = new Padding(13, multiline ? 9 : 9, 12, 4);
        Box = new TextBox
        {
            BorderStyle = BorderStyle.None, Font = Ui.Body(10.5f), Dock = DockStyle.Fill, Multiline = multiline, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
            BackColor = Ui.Raised, ForeColor = Ui.Fg,
        };
        Box.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        Box.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        Controls.Add(Box);
        if (multiline) Anim.DarkScrollBars(Box);
        BackColor = Ui.Raised;
        _hover = new Hover(this);
        Box.MouseEnter += (_, _) => _hover.To(1);
        Box.MouseLeave += (_, _) => _hover.To(0);
        Cursor = Cursors.IBeam;
        Click += (_, _) => Box.Focus();
    }

    public void MakeDark() { } // every field is dark now

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 12);
        using (var b = new SolidBrush(BackColor)) g.FillPath(b, path);
        var border = _focused ? Ui.Accent : Anim.Blend(Ui.Border, Ui.BorderHover, _hover.Value);
        using var p = new Pen(border, _focused ? 2f : 1f);
        g.DrawPath(p, path);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { } // all painted in OnPaint
}

// A card. Plain: dark glass. With a tone: it glows in that colour, like the big cards in the phone app.
internal class CardPanel : Panel
{
    private GlowTone? _tone;
    public GlowTone? Tone { get => _tone; set { _tone = value; if (value != null) GlowClock.Watch(this); } }
    public int Radius { get; set; } = 22;

    public CardPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e); // what is behind (the page)
        var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        if (Tone != null) Anim.Glow(e.Graphics, r, Radius, Tone);
        else Anim.Glass(e.Graphics, r, Radius);
    }

    protected override void OnPaint(PaintEventArgs e) { }
}

// A row of a list (see Ui.ListRow): text on the left, a tag or button on the right, a faint line under it.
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
        Lead.Location = new Point(0, (h - 1 - Lead.PreferredSize.Height) / 2);
        Side.Location = new Point(Width - Side.PreferredSize.Width, (h - 1 - Side.PreferredSize.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (LastRow) return;
        using var line = new Pen(Ui.Divider);
        e.Graphics.DrawLine(line, 0, Height - 1, Width, Height - 1);
    }
}

// A small rounded label (the tags, "Protected by your family"): Fill is its colour, the rest shows what is behind.
internal sealed class PillLabel : Label
{
    public Color Fill { get; set; } = Ui.Raised;

    public PillLabel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Height / 2f))
        using (var b = new SolidBrush(Fill)) g.FillPath(b, path);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
}

// A short message in a soft tinted pill-card (information, or a warning in amber).
internal sealed class NoticeLabel : Label
{
    public Color Tint { get; set; } = Ui.Accent;

    // Wrap inside the padding, so a long message gets its second line.
    public override Size GetPreferredSize(Size proposed)
    {
        var max = MaximumSize.Width > 0 ? MaximumSize.Width : proposed.Width > 0 ? proposed.Width : 600;
        var inner = Math.Max(60, max - Padding.Horizontal);
        var s = TextRenderer.MeasureText(Text, Font, new Size(inner, 0), TextFormatFlags.WordBreak);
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
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 14);
        using (var b = new SolidBrush(Anim.Blend(Ui.Surface, Tint, 0.16f))) g.FillPath(b, path);
        using (var p = new Pen(Anim.Blend(Ui.Border, Tint, 0.35f))) g.DrawPath(p, path);
        using (var dot = new SolidBrush(Tint)) g.FillEllipse(dot, Padding.Left - 14, Padding.Top + Font.Height / 2f - 3, 6, 6);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Padding.Left, Padding.Top, Width - Padding.Horizontal, Height - Padding.Vertical), ForeColor, TextFormatFlags.WordBreak | TextFormatFlags.Left);
    }
}

// Big numbers drawn as dots, like the phone app's "29°" and "7h42m": digits, ":", "h", "m", "+", "-" and "%".
internal sealed class DotText : Control
{
    private static readonly Dictionary<char, string[]> Glyphs = new()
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
        [' '] = new[] { " ", " ", " ", " ", " ", " ", " " },
    };

    private float _dot = 6f;
    public float Dot { get => _dot; set { _dot = value; Fit(); } }
    public Color DotColor { get; set; } = Ui.Fg;

    public DotText()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; Margin = new Padding(0, 4, 0, 8);
    }

    private float Cell => _dot * 1.55f;
    private IEnumerable<string[]> Shapes => (Text ?? "").Select(c => Glyphs.TryGetValue(c, out var s) ? s : Glyphs[' ']);

    private void Fit()
    {
        var cols = Shapes.Sum(s => s[0].Length + 1) - 1;
        Size = new Size((int)Math.Ceiling(Math.Max(1, cols) * Cell + 4), (int)Math.Ceiling(7 * Cell + 4));
        AccessibleName = Text;
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); Invalidate(); }

    // centred when the control is wider than the text (a countdown keeps one width while the digits change)
    protected override void OnPaint(PaintEventArgs e) => Draw(e.Graphics, Text ?? "", _dot, Math.Max(2, (Width - Measure(Text ?? "", _dot).Width) / 2f), 2, DotColor);

    // Draws text as dots at (x, y), the top left corner; Measure gives the size it takes.
    public static void Draw(Graphics g, string text, float dot, float x, float y, Color color)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var cell = dot * 1.55f;
        using var lit = new SolidBrush(color);
        using var halo = new SolidBrush(Anim.Alpha(color, 38));
        foreach (var s in text.Select(c => Glyphs.TryGetValue(c, out var shape) ? shape : Glyphs[' ']))
        {
            for (var row = 0; row < 7; row++)
                for (var col = 0; col < s[row].Length; col++)
                {
                    if (s[row][col] != '#') continue;
                    var cx = x + col * cell + cell / 2f;
                    var cy = y + row * cell + cell / 2f;
                    g.FillEllipse(halo, cx - dot * 0.85f, cy - dot * 0.85f, dot * 1.7f, dot * 1.7f);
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

// The dotted shield on whatever is behind it.
internal sealed class LogoBox : Control
{
    public LogoBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }
    protected override void OnPaint(PaintEventArgs e) => Logo.Draw(e.Graphics, new RectangleF(0, 0, Width, Height));
}

// A card you click: a glass row with a title, one line of help and a round arrow button; it lights up on hover.
internal sealed class ClickCard : Control
{
    private readonly Hover _hover;
    private bool _pressed;
    private readonly string _title, _hint;
    private GlowTone? _tone;
    public GlowTone? Tone { get => _tone; set { _tone = value; if (value != null) GlowClock.Watch(this); } }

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
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var h = _hover.Value;
        var inset = _pressed ? 2f : 0.5f;
        var r = new RectangleF(inset, inset, Width - 1 - inset * 2, Height - 1 - inset * 2);
        if (Tone != null) Anim.Glow(g, r, 20, Tone, 1f + 0.25f * h);
        else Anim.Glass(g, r, 20, null, h);
        if (Focused && ShowFocusCues) using (var ring = Anim.Rounded(new RectangleF(1.5f, 1.5f, Width - 4, Height - 4), 19)) using (var pen = new Pen(Ui.Accent, 2f)) g.DrawPath(pen, ring);
        using var titleFont = Ui.Body(11f, FontStyle.Bold);
        using var hintFont = Ui.Body(9.5f);
        TextRenderer.DrawText(g, _title, titleFont, new Rectangle(20, 14, Width - 100, 24), Ui.Fg, TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _hint, hintFont, new Rectangle(20, 38, Width - 100, 22), Ui.Muted, TextFormatFlags.EndEllipsis);
        // the round arrow button on the right: dark, turns white on hover
        var d = 38f;
        var c = new RectangleF(Width - d - 18, (Height - d) / 2f, d, d);
        using (var b = new SolidBrush(Anim.Blend(Color.FromArgb(10, 10, 14), Ui.Fg, h))) g.FillEllipse(b, c);
        using var arrow = new Pen(Anim.Blend(Ui.Fg, Ui.Bg, h), 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float ax = c.X + d / 2f, ay = c.Y + d / 2f;
        g.DrawLine(arrow, ax - 5, ay + 5, ax + 5, ay - 5);
        g.DrawLines(arrow, new[] { new PointF(ax - 3, ay - 5), new PointF(ax + 5, ay - 5), new PointF(ax + 5, ay + 3) });
    }
}

// The short message at the bottom after an action ("Saved"): a glass pill that slides up and fades out.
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
        using var font = Ui.Body(10.5f);
        var size = TextRenderer.MeasureText(text, font);
        Size = new Size(Math.Min(size.Width + 60, host.ClientSize.Width - 60), size.Height + 24);
        var finalTop = host.ClientSize.Height - Height - 84;
        Left = (host.ClientSize.Width - Width) / 2;
        Top = finalTop + 16;
        Visible = true;
        BringToFront();
        var version = ++_version;
        Anim.Run(this, 220, t => { Top = (int)(finalTop + 16 * (1 - t)); _alpha = t; Invalidate(); }, () =>
        {
            var wait = new System.Windows.Forms.Timer { Interval = 2600 };
            wait.Tick += (_, _) =>
            {
                wait.Stop(); wait.Dispose();
                if (version != _version || IsDisposed) return;
                Anim.Run(this, 260, t => { _alpha = 1 - t; Invalidate(); }, () => { if (version == _version) Visible = false; });
            };
            wait.Start();
        });
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bg = _error ? Anim.Blend(Ui.Raised, Ui.Danger, 0.35f) : Ui.Raised;
        using var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Height / 2f);
        using (var brush = new SolidBrush(Anim.Alpha(bg, (int)(255 * _alpha)))) g.FillPath(brush, path);
        using (var edge = new Pen(Anim.Alpha(Ui.BorderHover, (int)(255 * _alpha)))) g.DrawPath(edge, path);
        using (var dot = new SolidBrush(Anim.Alpha(_error ? Ui.Danger : Ui.Good, (int)(255 * _alpha)))) g.FillEllipse(dot, 18, Height / 2f - 4, 8, 8);
        using var font = Ui.Body(10.5f);
        TextRenderer.DrawText(g, _text, font, new Rectangle(34, 0, Width - 46, Height), Anim.Blend(Ui.Bg, Ui.Fg, _alpha),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

// Line icons for the menus, drawn in a 20 by 20 box in the given colour.
internal static class Icons
{
    private static Pen P(Color c) => new(c, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

    public static void Children(Graphics g, RectangleF r, Color c)
    {
        using var p = P(c);
        g.DrawEllipse(p, r.X + 3, r.Y + 2, 7, 7);
        g.DrawArc(p, r.X + 0.5f, r.Y + 11, 12, 12, 200, 140);
        g.DrawEllipse(p, r.X + 12, r.Y + 4, 5.5f, 5.5f);
        g.DrawArc(p, r.X + 11, r.Y + 12, 9, 10, 210, 110);
    }
    public static void Activity(Graphics g, RectangleF r, Color c)
    {
        using var p = P(c);
        g.DrawLine(p, r.X + 3, r.Bottom - 2, r.X + 3, r.Y + 11);
        g.DrawLine(p, r.X + 8, r.Bottom - 2, r.X + 8, r.Y + 4);
        g.DrawLine(p, r.X + 13, r.Bottom - 2, r.X + 13, r.Y + 9);
        g.DrawLine(p, r.X + 18, r.Bottom - 2, r.X + 18, r.Y + 6);
    }
    public static void Phones(Graphics g, RectangleF r, Color c)
    {
        using var p = P(c);
        using var path = Anim.Rounded(new RectangleF(r.X + 5, r.Y + 1, 10, 18), 2.5f);
        g.DrawPath(p, path);
        g.DrawLine(p, r.X + 9, r.Y + 16, r.X + 11, r.Y + 16);
    }
    public static void Protection(Graphics g, RectangleF r, Color c)
    {
        using var p = P(c);
        g.DrawPolygon(p, new[] { new PointF(r.X + 10, r.Y + 1), new PointF(r.X + 17, r.Y + 4), new PointF(r.X + 17, r.Y + 10), new PointF(r.X + 10, r.Y + 19), new PointF(r.X + 3, r.Y + 10), new PointF(r.X + 3, r.Y + 4) });
        g.DrawLines(p, new[] { new PointF(r.X + 7, r.Y + 10), new PointF(r.X + 9.5f, r.Y + 12.5f), new PointF(r.X + 13.5f, r.Y + 7.5f) });
    }
    // the menu button: three lines (open) or an arrow pointing left (fold in)
    public static void Menu(Graphics g, RectangleF r, Color c)
    {
        using var p = P(c);
        foreach (var y in new[] { 5f, 10f, 15f }) g.DrawLine(p, r.X + 3, r.Y + y, r.X + 17, r.Y + y);
    }
    public static void Fold(Graphics g, RectangleF r, Color c)
    {
        using var p = P(c);
        g.DrawLines(p, new[] { new PointF(r.X + 12, r.Y + 4), new PointF(r.X + 6, r.Y + 10), new PointF(r.X + 12, r.Y + 16) });
        g.DrawLine(p, r.X + 16, r.Y + 4, r.X + 16, r.Y + 16);
    }
}