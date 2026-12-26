using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The look of every screen: dot-matrix. Black, white and one purple; titles and numbers in dots, labels in
// mono capitals, dot-grid cards and dot bars. See UiKit.cs for the controls.
internal static class Ui
{
    // With the Windows high-contrast setting on, the screens use the system colours instead of the palette.
    public static readonly bool HighContrast = ReadHighContrast();
    private static bool ReadHighContrast() { try { return SystemInformation.HighContrast; } catch (Exception) { return false; } }
    internal static Color For(bool highContrast, Color normal, Color system) => highContrast ? system : normal;

    // Dot-matrix: black, white and one purple accent.
    public static readonly Color Bg = For(HighContrast, Color.FromArgb(6, 6, 7), SystemColors.Window);              // the page
    public static readonly Color Surface = For(HighContrast, Color.FromArgb(17, 17, 19), SystemColors.Window);      // cards
    public static readonly Color Raised = For(HighContrast, Color.FromArgb(29, 29, 32), SystemColors.Control);       // dark buttons, fields
    public static readonly Color Border = For(HighContrast, Color.FromArgb(40, 40, 44), SystemColors.WindowText);       // cards
    public static readonly Color BorderHover = For(HighContrast, Color.FromArgb(78, 78, 84), SystemColors.Highlight);
    public static readonly Color Edge = For(HighContrast, Color.FromArgb(118, 118, 124), SystemColors.WindowText);      // fields, switches, dark buttons: 3:1 or more
    public static readonly Color EdgeHover = For(HighContrast, Color.FromArgb(160, 160, 166), SystemColors.Highlight);
    public static readonly Color Divider = For(HighContrast, Color.FromArgb(32, 32, 36), SystemColors.WindowText);
    public static readonly Color Fg = For(HighContrast, Color.FromArgb(242, 242, 242), SystemColors.WindowText);        // text
    public static readonly Color Muted = For(HighContrast, Color.FromArgb(150, 150, 156), SystemColors.WindowText);     // small text
    public static readonly Color Accent = For(HighContrast, Color.FromArgb(160, 118, 255), SystemColors.Highlight);      // the purple: focus, highlights
    public static readonly Color AccentSoft = For(HighContrast, Color.FromArgb(40, 30, 66), SystemColors.Window);
    public static readonly Color Good = For(HighContrast, Color.FromArgb(242, 242, 242), SystemColors.WindowText);
    public static readonly Color GoodSoft = For(HighContrast, Color.FromArgb(36, 36, 40), SystemColors.Window);
    public static readonly Color Warm = For(HighContrast, Color.FromArgb(160, 118, 255), SystemColors.Highlight);
    public static readonly Color WarmSoft = For(HighContrast, Color.FromArgb(40, 30, 66), SystemColors.Window);
    public static readonly Color Danger = For(HighContrast, Color.FromArgb(255, 107, 125), SystemColors.Highlight); // removing things
    public static readonly Color DangerSoft = For(HighContrast, Color.FromArgb(58, 22, 32), SystemColors.Window);
    public static readonly Color OnDanger = For(HighContrast, Color.FromArgb(6, 6, 7), SystemColors.HighlightText);        // dark text on the light danger fill
    public static readonly Color Deep = For(HighContrast, Color.FromArgb(0, 0, 0), SystemColors.Window);            // the full-screen notice
    public static readonly bool German = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";

    internal static readonly string Family = FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
    private static readonly string Heavy = FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Display Semib") ? "Segoe UI Variable Display Semib" : "Segoe UI Semibold";

    public static Font Body(float size = 10f, FontStyle style = FontStyle.Regular) => new(Family, size, style);
    private static readonly string MonoFamily = FontFamily.Families.Any(f => f.Name == "Cascadia Mono") ? "Cascadia Mono" : "Consolas";
    // The small capitals of the dot-matrix look: buttons, captions, tags.
    public static Font Mono(float size = 9f, FontStyle style = FontStyle.Bold) => new(MonoFamily, size, style);
    public static Font Display(float size) => new(Heavy, size, FontStyle.Regular);

    // Page titles in dots; smaller headings in mono capitals.
    public static Label Heading(string text, float size = 18f) => size >= 17f
        ? new DotLabel { Text = text, Dot = size * 0.15f, ForeColor = Fg, Margin = new Padding(0, 2, 0, 12), MaximumSize = new Size(CardWidth + 60, 0) }
        : new Label { Text = text.ToUpper(CultureInfo.CurrentCulture), AutoSize = true, Font = Mono(size * 0.82f), ForeColor = Fg, Margin = new Padding(0, 0, 0, 8), BackColor = Color.Transparent };

    public static Label Text(string text, float size = 10f, Color? color = null, int width = 580) => new()
    {
        Text = text, AutoSize = true, Font = Body(size), ForeColor = color ?? Muted, MaximumSize = new Size(width, 0),
        Margin = new Padding(0, 0, 0, 10), BackColor = Color.Transparent, UseMnemonic = false,
    };

    // A small grey caption above a group ("Morning" in the phone app): small, light, spaced.
    public static Label Caption(string text) => new()
    {
        Text = text.ToUpper(CultureInfo.CurrentCulture), AutoSize = true, Font = Mono(9f), ForeColor = Muted, Margin = new Padding(0, 4, 0, 6), BackColor = Color.Transparent,
    };

    // A pill button: white with dark text for the main action, dark glass for the others.
    public static Button Button(string text, bool primary = false)
    {
        var b = new RoundButton
        {
            Text = text.ToUpper(CultureInfo.CurrentCulture), AutoSize = true, Font = Mono(9.5f), Radius = 12,
            Padding = new Padding(18, 8, 18, 8), Margin = new Padding(0, 0, 10, 0), MinimumSize = new Size(0, 42),
            BackColor = primary ? Fg : Raised, ForeColor = primary ? Bg : Fg, UseVisualStyleBackColor = false,
        };
        return b;
    }

    public static FlowLayoutPanel Column(int width = 660) => new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, MaximumSize = new Size(width, 0), BackColor = Color.Transparent,
    };

    public static FlowLayoutPanel Row() => new()
    { FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 8) };

    // Every card on a page has the same width, so their edges line up.
    public const int CardWidth = 600;
    public const int CardPad = 22;

    // A glass card around some content (with a tone, a glowing one). A plain panel ignores Padding for its contents,
    // so the content is placed by hand.
    public static Panel Boxed(Control content, GlowTone? tone = null)
    {
        var card = new CardPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Tone = tone,
            Padding = new Padding(CardPad, 20, CardPad, 20), Margin = new Padding(0, 6, 0, 12), MinimumSize = new Size(CardWidth, 0),
        };
        content.Location = new Point(card.Padding.Left, card.Padding.Top);
        if (content is FlowLayoutPanel f) f.MaximumSize = new Size(CardWidth - CardPad * 2, 0);
        card.Controls.Add(content);
        return card;
    }

    // A small pill for actions inside a list row (Remove, Copy).
    public static Button SmallButton(string text, bool primary = false)
    {
        var b = Button(text, primary);
        b.Font = Mono(9f);
        b.Padding = new Padding(14, 2, 14, 2);
        b.MinimumSize = new Size(0, 32);
        b.Margin = new Padding(8, 0, 0, 0);
        return b;
    }

    // A quieter button for things that remove something.
    public static Button RemoveButton(string text)
    {
        var b = Button(text);
        b.ForeColor = Ui.Danger;
        return b;
    }

    public static Label Notice(string text, bool warning, int width = CardWidth) => new NoticeLabel
    {
        MaximumSize = new Size(width, 0), Text = text, AutoSize = true, Font = Body(10f), Padding = new Padding(32, 11, 16, 11),
        Tint = warning ? Warm : Accent, ForeColor = Fg, Margin = new Padding(0, 4, 0, 12),
    };

    // A small pill. ok = green, warn = amber, bad = red, info = violet.
    public static Label Tag(string text, string kind = "ok") => new PillLabel
    {
        Text = text.ToUpper(CultureInfo.CurrentCulture), AutoSize = true, Font = Mono(9f), Padding = new Padding(10, 5, 10, 5), Margin = new Padding(8, 0, 0, 0),
        Fill = kind switch { "warn" => WarmSoft, "bad" => DangerSoft, "info" => AccentSoft, _ => GoodSoft },
        ForeColor = kind switch { "warn" => Warm, "bad" => Ui.Danger, "info" => Accent, _ => Good },
    };

    // One row of a list: title (and a small line under it) on the left, something on the right, a faint line under it.
    public static Control ListRow(string title, string? small = null, params Control[] right)
    {
        var row = new ListRowPanel { Width = CardWidth - CardPad * 2 };
        var left = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = Padding.Empty };
        left.Controls.Add(new Label { Text = title, AutoSize = true, Font = Body(10.5f, FontStyle.Bold), ForeColor = Fg, Margin = Padding.Empty, MaximumSize = new Size(CardWidth - 230, 0), BackColor = Color.Transparent });
        if (!string.IsNullOrEmpty(small))
            left.Controls.Add(new Label { Text = small, AutoSize = true, Font = Body(9.5f), ForeColor = Muted, Margin = new Padding(0, 3, 0, 0), MaximumSize = new Size(CardWidth - 230, 0), BackColor = Color.Transparent });
        var side = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = Padding.Empty };
        side.Controls.AddRange(right);
        row.Controls.Add(left);
        row.Controls.Add(side);
        row.Lead = left; row.Side = side;
        return row;
    }

    // A check line ("Protection is on") as a list row with an OK or Check tag.
    public static Control CheckRow(bool ok, string text) =>
        ListRow(text, null, Tag(ok ? "OK" : Txt.S("Check", "Prüfen"), ok ? "ok" : "bad"));

    // Rows in one glass card.
    public static Control List(IEnumerable<Control> rows, int width = CardWidth, GlowTone? tone = null)
    {
        var list = rows.ToList();
        foreach (var r in list) if (r is ListRowPanel lr) lr.Width = width - CardPad * 2;
        if (list.LastOrDefault() is ListRowPanel last) last.LastRow = true;
        var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = Padding.Empty };
        col.Controls.AddRange(list.ToArray());
        var card = new CardPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Tone = tone, Padding = new Padding(CardPad, 6, CardPad, 6),
            Margin = new Padding(0, 6, 0, 12), MinimumSize = new Size(width, 0),
        };
        col.Location = new Point(CardPad, 6);
        card.Controls.Add(col);
        return card;
    }

    // Small windows (new account, add a child, other days, problem report): the same padding, a heading,
    // and Cancel on the left of the main button, as in the main windows.
    public static void Dialog(Form f, string title, Control body, Button main, Button cancel)
    {
        // Inside the app, like the question card: no Windows frame, rounded, the window behind dimmed.
        f.FormBorderStyle = FormBorderStyle.None; f.MaximizeBox = f.MinimizeBox = false; f.StartPosition = FormStartPosition.Manual;
        f.AutoSize = true; f.AutoSizeMode = AutoSizeMode.GrowAndShrink; f.BackColor = Surface; f.ForeColor = Fg; f.Font = Body(); f.Padding = new Padding(0, 0, 28, 24);
        f.ShowInTaskbar = false; f.Icon = Logo.Icon; f.KeyPreview = true;
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(f, true);
        Anim.ScaleTree(f);
        cancel.DialogResult = DialogResult.Cancel;
        var col = Column(560);
        col.Controls.AddRange(new Control[] { Heading(title, 13f), body });
        col.Location = new Point(28, 24);
        // Cancel on the left edge, the main button on the right edge
        var buttons = new Panel { Height = 44, BackColor = Color.Transparent, Margin = new Padding(0, 16, 0, 0) };
        buttons.Controls.Add(cancel); buttons.Controls.Add(main);
        col.Controls.Add(buttons);
        f.Controls.Add(col);
        f.AcceptButton = main; f.CancelButton = cancel;
        Form? veil = null;
        f.Load += (_, _) =>
        {
            var w = Math.Max(Anim.S(360), col.Controls.Cast<Control>().Where(c => c != buttons).Max(c => c.PreferredSize.Width));
            buttons.Width = w;
            cancel.Location = new Point(0, 0);
            main.Location = new Point(w - main.Width, 0);
            var owner = f.Owner;
            if (owner != null && owner.Visible)
            {
                veil = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, BackColor = Color.Black, Opacity = 0.55, Bounds = owner.Bounds };
                veil.Show(owner);
            }
            var area = owner?.Bounds ?? Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
            f.Location = new Point(area.X + (area.Width - f.Width) / 2, area.Y + (area.Height - f.Height) / 2);
        };
        f.FormClosed += (_, _) => { if (veil != null) { var o = veil.Owner; veil.Close(); veil.Dispose(); o?.Activate(); } };
        f.SizeChanged += (_, _) => { using var path = Anim.Rounded(new RectangleF(0, 0, f.Width, f.Height), 20); f.Region = new Region(path); };
        f.Paint += (_, e) => { e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, f.Width - 1, f.Height - 1), 20); using var pen = new Pen(BorderHover); e.Graphics.DrawPath(pen, path); };
    }
    public static string Day(DayOfWeek d) => German
        ? new[] { "Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag" }[(int)d]
        : d.ToString();
}

// Time and bedtime for each day of the week, the web filter, and dates with other rules.
// Used by the setup wizard and the settings window.
internal sealed class RulesEditor : FlowLayoutPanel
{
    private readonly Field _name = new(260);
    private readonly ChoiceBox[] _time = new ChoiceBox[7];
    private readonly Toggle[] _bedOn = new Toggle[7];
    private readonly ChoiceBox[] _bedFrom = new ChoiceBox[7];
    private readonly ChoiceBox[] _bedTo = new ChoiceBox[7];
    private readonly Toggle _webOn = new() { Text = Txt.S("Filter websites in Edge and Chrome", "Webseiten in Edge und Chrome filtern") };
    private readonly Toggle _safeSearch = new() { Text = Txt.S("Safe search on Google, Bing and YouTube", "Sichere Suche bei Google, Bing und YouTube") };
    private readonly Toggle _noPrivate = new() { Text = Txt.S("No private or incognito windows", "Keine privaten oder Inkognito-Fenster") };
    private readonly Field _blocked = new(Ui.CardWidth - Ui.CardPad * 2 - 4, multiline: true, height: 96);
    private readonly Field _only = new(Ui.CardWidth - Ui.CardPad * 2 - 4, multiline: true, height: 96) { Visible = false };
    private readonly Radio _modeBlock = new() { Checked = true, Text = Txt.S("Block these sites", "Diese Seiten sperren") };
    private readonly Radio _modeOnly = new() { Text = Txt.S("Allow only these sites", "Nur diese Seiten erlauben") };
    private readonly Label _listHint = Ui.Text("", 9.5f, null, Ui.CardWidth - 40);
    private readonly FlowLayoutPanel _exceptionRows = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 6) };
    private List<DayException> _exceptionList = new();

    // Times of day in 15-minute steps.
    // A stored value between the steps (from a phone or gg) is added, so loading and saving never changes it.
    public static IEnumerable<(string, int)> Times(int? stored = null) =>
        Enumerable.Range(0, 96).Select(i => i * 15).Concat(stored is int v && v is >= 0 and < 24 * 60 && v % 15 != 0 ? new[] { v } : Array.Empty<int>())
            .Order().Select(m => ($"{m / 60:00}:{m % 60:00}", m));
    public static IEnumerable<(string, int)> Durations(int? stored = null) =>
        (stored is int v ? WeekModel.ChoicesWith(v) : WeekModel.MinuteChoices).Select(m => (WeekModel.Format(m, Ui.German), m));

    // The message for a week that cannot be saved as it is, or null.
    public string? Problem() => GetWeek().Any(ScheduleText.EqualBedtime)
        ? Txt.S("A bedtime cannot start and end at the same time. Change From or To.", "Eine Schlafenszeit kann nicht zur selben Zeit beginnen und enden. Ändere Von oder Bis.")
        : null;

    // The web rules from the screen: "block" keeps the allowed list aside (KeptOnlyAllowed) instead of deleting it.
    public static WebFilterSettings WebFrom(WebFilterSettings cur, bool on, bool safeSearch, bool noPrivate, List<string> blocked, List<string> only, bool onlyMode) =>
        cur with
        {
            On = on, SafeSearch = safeSearch, NoPrivateWindows = noPrivate, Blocked = blocked,
            OnlyAllowed = onlyMode ? only : new List<string>(),
            KeptOnlyAllowed = !onlyMode && only.Count > 0 ? only : null,
        };

    // The line under the weekly plan, with an example taken from the plan itself.
    private readonly Label _midnightNote = Ui.Text("", 9f, null, Ui.CardWidth - 40);
    private void UpdateMidnightNote()
    {
        var rule = Txt.S("A bedtime past midnight belongs to the evening it starts on.", "Eine Schlafenszeit über Mitternacht gehört zum Abend, an dem sie beginnt.");
        _midnightNote.Text = MidnightExample(GetWeek(), Ui.German) is { } example ? rule + " " + example : rule;
    }

    // "Friday 22:30 to 08:00 also covers Saturday morning." for the first day whose bedtime goes past midnight; null when none does.
    internal static string? MidnightExample(DayRule[] week, bool german)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo(german ? "de-DE" : "en-US");
        for (var i = 0; i < week.Length; i++)
        {
            var d = week[i];
            if (!d.BedtimeOn || !d.CrossesMidnight) continue;
            var day = culture.DateTimeFormat.GetDayName(ScheduleText.WeekOrder[i]);
            var next = culture.DateTimeFormat.GetDayName(ScheduleText.WeekOrder[(i + 1) % 7]);
            return german ? $"{day} {d.Start:HH\\:mm} bis {d.End:HH\\:mm} gilt auch {next}morgen." : $"{day} {d.Start:HH\\:mm} to {d.End:HH\\:mm} also covers {next} morning.";
        }
        return null;
    }

    public RulesEditor()
    {
        FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoSize = true; BackColor = Color.Transparent;

        // Name and presets
        var nameRow = Ui.Row();
        nameRow.Controls.Add(new Label { Text = Txt.S("Name", "Name"), AutoSize = true, Font = Ui.Body(10f, FontStyle.Bold), ForeColor = Ui.Fg, Padding = new Padding(0, 9, 12, 0) });
        nameRow.Controls.Add(_name);
        Controls.Add(nameRow);
        var presets = Ui.Row();
        presets.Controls.Add(new Label { Text = Txt.S("Start from:", "Vorlage:"), AutoSize = true, ForeColor = Ui.Muted, Font = Ui.Body(), Padding = new Padding(0, 10, 8, 0) });
        foreach (var pr in Presets.All)
        {
            var b = Ui.Button(Ui.German ? pr.German : pr.English);
            b.Click += (_, _) => SetWeek(Presets.Week(pr));
            presets.Controls.Add(b);
        }
        presets.Margin = new Padding(0, 0, 0, 14);
        Controls.Add(presets);

        // Week
        var week = Ui.Column(Ui.CardWidth - Ui.CardPad * 2);
        week.Controls.Add(Ui.Heading(Txt.S("Weekly plan", "Wochenplan"), 13f));
        var grid = new TableLayoutPanel { ColumnCount = 5, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 4) };
        foreach (var head in new[] { "", Txt.S("Time a day", "Zeit pro Tag"), Txt.S("Bedtime", "Schlafenszeit"), Txt.S("from", "von"), Txt.S("to", "bis") })
            grid.Controls.Add(new Label { Text = head, AutoSize = true, ForeColor = Ui.Muted, Font = Ui.Body(9f), Margin = new Padding(0, 0, 4, 4) });
        for (var i = 0; i < 7; i++)
        {
            var idx = i;
            _time[i] = new ChoiceBox(130); _time[i].SetItems(Durations());
            _bedOn[i] = new Toggle { Margin = new Padding(6, 4, 6, 0) };
            _bedFrom[i] = new ChoiceBox(88); _bedFrom[i].SetItems(Times());
            _bedTo[i] = new ChoiceBox(88); _bedTo[i].SetItems(Times());
            _bedOn[i].CheckedChanged += (_, _) => _bedFrom[idx].Enabled = _bedTo[idx].Enabled = _bedOn[idx].Checked;
            grid.Controls.Add(new Label { Text = Ui.Day(ScheduleText.WeekOrder[i]), AutoSize = true, Font = Ui.Body(10f, FontStyle.Bold), ForeColor = Ui.Fg, Margin = new Padding(0, 9, 14, 0) });
            foreach (var c in new Control[] { _time[i], _bedOn[i], _bedFrom[i], _bedTo[i] }) { c.Margin = new Padding(c.Margin.Left, 3, 8, 3); grid.Controls.Add(c); }
        }
        week.Controls.Add(grid);
        var copy = new LinkLabel { Text = Txt.S("Copy Monday to Tuesday–Thursday", "Montag für Dienstag bis Donnerstag übernehmen"), AutoSize = true, LinkColor = Ui.Accent, ActiveLinkColor = Ui.Warm, Margin = new Padding(0, 8, 0, 4) };
        copy.LinkClicked += (_, _) => { var w = GetWeek(); SetWeek(new[] { w[0], w[0], w[0], w[0], w[4], w[5], w[6] }); };
        week.Controls.Add(copy);
        week.Controls.Add(_midnightNote);
        UpdateMidnightNote();
        for (var i = 0; i < 7; i++)
        {
            _bedOn[i].CheckedChanged += (_, _) => UpdateMidnightNote();
            _bedFrom[i].SelectedIndexChanged += (_, _) => UpdateMidnightNote();
            _bedTo[i].SelectedIndexChanged += (_, _) => UpdateMidnightNote();
        }
        Controls.Add(Ui.Boxed(week));

        // Web
        var web = Ui.Column(Ui.CardWidth - Ui.CardPad * 2);
        web.Controls.Add(Ui.Heading(Txt.S("Websites", "Webseiten"), 13f));
        web.Controls.AddRange(new Control[] { _webOn, _safeSearch, _noPrivate });
        var mode = Ui.Row(); mode.Margin = new Padding(0, 8, 0, 2);
        mode.Controls.AddRange(new Control[] { _modeBlock, _modeOnly });
        web.Controls.AddRange(new Control[] { mode, _listHint, _blocked, _only });
        _modeOnly.CheckedChanged += (_, _) => ShowListMode();
        _webOn.CheckedChanged += (_, _) => EnableWeb(_webOn.Checked);
        ShowListMode();
        Controls.Add(Ui.Boxed(web));

        // Days with other rules
        var ex = Ui.Column(Ui.CardWidth - Ui.CardPad * 2);
        ex.Controls.Add(Ui.Heading(Txt.S("Days with other rules", "Tage mit anderen Regeln"), 13f));
        ex.Controls.Add(Ui.Text(Txt.S("Holidays, birthdays or an exam day. These dates replace the weekly plan.",
                                      "Ferien, Geburtstage oder ein Prüfungstag. Diese Tage ersetzen den Wochenplan."), 9.5f));
        ex.Controls.Add(_exceptionRows);
        var add = Ui.Button(Txt.S("+ Add days", "+ Tage hinzufügen"));
        add.Click += (_, _) => AddException();
        ex.Controls.Add(add);
        Controls.Add(Ui.Boxed(ex));
    }

    private void EnableWeb(bool on) =>
        _safeSearch.Enabled = _noPrivate.Enabled = _blocked.Enabled = _only.Enabled = _modeBlock.Enabled = _modeOnly.Enabled = on;

    private void ShowListMode()
    {
        var only = _modeOnly.Checked;
        _blocked.Visible = !only; _only.Visible = only;
        _listHint.Text = only
            ? Txt.S("Allowed sites, one per line. Everything else is blocked. Only Edge and Chrome follow these rules. Other browsers are not limited.",
                    "Erlaubte Seiten, eine pro Zeile. Alles andere ist gesperrt. Nur Edge und Chrome halten sich an diese Regeln. Andere Browser sind nicht begrenzt.")
            : Txt.S("Blocked sites, one per line (subdomains are included). Only Edge and Chrome follow these rules. Other browsers are not limited.",
                    "Gesperrte Seiten, eine pro Zeile (Unterseiten zählen mit). Nur Edge und Chrome halten sich an diese Regeln. Andere Browser sind nicht begrenzt.");
    }

    private static readonly char[] SiteSeparators = { ',', ';', '\n', '\r', ' ' };
    private static List<string> Sites(Field f) => WebFilterPolicy.CleanList(f.Box.Text.Split(SiteSeparators, StringSplitOptions.RemoveEmptyEntries));

    public string ChildName => _name.Box.Text.Trim();

    public void Load(ChildLink link)
    {
        _name.Box.Text = link.ChildName;
        SetWeek(WeekModel.FromLink(link));
        var w = link.Web ?? new WebFilterSettings();
        _webOn.Checked = w.On; _safeSearch.Checked = w.SafeSearch; _noPrivate.Checked = w.NoPrivateWindows;
        _blocked.Box.Text = string.Join(Environment.NewLine, w.Blocked ?? new());
        _only.Box.Text = string.Join(Environment.NewLine, w.OnlyAllowed is { Count: > 0 } ? w.OnlyAllowed : w.KeptOnlyAllowed ?? new());
        _modeOnly.Checked = (w.OnlyAllowed?.Count ?? 0) > 0;
        _modeBlock.Checked = !_modeOnly.Checked;
        ShowListMode();
        EnableWeb(w.On);
        _exceptionList = ScheduleText.Tidy(link.Exceptions ?? new(), DateOnly.FromDateTime(Preview.Now));
        ShowExceptions();
    }

    // The edited link. Anything this screen does not show (lock, extra time, "no bedtime tonight") is kept.
    public ChildLink Apply(ChildLink link)
    {
        var name = ChildName.Length > 0 ? ChildName : link.ChildName;
        var cur = link.Web ?? new WebFilterSettings();
        // Both lists are kept; "only these sites" is in force while that mode is chosen and its list is not empty.
        var web = WebFrom(cur, _webOn.Checked, _safeSearch.Checked, _noPrivate.Checked, Sites(_blocked), Sites(_only), _modeOnly.Checked);
        return WeekModel.ToLink(link, GetWeek()) with { ChildName = name, Web = web, Exceptions = _exceptionList.Count == 0 ? null : _exceptionList.ToList() };
    }

    private void SetWeek(DayRule[] days)
    {
        for (var i = 0; i < 7; i++)
        {
            var from = days[i].Start.Hour * 60 + days[i].Start.Minute;
            var to = days[i].End.Hour * 60 + days[i].End.Minute;
            _time[i].SetItems(Durations(days[i].LimitMinutes)); _time[i].SelectValue(days[i].LimitMinutes);
            _bedOn[i].Checked = days[i].BedtimeOn;
            _bedFrom[i].SetItems(Times(from)); _bedFrom[i].SelectValue(from);
            _bedTo[i].SetItems(Times(to)); _bedTo[i].SelectValue(to);
            _bedFrom[i].Enabled = _bedTo[i].Enabled = days[i].BedtimeOn;
        }
    }

    private static TimeOnly At(ChoiceBox c) => new(c.SelectedValue / 60, c.SelectedValue % 60);

    private DayRule[] GetWeek() => Enumerable.Range(0, 7).Select(i => new DayRule(_time[i].SelectedValue, _bedOn[i].Checked, At(_bedFrom[i]), At(_bedTo[i]))).ToArray();

    private void ShowExceptions()
    {
        _exceptionRows.SuspendLayout();
        _exceptionRows.Controls.Clear();
        if (_exceptionList.Count == 0) _exceptionRows.Controls.Add(Ui.Text(Txt.S("None planned.", "Keine geplant."), 10f, Ui.Muted));
        var rows = new List<Control>();
        // In the order they were added: where two overlap, the later one counts, and the rows say so.
        var standings = Standings(_exceptionList);
        foreach (var (e, i) in _exceptionList.ToList().Select((e, i) => (e, i)))
        {
            var when = Txt.DateRange(e.From, e.To);
            var what = $"{WeekModel.Format(e.Rule.LimitMinutes, Ui.German)} · " + (e.Rule.BedtimeOn ? $"{e.Rule.Start:HH\\:mm}–{e.Rule.End:HH\\:mm}" : Txt.S("no bedtime", "keine Schlafenszeit"));
            var mark = standings[i] switch
            {
                ExceptionStanding.Counts => Txt.S("counts where it overlaps an earlier one", "gilt, wo es sich mit einem früheren überschneidet"),
                ExceptionStanding.PartlyReplaced => Txt.S("partly replaced by a later one", "teils durch ein späteres ersetzt"),
                ExceptionStanding.Replaced => Txt.S("replaced by a later one, does not count", "durch ein späteres ersetzt, gilt nicht"),
                _ => null,
            };
            if (mark != null) what += " · " + mark;
            var remove = Ui.SmallButton(Txt.S("Remove", "Entfernen"));
            remove.ForeColor = Ui.Danger;
            var item = e;
            remove.Click += (_, _) => { _exceptionList.Remove(item); ShowExceptions(); };
            rows.Add(Ui.ListRow(e.Note != null ? $"{when}  ·  {e.Note}" : when, what, remove));
        }
        if (rows.Count > 0)
        {
            if (rows[^1] is ListRowPanel last) last.LastRow = true;
            foreach (var r in rows) _exceptionRows.Controls.Add(r);
        }        _exceptionRows.ResumeLayout();
    }

    private void AddException()
    {
        using var dlg = new ExceptionDialog(GetWeek()[0]);
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
        if (_exceptionList.Count >= ScheduleText.MaxExceptions) return;
        _exceptionList = Added(_exceptionList, dlg.Result!);
        ShowExceptions();
    }

    // A new exception goes last: the one added last counts where days overlap (RuleEngine.RuleFor), so the list
    // must keep that order. It used to be sorted by date here, which changed which one counted.
    internal static List<DayException> Added(List<DayException> list, DayException e) => list.Append(e).ToList();

    internal enum ExceptionStanding { Alone, Counts, PartlyReplaced, Replaced }

    // For each exception, in list order: replaced (on every day or some days) by one added later, counting over an
    // earlier one where they overlap, or on its own.
    internal static ExceptionStanding[] Standings(IReadOnlyList<DayException> list)
    {
        static bool Overlap(DayException a, DayException b) => a.From <= b.To && b.From <= a.To;
        var result = new ExceptionStanding[list.Count];
        for (var i = 0; i < list.Count; i++)
        {
            var e = list[i];
            var later = list.Skip(i + 1).Where(x => Overlap(x, e)).ToList();
            if (later.Count > 0)
            {
                var all = true;
                for (var d = e.From; d <= e.To && all; d = d.AddDays(1)) all = later.Any(x => x.From <= d && d <= x.To);
                result[i] = all ? ExceptionStanding.Replaced : ExceptionStanding.PartlyReplaced;
            }
            else result[i] = list.Take(i).Any(x => Overlap(x, e)) ? ExceptionStanding.Counts : ExceptionStanding.Alone;
        }
        return result;
    }
}

internal sealed class ExceptionDialog : Form
{
    // Dates as the same rounded choice fields as the rest (today and the next 12 months), not the Windows date picker.
    private readonly ChoiceBox _from = new(190);
    private readonly ChoiceBox _to = new(190);
    private readonly ChoiceBox _time = new(160);
    private readonly Toggle _bed = new() { Text = Txt.S("Bedtime", "Schlafenszeit") };
    private readonly ChoiceBox _bedFrom = new(88);
    private readonly ChoiceBox _bedTo = new(88);
    private readonly Field _note = new(300);
    private readonly Label _error = Ui.Text("", 9.5f, Ui.Danger);
    public DayException? Result { get; private set; }

    public ExceptionDialog(DayRule start)
    {
        Text = Txt.S("Days with other rules", "Tage mit anderen Regeln");
        _note.Box.MaxLength = 60;

        var today = Preview.Now.Date; // today; the sample day while pictures are taken
        var dates = Enumerable.Range(0, ScheduleText.MaxExceptionDays).Select(i => (Txt.Date(DateOnly.FromDateTime(today.AddDays(i))), i)).ToList();
        _from.SetItems(dates); _from.SelectedIndex = 0;
        _to.SetItems(dates); _to.SelectedIndex = 0;
        _from.SelectedIndexChanged += (_, _) => { if (_to.SelectedValue < _from.SelectedValue) _to.SelectValue(_from.SelectedValue); };
        var startFrom = start.Start.Hour * 60 + start.Start.Minute;
        var startTo = start.End.Hour * 60 + start.End.Minute;
        _time.SetItems(RulesEditor.Durations(start.LimitMinutes)); _time.SelectValue(start.LimitMinutes);
        _bedFrom.SetItems(RulesEditor.Times(startFrom)); _bedFrom.SelectValue(startFrom);
        _bedTo.SetItems(RulesEditor.Times(startTo)); _bedTo.SelectValue(startTo);
        _bed.Checked = start.BedtimeOn;
        _bed.CheckedChanged += (_, _) => _bedFrom.Enabled = _bedTo.Enabled = _bed.Checked;

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Color.Transparent };
        void Add(string label, params Control[] cs)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Muted, Font = Ui.Body(9.5f, FontStyle.Bold), Margin = new Padding(0, 12, 16, 0) });
            var row = Ui.Row(); row.Margin = new Padding(0, 3, 0, 3); row.Controls.AddRange(cs); table.Controls.Add(row);
        }
        Add(Txt.S("From", "Von"), _from);
        Add(Txt.S("To", "Bis"), _to);
        Add(Txt.S("Time that day", "Zeit an dem Tag"), _time);
        Add("", _bed, _bedFrom, _bedTo);
        Add(Txt.S("Note", "Notiz"), _note);

        var ok = Ui.Button(Txt.S("Add", "Hinzufügen"), primary: true);
        var cancel = Ui.Button(Txt.S("Cancel", "Abbrechen"));
        ok.Click += (_, _) =>
        {
            var from = DateOnly.FromDateTime(today.AddDays(_from.SelectedValue));
            var to = DateOnly.FromDateTime(today.AddDays(_to.SelectedValue));
            if (to < from) { _error.Text = Txt.S("The last day is before the first.", "Der letzte Tag liegt vor dem ersten."); return; }
            if (to.DayNumber - from.DayNumber >= ScheduleText.MaxExceptionDays) { _error.Text = Txt.S("At most one year.", "Höchstens ein Jahr."); return; }
            if (to < DateOnly.FromDateTime(Preview.Now.Date)) { _error.Text = Txt.S("These days are already over.", "Diese Tage sind schon vorbei."); return; }
            var rule = new DayRule(_time.SelectedValue, _bed.Checked, new TimeOnly(_bedFrom.SelectedValue / 60, _bedFrom.SelectedValue % 60), new TimeOnly(_bedTo.SelectedValue / 60, _bedTo.SelectedValue % 60));
            if (ScheduleText.EqualBedtime(rule)) { _error.Text = Txt.S("A bedtime cannot start and end at the same time.", "Eine Schlafenszeit kann nicht zur selben Zeit beginnen und enden."); return; }
            var note = _note.Box.Text.Trim();
            Result = new DayException(from, to, rule, note.Length == 0 ? null : note);
            DialogResult = DialogResult.OK;
        };
        var column = Ui.Column(520);
        column.Controls.AddRange(new Control[]
        {
            Ui.Text(Txt.S("Holidays, a birthday, a school trip: these days use their own time and bedtime.", "Ferien, ein Geburtstag, ein Ausflug: An diesen Tagen gelten eigene Zeit und Schlafenszeit."), 10f, Ui.Muted, 500),
            table, _error,
        });
        Ui.Dialog(this, Text, column, ok, cancel);
    }
}
