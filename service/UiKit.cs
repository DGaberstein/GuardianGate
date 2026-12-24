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
        var hoverColor = Filled ? Anim.Darker(rest, 0.14f) : Anim.Blend(rest, Ui.Moss, 0.55f);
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
        Size = new Size(330, 92); Cursor = Cursors.Hand; Margin = new Padding(0, 0, 14, 14); TabStop = true;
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

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Anim.Behind(this));
        var lift = 3 * _hover;
        // shadow grows as the card lifts
        using (var shadow = Anim.Rounded(new RectangleF(2, 4 + lift, Width - 5, Height - 7), 14))
        using (var sb = new SolidBrush(Color.FromArgb((int)(18 + 26 * _hover), 30, 43, 37)))
            g.FillPath(sb, shadow);
        var r = new RectangleF(1, 1 + (3 - lift), Width - 4, Height - 8);
        using (var path = Anim.Rounded(r, 14))
        {
            using var fill = new SolidBrush(Anim.Blend(Ui.Card, Color.White, _hover));
            g.FillPath(fill, path);
            var ring = Focused && ShowFocusCues;
            using var pen = new Pen(ring ? Ui.Tang : Anim.Blend(Ui.Line, Ui.Forest, _hover), ring ? 2f : 1f);
            g.DrawPath(pen, path);
        }
        using var titleFont = Ui.Body(11f, FontStyle.Bold);
        using var hintFont = Ui.Body(9.5f);
        var y = (int)r.Y;
        TextRenderer.DrawText(g, _title, titleFont, new Rectangle(18, y + 14, Width - 70, 24), Ui.Ink, TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _hint, hintFont, new Rectangle(18, y + 40, Width - 64, 40), Ui.Soft, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        // arrow that slides a little on hover
        var ax = Width - 38 + 5 * _hover;
        using var arrow = new Pen(Anim.Blend(Ui.Soft, Ui.Forest, _hover), 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        var cy = y + r.Height / 2;
        g.DrawLines(arrow, new[] { new PointF(ax, cy - 7), new PointF(ax + 7, cy), new PointF(ax, cy + 7) });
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
