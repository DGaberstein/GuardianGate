using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GuardianGate.Service;

// Small pieces that give the Windows screens the phone app's feel: rounded shapes, soft hover and press
// animations, a visible focus ring, and a short message after every action.
internal static class Anim
{
    public static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static Color Darker(Color c, float by) => Blend(c, Color.Black, by);

    // The colour really behind a control (see-through panels pass it up to their parent).
    public static Color Behind(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent) if (p.BackColor.A == 255) return p.BackColor;
        return Ui.Paper;
    }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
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
}

// A rounded button with an animated hover, a pressed state and a focus ring.
// BackColor is its resting colour; FlatAppearance.BorderColor its outline (none for filled buttons).
internal sealed class RoundButton : Button
{
    private float _hover, _target;
    private bool _pressed;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    public bool Filled { get; set; }
    public int Radius { get; set; } = 10;
    public bool AlignLeft { get; set; }

    public RoundButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        _timer.Tick += (_, _) =>
        {
            _hover += (_target - _hover) * 0.3f;
            if (Math.Abs(_target - _hover) < 0.02f) { _hover = _target; _timer.Stop(); }
            Invalidate();
        };
    }

    private void Animate(float to) { _target = to; _timer.Start(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Animate(1); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _pressed = false; Animate(0); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Anim.Behind(this));
        var rest = BackColor;
        var hoverColor = Filled ? Anim.Darker(rest, 0.08f) : Anim.Blend(rest, Ui.Moss, 0.55f);
        var fill = Anim.Blend(rest, hoverColor, _hover);
        if (_pressed) fill = Anim.Darker(fill, 0.12f);
        if (!Enabled) fill = Anim.Blend(rest, Anim.Behind(this), 0.55f);
        var inset = _pressed ? 1.5f : 0.5f; // a little "press in"
        var r = new RectangleF(inset, inset, Width - 1 - inset * 2, Height - 1 - inset * 2);
        using (var path = Anim.Rounded(r, Radius))
        {
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);
            if (!Filled)
            {
                using var pen = new Pen(Anim.Blend(FlatAppearance.BorderColor, Ui.Forest, _hover * 0.7f));
                g.DrawPath(pen, path);
            }
        }
        if (Focused && ShowFocusCues)
        {
            using var ring = Anim.Rounded(new RectangleF(2.5f, 2.5f, Width - 6, Height - 6), Radius - 2);
            using var pen = new Pen(Ui.Tang, 2f);
            g.DrawPath(pen, ring);
        }
        var text = Enabled ? ForeColor : Anim.Blend(ForeColor, fill, 0.5f);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(AlignLeft ? 14 : 0, _pressed ? 1 : 0, AlignLeft ? Width - 14 : Width, Height), text,
            (AlignLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

// The app's switch: a pill with a knob that slides. A CheckBox underneath, so Checked/CheckedChanged work as usual.
internal sealed class Toggle : CheckBox
{
    private float _pos;
    public Color On { get; set; } = Ui.Forest;
    public Color OffColor { get; set; } = Color.FromArgb(200, 196, 186);
    public int TextWidth { get; set; } = 520;
    public override bool AutoSize { get => false; set { } } // sized to its text by Fit()

    public Toggle()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand; Font = Ui.Body(10.5f); ForeColor = Ui.Ink; Margin = new Padding(0, 4, 0, 6);
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        var from = _pos; var to = Checked ? 1f : 0f;
        if (!IsHandleCreated) { _pos = to; return; }
        Anim.Run(this, 160, t => { _pos = from + (to - from) * t; Invalidate(); });
    }

    protected override void OnCreateControl() { base.OnCreateControl(); _pos = Checked ? 1 : 0; Fit(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); }

    private void Fit()
    {
        var text = string.IsNullOrEmpty(Text) ? Size.Empty : TextRenderer.MeasureText(Text, Font, new Size(TextWidth, 0), TextFormatFlags.WordBreak);
        Size = new Size(46 + (text.Width > 0 ? text.Width + 10 : 0), Math.Max(26, text.Height + 4));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Anim.Behind(this));
        var track = new RectangleF(1, (Height - 22) / 2f, 40, 22);
        var color = Anim.Blend(OffColor, On, _pos);
        if (!Enabled) color = Anim.Blend(color, Anim.Behind(this), 0.55f);
        using (var path = Anim.Rounded(track, 11)) using (var b = new SolidBrush(color)) g.FillPath(b, path);
        var knob = new RectangleF(track.X + 3 + 18 * _pos, track.Y + 3, 16, 16);
        using (var k = new SolidBrush(Color.White)) g.FillEllipse(k, knob);
        if (Focused && ShowFocusCues) using (var ring = new Pen(Ui.Tang, 2f)) using (var p = Anim.Rounded(new RectangleF(0, track.Y - 1, 42, 24), 12)) g.DrawPath(ring, p);
        if (!string.IsNullOrEmpty(Text))
            TextRenderer.DrawText(g, Text, Font, new Rectangle(52, 0, Width - 52, Height), Enabled ? ForeColor : Anim.Blend(ForeColor, Anim.Behind(this), 0.5f),
                TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.Left);
    }
}

// A round radio dot in the app's colours. A RadioButton underneath.
internal sealed class Radio : RadioButton
{
    public Radio()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand; Font = Ui.Body(10.5f); ForeColor = Ui.Ink; Margin = new Padding(0, 4, 18, 6);
    }
    public override bool AutoSize { get => false; set { } }

    protected override void OnCreateControl() { base.OnCreateControl(); Fit(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); }
    protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
    private void Fit() { var t = TextRenderer.MeasureText(Text, Font); Size = new Size(t.Width + 34, Math.Max(26, t.Height + 4)); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Anim.Behind(this));
        var y = (Height - 20) / 2f;
        using (var pen = new Pen(Checked ? Ui.Forest : Ui.Line, 2f)) g.DrawEllipse(pen, 2, y, 19, 19);
        if (Checked) using (var dot = new SolidBrush(Ui.Forest)) g.FillEllipse(dot, 7, y + 5, 9, 9);
        if (Focused && ShowFocusCues) using (var ring = new Pen(Ui.Tang, 1.5f)) g.DrawEllipse(ring, 0, y - 2, 23, 23);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(30, 0, Width - 30, Height), Enabled ? ForeColor : Ui.Soft, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

// A rounded field that opens a list of choices (in place of the old dropdown and the time spinner).
internal sealed class ChoiceBox : Control
{
    private readonly List<(string Text, int Value)> _items = new();
    private int _index = -1;
    private bool _hover;
    public event EventHandler? SelectedIndexChanged;
    public bool Dark { get; set; }

    public ChoiceBox(int width = 150)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Size = new Size(width, 34); Cursor = Cursors.Hand; TabStop = true; Font = Ui.Body(10.5f); Margin = new Padding(0, 0, 8, 0);
        MouseEnter += (_, _) => { _hover = true; Invalidate(); };
        MouseLeave += (_, _) => { _hover = false; Invalidate(); };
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
        var menu = new ContextMenuStrip { Renderer = new MenuLook(Dark), ShowImageMargin = false, Font = Font, MaximumSize = new Size(0, 320), AutoClose = true };
        for (var i = 0; i < _items.Count; i++)
        {
            var n = i;
            var item = new ToolStripMenuItem(_items[i].Text) { Checked = i == _index, Padding = new Padding(6, 3, 6, 3), AutoSize = false, Size = new Size(Width - 4, 30) };
            item.Click += (_, _) => SelectedIndex = n;
            menu.Items.Add(item);
        }
        menu.Opened += (_, _) => { if (_index >= 0 && _index < menu.Items.Count) menu.Items[_index].Select(); };
        menu.Closed += (_, _) => menu.Dispose();
        menu.Show(this, new Point(0, Height + 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Anim.Behind(this));
        var fill = Dark ? Color.FromArgb(40, 52, 47) : Color.White;
        var border = Focused && ShowFocusCues ? Ui.Tang : _hover ? (Dark ? Look.Accent : Ui.Forest) : (Dark ? Color.FromArgb(70, 86, 79) : Ui.Line);
        if (!Enabled) fill = Anim.Blend(fill, Anim.Behind(this), 0.5f);
        using (var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 9))
        {
            using var b = new SolidBrush(fill); g.FillPath(b, path);
            using var p = new Pen(border, Focused && ShowFocusCues ? 2f : 1f); g.DrawPath(p, path);
        }
        var text = Dark ? Look.Text : (Enabled ? Ui.Ink : Ui.Soft);
        TextRenderer.DrawText(g, SelectedText, Font, new Rectangle(12, 0, Width - 34, Height), text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        using var chevron = new Pen(Dark ? Look.Muted : Ui.Soft, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float cx = Width - 18, cy = Height / 2f;
        g.DrawLines(chevron, new[] { new PointF(cx - 5, cy - 2), new PointF(cx, cy + 3), new PointF(cx + 5, cy - 2) });
    }

    // The opened list in the same colours.
    private sealed class MenuLook : ToolStripProfessionalRenderer
    {
        private readonly bool _dark;
        public MenuLook(bool dark) : base(new Colors(dark)) { _dark = dark; RoundedEdges = true; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = _dark ? Look.Text : Ui.Ink;
            if (e.Item is ToolStripMenuItem { Checked: true }) e.TextFont = new Font(e.TextFont ?? e.Item.Font, FontStyle.Bold);
            base.OnRenderItemText(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }
        private sealed class Colors : ProfessionalColorTable
        {
            private readonly bool _dark;
            public Colors(bool dark) { _dark = dark; UseSystemColors = false; }
            public override Color ToolStripDropDownBackground => _dark ? Look.Panel : Color.White;
            public override Color MenuItemSelected => _dark ? Color.FromArgb(52, 66, 60) : Ui.Moss;
            public override Color MenuItemBorder => Color.Transparent;
            public override Color MenuBorder => _dark ? Color.FromArgb(70, 86, 79) : Ui.Line;
            public override Color ImageMarginGradientBegin => ToolStripDropDownBackground;
            public override Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
            public override Color ImageMarginGradientEnd => ToolStripDropDownBackground;
        }
    }
}

// A text box inside a rounded field, so it matches the other fields.
internal sealed class Field : Panel
{
    public TextBox Box { get; }
    private bool _focused;
    public bool Dark { get; set; }

    public Field(int width, bool multiline = false, int height = 34)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(width, multiline ? height : 34); Margin = new Padding(0, 0, 0, 8); Padding = new Padding(10, multiline ? 8 : 7, 10, 4);
        Box = new TextBox { BorderStyle = BorderStyle.None, Font = Ui.Body(10.5f), Dock = DockStyle.Fill, Multiline = multiline, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None };
        Box.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        Box.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        Controls.Add(Box);
        BackColor = Color.White;
    }

    public void MakeDark()
    {
        Dark = true;
        BackColor = Box.BackColor = Color.FromArgb(40, 52, 47);
        Box.ForeColor = Look.Text;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Anim.Behind(this));
        using var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 9);
        using (var b = new SolidBrush(BackColor)) g.FillPath(b, path);
        var border = _focused ? (Dark ? Look.Accent : Ui.Forest) : (Dark ? Color.FromArgb(70, 86, 79) : Ui.Line);
        using var p = new Pen(border, _focused ? 2f : 1f);
        g.DrawPath(p, path);
    }
}

// A section as in the design: no box, just a firm line on top (like the time block in the app).
internal sealed class CardPanel : Panel
{
    public CardPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Ui.Paper;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        using var top = new Pen(Ui.Ink, 2f);
        e.Graphics.DrawLine(top, 0, 1, Width, 1);
    }
}

// A row of the design's .list (see Ui.ListRow): text on the left, a tag or button on the right, a hairline under it.
internal sealed class ListRowPanel : Panel
{
    public Control? Lead, Side;

    public ListRowPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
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
        e.Graphics.Clear(Anim.Behind(this));
        using var line = new Pen(Ui.Line);
        e.Graphics.DrawLine(line, 0, Height - 1, Width, Height - 1);
    }
}

// A card you click: title, one line of help, and a soft lift on hover.
internal sealed class ClickCard : Control
{
    private float _hover, _target;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private readonly string _title, _hint;

    public ClickCard(string title, string hint, Action open)
    {
        _title = title; _hint = hint;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Size = new Size(680, 66); Cursor = Cursors.Hand; Margin = Padding.Empty; TabStop = true;
        AccessibleName = title; AccessibleDescription = hint; AccessibleRole = AccessibleRole.PushButton;
        Click += (_, _) => open();
        KeyDown += (_, e) => { if (e.KeyCode is Keys.Enter or Keys.Space) open(); };
        _timer.Tick += (_, _) =>
        {
            _hover += (_target - _hover) * 0.3f;
            if (Math.Abs(_target - _hover) < 0.02f) { _hover = _target; _timer.Stop(); }
            Invalidate();
        };
        MouseEnter += (_, _) => { _target = 1; _timer.Start(); };
        MouseLeave += (_, _) => { _target = 0; _timer.Start(); };
        GotFocus += (_, _) => Invalidate();
        LostFocus += (_, _) => Invalidate();
    }

    protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }

    // A row of the design's list: bold title, soft line under it, a hairline below, "Open" on the right.
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Anim.Blend(Anim.Behind(this), Ui.Paper2, _hover));
        using (var line = new Pen(Ui.Line)) g.DrawLine(line, 0, Height - 1, Width, Height - 1);
        var ring = Focused && ShowFocusCues;
        if (ring) using (var pen = new Pen(Ui.Tang, 2f)) g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
        using var titleFont = Ui.Body(11f, FontStyle.Bold);
        using var hintFont = Ui.Body(9.5f);
        using var open = Ui.Body(10f, FontStyle.Bold);
        TextRenderer.DrawText(g, _title, titleFont, new Rectangle(4, 12, Width - 110, 24), Ui.Ink, TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _hint, hintFont, new Rectangle(4, 36, Width - 110, 22), Ui.Soft, TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, Txt.S("Open", "Öffnen"), open, new Rectangle(Width - 100, 0, 96, Height), Ui.Forest, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }
}
// The short message at the bottom after an action ("Saved"), like the phone app's: slides up, fades out.
internal sealed class Toast : Control
{
    private string _text = "";
    private float _alpha;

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
        Size = new Size(Math.Min(size.Width + 44, host.ClientSize.Width - 60), size.Height + 22);
        var finalTop = host.ClientSize.Height - Height - 80;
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

    private bool _error;
    private int _version;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Anim.Behind(this));
        var bg = _error ? Ui.Berry : Color.FromArgb(24, 58, 45);
        using var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Height / 2f);
        using var brush = new SolidBrush(Anim.Blend(Anim.Behind(this), bg, _alpha));
        g.FillPath(brush, path);
        using var font = Ui.Body(10.5f);
        TextRenderer.DrawText(g, _text, font, ClientRectangle, Anim.Blend(bg, Color.White, _alpha),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}
