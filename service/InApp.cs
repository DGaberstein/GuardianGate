using System.Drawing;
using System.Windows.Forms;

namespace GuardianGate.Service;

// Questions and notes inside the app instead of Windows' white message box: the window behind goes under a dark
// veil, and a panel with a sign in dots, the question and the buttons fades in over it (the web pages' .sheet over
// .veil). Used like MessageBox.Show.
internal static class InApp
{
    // `safe`: the answer that changes nothing (for example No on "Stop protecting?"). It gets the focus and Enter,
    // so a quick Enter never removes protection.
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon,
        string? yes = null, string? no = null, string? cancel = null, DialogResult? safe = null)
    {
        var host = owner as Form ?? Form.ActiveForm;
        using var dim = new DimForm();
        if (host != null && host.Visible)
        {
            dim.Bounds = host.WindowState == FormWindowState.Minimized ? host.RestoreBounds : host.Bounds;
            dim.Show(host);
        }
        using var card = new CardForm(text, buttons, icon, yes, no, cancel, safe);
        var area = host != null && host.Visible ? host.Bounds : Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        card.Shown += (_, _) => card.Location = new Point(area.X + (area.Width - card.Width) / 2, area.Y + (area.Height - card.Height) / 2);
        var result = card.ShowDialog(dim.Visible ? dim : host);
        if (dim.Visible) dim.Close();
        host?.Activate();
        return result;
    }

    // The answers the buttons give, main button first.
    internal static DialogResult[] Results(MessageBoxButtons buttons) => buttons switch
    {
        MessageBoxButtons.YesNoCancel => new[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel },
        MessageBoxButtons.YesNo => new[] { DialogResult.Yes, DialogResult.No },
        MessageBoxButtons.OKCancel => new[] { DialogResult.OK, DialogResult.Cancel },
        _ => new[] { DialogResult.OK },
    };

    // Which answer Enter gives: the safe one when it is one of the buttons, else the main button.
    internal static DialogResult DefaultFor(MessageBoxButtons buttons, DialogResult? safe)
    {
        var results = Results(buttons);
        return safe is DialogResult s && results.Contains(s) ? s : results[0];
    }

    // For the preview screenshots: the card on its own.
    public static Form Card(string text, MessageBoxButtons buttons, MessageBoxIcon icon, string? yes = null, string? no = null, string? cancel = null) =>
        new CardForm(text, buttons, icon, yes, no, cancel, null) { Opacity = 1 };

    // The dark veil over the window.
    private sealed class DimForm : Form
    {
        public DimForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Ui.Screen; Opacity = 0;
            Shown += (_, _) => Anim.Run(this, DesignTokens.SpeedMs, t => Opacity = 0.84 * t);
        }
        protected override bool ShowWithoutActivation => true;
    }

    private sealed class CardForm : Form
    {
        private readonly bool _warn;

        public CardForm(string text, MessageBoxButtons buttons, MessageBoxIcon icon, string? yes, string? no, string? cancel, DialogResult? safe)
        {
            _warn = icon is MessageBoxIcon.Warning or MessageBoxIcon.Error;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Ui.Surface; ForeColor = Ui.Fg; Font = Ui.Body(); KeyPreview = true; Opacity = 0; DoubleBuffered = true;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Padding = new Padding(0, 0, 28, 24); MinimumSize = new Size(420, 0);
            Text = "GuardianGate";
            Anim.ScaleTree(this);

            var col = Ui.Column(400);
            col.Location = new Point(28, 26);
            var sign = new SignBox(_warn) { Margin = new Padding(0, 0, 0, 14) };
            var message = new Label { Text = text, AutoSize = true, MaximumSize = new Size(400, 0), Font = Ui.Body(11.5f), ForeColor = Ui.Fg, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 20), UseMnemonic = false };
            var row = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty, MinimumSize = new Size(400, 0) };
            Button Make(string label, DialogResult result, bool main)
            {
                var b = Ui.Button(label, main);
                if (main && _warn && result == DialogResult.Yes) { b.BackColor = Ui.Danger; b.ForeColor = Ui.OnDanger; }
                b.Margin = new Padding(8, 0, 0, 0);
                b.Click += (_, _) => { DialogResult = result; Close(); };
                return b;
            }
            var list = buttons switch
            {
                MessageBoxButtons.YesNoCancel => new[] { Make(yes ?? Txt.S("Yes", "Ja"), DialogResult.Yes, true), Make(no ?? Txt.S("No", "Nein"), DialogResult.No, false), Make(cancel ?? Txt.S("Cancel", "Abbrechen"), DialogResult.Cancel, false) },
                MessageBoxButtons.YesNo => new[] { Make(yes ?? Txt.S("Yes", "Ja"), DialogResult.Yes, true), Make(no ?? Txt.S("No", "Nein"), DialogResult.No, false) },
                MessageBoxButtons.OKCancel => new[] { Make(yes ?? "OK", DialogResult.OK, true), Make(cancel ?? Txt.S("Cancel", "Abbrechen"), DialogResult.Cancel, false) },
                _ => new[] { Make(yes ?? "OK", DialogResult.OK, true) },
            };
            row.Controls.AddRange(list); // right to left: the main button on the right
            col.Controls.AddRange(new Control[] { sign, message, row });
            Controls.Add(col);
            var first = list[Array.IndexOf(Results(buttons), DefaultFor(buttons, safe))];
            AcceptButton = first;
            var escape = buttons switch { MessageBoxButtons.YesNoCancel or MessageBoxButtons.OKCancel => DialogResult.Cancel, MessageBoxButtons.YesNo => DialogResult.No, _ => DialogResult.OK };
            KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = escape; Close(); } };
            Shown += (_, _) => { Anim.Run(this, 180, t => Opacity = t); first.Focus(); };
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            using var path = Anim.Rounded(new RectangleF(0, 0, Width, Height), DesignTokens.RadiusLarge);
            Region = new Region(path);
        }

        // A panel with the line of a question box (.sheet): the surface, and around it the stronger of the thin lines.
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Ui.Surface);
            Anim.Crisp(g);
            Anim.Plate(g, new RectangleF(0, 0, Width, Height), DesignTokens.RadiusLarge, null, Ui.BorderHover);
        }
    }

    // The sign: "?" for a question, "!" for a warning, drawn in dots on a small dark plate (the website's .note-ic).
    private sealed class SignBox : Control
    {
        private readonly bool _warn;
        public SignBox(bool warn)
        {
            _warn = warn;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = new Size(36, 36);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Anim.Crisp(g);
            Anim.Plate(g, new RectangleF(0, 0, Width, Height), DesignTokens.Radius, Ui.Panel, Ui.BorderHover);
            var sign = _warn ? "!" : "?";
            const float dot = 2f;
            var size = DotText.Measure(sign, dot);
            DotText.Draw(g, sign, dot, (Width - size.Width) / 2f, (Height - size.Height) / 2f, Ui.Dot);
        }
    }
}
