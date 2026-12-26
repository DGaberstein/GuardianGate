using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The look of every screen is the website's (design/gg.css): an LED dot display on near-black, white dots, one
// purple. The colours, sizes and fonts come from DesignTokens, which is made from that stylesheet. See UiKit.cs for
// the controls.
internal static class Ui
{
    // With the Windows high-contrast setting on, the screens use the system colours instead of the palette.
    public static readonly bool HighContrast = ReadHighContrast();
    private static bool ReadHighContrast() { try { return SystemInformation.HighContrast; } catch (Exception) { return false; } }
    internal static Color For(bool highContrast, Color normal, Color system) => highContrast ? system : normal;

    // Every colour is a token of the stylesheet. The three lines are white at the stylesheet's strengths.
    public static readonly Color Bg = For(HighContrast, DesignTokens.Bg, SystemColors.Window);               // --bg: the page
    public static readonly Color Surface = For(HighContrast, DesignTokens.Surface, SystemColors.Window);     // --surface: panels
    public static readonly Color Raised = For(HighContrast, DesignTokens.Raised, SystemColors.Control);      // --raised: a status, a pressed panel
    public static readonly Color RaisedHi = For(HighContrast, DesignTokens.RaisedHi, SystemColors.Control);  // --raised-hi: a switch that is off, the line of a menu under the pointer
    public static readonly Color Panel = For(HighContrast, DesignTokens.Deep, SystemColors.Window);          // --deep: the panel of a button and of a field; the dark letters on a light panel
    public static readonly Color Screen = For(HighContrast, DesignTokens.Screen, SystemColors.Window);       // --screen: the full-screen notice, the veil behind a question
    public static readonly Color Border = For(HighContrast, Color.FromArgb(DesignTokens.LineAlpha, Color.White), SystemColors.WindowText);        // --line: the edge of a panel
    public static readonly Color BorderHover = For(HighContrast, Color.FromArgb(DesignTokens.Line2Alpha, Color.White), SystemColors.WindowText);  // --line2: the edge of a button, a status, a question
    public static readonly Color BorderStrong = For(HighContrast, Color.FromArgb(DesignTokens.Line3Alpha, Color.White), SystemColors.Highlight);  // --line3: the edge of what is pointed at
    public static readonly Color Edge = For(HighContrast, DesignTokens.Edge, SystemColors.WindowText);       // --edge: fields, switches, choices: 3:1 or more
    public static readonly Color EdgeHover = For(HighContrast, DesignTokens.EdgeHi, SystemColors.Highlight); // --edge-hi: the same edge while it is pointed at
    public static readonly Color Divider = For(HighContrast, Color.FromArgb(DesignTokens.LineAlpha, Color.White), SystemColors.WindowText);       // --line: a plain dividing line
    public static readonly Color Fg = For(HighContrast, DesignTokens.Ink, SystemColors.WindowText);          // --ink: titles, labels, what is chosen
    public static readonly Color BodyFg = For(HighContrast, DesignTokens.Text, SystemColors.WindowText);     // --text: running text
    public static readonly Color Muted = For(HighContrast, DesignTokens.Soft, SystemColors.WindowText);      // --soft: small text
    public static readonly Color Accent = For(HighContrast, DesignTokens.Accent, SystemColors.Highlight);    // --accent: the purple
    public static readonly Color AccentHi = For(HighContrast, DesignTokens.AccentHi, SystemColors.Highlight); // --accent-hi: the focus ring, links
    public static readonly Color Good = For(HighContrast, DesignTokens.Good, SystemColors.WindowText);       // --good, --warm and --bad are for the lamp of a status and for errors
    public static readonly Color Warm = For(HighContrast, DesignTokens.Warm, SystemColors.Highlight);        // --warm
    public static readonly Color Danger = For(HighContrast, DesignTokens.Bad, SystemColors.Highlight);       // --bad: removing things, errors
    public static readonly Color OnDanger = For(HighContrast, DesignTokens.Deep, SystemColors.HighlightText); // the dark letters on the danger fill
    public static readonly Color Dot = For(HighContrast, Color.White, SystemColors.WindowText);              // a lit dot: words in dots, the bar (the stylesheet writes #fff)
    public static readonly bool German = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";

    // White at a strength from 0 to 255, as the stylesheet's rules write their dots and lines (rgba(255, 255, 255, .3)).
    internal static Color White(int alpha) => For(HighContrast, Color.FromArgb(alpha, Color.White), SystemColors.WindowText);

    // The first font of a list that is on this PC (the last one of the list when none is).
    internal static string FirstInstalled(IReadOnlyList<string> wanted, Func<string, bool> installed) => wanted.FirstOrDefault(installed) ?? wanted[^1];
    private static readonly HashSet<string> Installed = new(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);

    // The website's two fonts when they are installed, else the next ones of the stylesheet's lists: Segoe UI for
    // the text, Cascadia Mono or Consolas for codes.
    internal static readonly string Family = FirstInstalled(DesignTokens.BodyFonts, Installed.Contains);
    private static readonly string MonoFamily = FirstInstalled(DesignTokens.MonoFonts, Installed.Contains);

    public static Font Body(float size = 10f, FontStyle style = FontStyle.Regular) => new(Family, size, style);
    // Codes, what is typed into a field, and the problem report are in the mono font, as on the website.
    public static Font Mono(float size = 9f, FontStyle style = FontStyle.Bold) => new(MonoFamily, size, style);
    // Names and questions: the body font in bold.
    public static Font Display(float size) => new(Family, size, FontStyle.Bold);

    // Page titles are drawn in dots; the smaller headings of a panel are plain bold letters.
    public static Label Heading(string text, float size = 18f) => size >= 17f
        ? new DotLabel { Text = text, Dot = size * 0.13f, ForeColor = Dot, Margin = new Padding(0, 2, 0, 12), MaximumSize = new Size(CardWidth + 60, 0) }
        : new Label { Text = text, AutoSize = true, Font = Body(Math.Max(9.75f, size * 0.8f), FontStyle.Bold), ForeColor = Fg, Margin = new Padding(0, 0, 0, 8), BackColor = Color.Transparent, UseMnemonic = false };

    // Running text is --text; the small lines (hints, notes) are --soft.
    public static Label Text(string text, float size = 10f, Color? color = null, int width = 580) => new()
    {
        Text = text, AutoSize = true, Font = Body(size), ForeColor = color ?? (size >= 10.5f ? BodyFg : Muted), MaximumSize = new Size(width, 0),
        Margin = new Padding(0, 0, 0, 10), BackColor = Color.Transparent, UseMnemonic = false,
    };

    // A small label above a group ("This week"): bold, soft, in plain letters (.lbl).
    public static Label Caption(string text) => new()
    {
        Text = text, AutoSize = true, Font = Body(9.75f, FontStyle.Bold), ForeColor = Muted, Margin = new Padding(0, 4, 0, 6), BackColor = Color.Transparent, UseMnemonic = false,
    };

    // A button (.btn): a dark dot panel with a thin edge; the one main action is the light panel with dark letters.
    public static Button Button(string text, bool primary = false) => new RoundButton
    {
        Text = text, AutoSize = true, Font = Body(10.5f, FontStyle.Bold),
        Padding = new Padding(18, 8, 18, 8), Margin = new Padding(0, 0, 10, 0), MinimumSize = new Size(0, 48),
        BackColor = primary ? Fg : Panel, ForeColor = primary ? Panel : Fg, UseVisualStyleBackColor = false,
    };

    public static FlowLayoutPanel Column(int width = 660) => new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, MaximumSize = new Size(width, 0), BackColor = Color.Transparent,
    };

    public static FlowLayoutPanel Row() => new()
    { FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 8) };

    // Every card on a page has the same width, so their edges line up.
    public const int CardWidth = 600;
    public const int CardPad = 22;

    // A panel around some content (with a tone, a display with its dot field). A plain panel ignores Padding for its
    // contents, so the content is placed by hand.
    public static Panel Boxed(Control content, GlowTone? tone = null)
    {
        var card = new CardPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Tone = tone,
            Padding = new Padding(CardPad, 20, CardPad, 20), Margin = new Padding(0, 6, 0, 12), MinimumSize = new Size(CardWidth, 0),
        };
        content.Margin = Padding.Empty; // so every card is exactly as wide as the others
        content.Location = new Point(card.Padding.Left, card.Padding.Top);
        if (content is FlowLayoutPanel f) f.MaximumSize = new Size(CardWidth - CardPad * 2, 0);
        card.Controls.Add(content);
        return card;
    }

    // A smaller button for actions inside a list row (Remove, Copy).
    public static Button SmallButton(string text, bool primary = false)
    {
        var b = Button(text, primary);
        b.Font = Body(9.75f, FontStyle.Bold);
        b.Padding = new Padding(12, 2, 12, 2);
        b.MinimumSize = new Size(0, 36);
        b.Margin = new Padding(8, 0, 0, 0);
        return b;
    }

    // A button for things that remove something: red letters on the dark panel (.btn-danger).
    public static Button RemoveButton(string text)
    {
        var b = Button(text);
        b.ForeColor = Ui.Danger;
        return b;
    }

    // A note set apart by a frame of dots: a purple lamp for information, an orange one for a warning.
    public static Label Notice(string text, bool warning, int width = CardWidth) => new NoticeLabel
    {
        MaximumSize = new Size(width, 0), Text = text, AutoSize = true, Font = Body(10f), Padding = new Padding(36, 13, 18, 13),
        Tint = warning ? Warm : Accent, ForeColor = BodyFg, Margin = new Padding(0, 4, 0, 12),
    };

    // A status (.state): a small plate with a lamp. ok = green, warn = orange, bad = red, info = purple.
    public static Label Tag(string text, string kind = "ok") => new PillLabel
    {
        Text = text, AutoSize = true, Font = Body(9.75f, FontStyle.Bold), ForeColor = Fg, Padding = new Padding(12 + PillLabel.LampRoom, 6, 12, 6), Margin = new Padding(8, 0, 0, 0),
        Lamp = kind switch { "warn" => Warm, "bad" => Ui.Danger, "info" => Accent, _ => Good },
    };

    // One row of a list: title (and a small line under it) on the left, something on the right, the dotted line under it.
    public static Control ListRow(string title, string? small = null, params Control[] right)
    {
        var row = new ListRowPanel { Width = CardWidth - CardPad * 2 };
        var left = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = Padding.Empty };
        left.Controls.Add(new Label { Text = title, AutoSize = true, Font = Body(10.5f, FontStyle.Bold), ForeColor = Fg, Margin = Padding.Empty, MaximumSize = new Size(CardWidth - 230, 0), BackColor = Color.Transparent, UseMnemonic = false });
        if (!string.IsNullOrEmpty(small))
            left.Controls.Add(new Label { Text = small, AutoSize = true, Font = Body(9.5f), ForeColor = Muted, Margin = new Padding(0, 3, 0, 0), MaximumSize = new Size(CardWidth - 230, 0), BackColor = Color.Transparent, UseMnemonic = false });
        var side = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = Padding.Empty };
        side.Controls.AddRange(right);
        row.Controls.Add(left);
        row.Controls.Add(side);
        row.Lead = left; row.Side = side;
        return row;
    }

    // A check line ("Protection is on") as a list row with an OK or Check status.
    public static Control CheckRow(bool ok, string text) =>
        ListRow(text, null, Tag(ok ? "OK" : Txt.S("Check", "Prüfen"), ok ? "ok" : "bad"));

    // Rows in one panel.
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
        // Inside the app, like the question card: no Windows frame, a panel with a thin line, the window behind it
        // under a dark veil (the web pages' .sheet over .veil).
        f.FormBorderStyle = FormBorderStyle.None; f.MaximizeBox = f.MinimizeBox = false; f.StartPosition = FormStartPosition.Manual;
        f.AutoSize = true; f.AutoSizeMode = AutoSizeMode.GrowAndShrink; f.BackColor = Surface; f.ForeColor = Fg; f.Font = Body(); f.Padding = new Padding(0, 0, 28, 24);
        f.ShowInTaskbar = false; f.Icon = Logo.Icon; f.KeyPreview = true;
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(f, true);
        Anim.ScaleTree(f);
        cancel.DialogResult = DialogResult.Cancel;
        var col = Column(560);
        col.Controls.AddRange(new Control[] { Heading(title, 16f), body });
        col.Location = new Point(28, 24);
        // Cancel on the left edge, the main button on the right edge
        var buttons = new Panel { Height = 48, BackColor = Color.Transparent, Margin = new Padding(0, 16, 0, 0) };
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
                veil = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, BackColor = Screen, Opacity = 0.84, Bounds = owner.Bounds };
                veil.Show(owner);
            }
            var area = owner?.Bounds ?? System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
            f.Location = new Point(area.X + (area.Width - f.Width) / 2, area.Y + (area.Height - f.Height) / 2);
        };
        f.FormClosed += (_, _) => { if (veil != null) { var o = veil.Owner; veil.Close(); veil.Dispose(); o?.Activate(); } };
        f.SizeChanged += (_, _) => { using var path = Anim.Rounded(new RectangleF(0, 0, f.Width, f.Height), DesignTokens.RadiusLarge); f.Region = new Region(path); };
        f.Paint += (_, e) => { Anim.Crisp(e.Graphics); Anim.Plate(e.Graphics, new RectangleF(0, 0, f.Width, f.Height), DesignTokens.RadiusLarge, null, BorderHover); };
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
        Margin = Padding.Empty; // its cards line up with the cards above and below it

        // Name and presets
        var nameRow = Ui.Row();
        nameRow.Controls.Add(new Label { Text = Txt.S("Name", "Name"), AutoSize = true, Font = Ui.Body(10f, FontStyle.Bold), ForeColor = Ui.Fg, Padding = new Padding(0, 11, 12, 0) });
        nameRow.Controls.Add(_name);
        Controls.Add(nameRow);
        var presets = Ui.Row();
        presets.Controls.Add(new Label { Text = Txt.S("Start from:", "Vorlage:"), AutoSize = true, ForeColor = Ui.Muted, Font = Ui.Body(), Padding = new Padding(0, 15, 8, 0) });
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
            grid.Controls.Add(new Label { Text = head, AutoSize = true, ForeColor = Ui.Muted, Font = Ui.Body(9.75f, FontStyle.Bold), Margin = new Padding(0, 0, 4, 4) });
        for (var i = 0; i < 7; i++)
        {
            var idx = i;
            _time[i] = new ChoiceBox(130); _time[i].SetItems(Durations());
            _bedOn[i] = new Toggle { Margin = new Padding(6, 4, 6, 0) };
            _bedFrom[i] = new ChoiceBox(88); _bedFrom[i].SetItems(Times());
            _bedTo[i] = new ChoiceBox(88); _bedTo[i].SetItems(Times());
            _bedOn[i].CheckedChanged += (_, _) => _bedFrom[idx].Enabled = _bedTo[idx].Enabled = _bedOn[idx].Checked;
            grid.Controls.Add(new Label { Text = Ui.Day(ScheduleText.WeekOrder[i]), AutoSize = true, Font = Ui.Body(10f, FontStyle.Bold), ForeColor = Ui.Fg, Margin = new Padding(0, 13, 14, 0) });
            // the switch is lower than the fields beside it: it stands in the middle of their height
            foreach (var c in new Control[] { _time[i], _bedOn[i], _bedFrom[i], _bedTo[i] }) { c.Margin = new Padding(c.Margin.Left, c is Toggle ? 9 : 3, 8, 3); grid.Controls.Add(c); }
        }
        week.Controls.Add(grid);
        var copy = new LinkLabel { Text = Txt.S("Copy Monday to Tuesday–Thursday", "Montag für Dienstag bis Donnerstag übernehmen"), AutoSize = true, LinkColor = Ui.AccentHi, ActiveLinkColor = Ui.Fg, Margin = new Padding(0, 8, 0, 4) };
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
        _bed.Margin = new Padding(0, 6, 8, 6); // in the middle of the height of the fields beside it
        _error.Visible = false; // takes no room until there is something to say
        _error.TextChanged += (_, _) => _error.Visible = _error.Text != "";

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Color.Transparent };
        void Add(string label, params Control[] cs)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Muted, Font = Ui.Body(9.75f, FontStyle.Bold), Margin = new Padding(0, 14, 16, 0) });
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
