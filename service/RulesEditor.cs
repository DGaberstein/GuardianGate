using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The parent-facing look, taken from the phone app's light theme: warm paper, forest green, tangerine.
internal static class Ui
{
    public static readonly Color Paper = Color.FromArgb(248, 245, 238);
    public static readonly Color Paper2 = Color.FromArgb(239, 234, 223);
    public static readonly Color Deep = Color.FromArgb(22, 70, 52);
    public static readonly Color Card = Color.FromArgb(255, 253, 249);
    public static readonly Color Line = Color.FromArgb(220, 214, 200);
    public static readonly Color Ink = Color.FromArgb(30, 43, 37);
    public static readonly Color Soft = Color.FromArgb(79, 94, 87);
    public static readonly Color Forest = Color.FromArgb(31, 95, 71);
    public static readonly Color Moss = Color.FromArgb(217, 235, 221);
    public static readonly Color Tang = Color.FromArgb(232, 131, 58);
    public static readonly Color TangSoft = Color.FromArgb(253, 238, 224);
    public static readonly Color Berry = Color.FromArgb(176, 65, 62);
    public static readonly bool German = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";

    public static Font Body(float size = 10f, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);
    public static Font Display(float size) => new("Georgia", size, FontStyle.Bold);

    public static Label Heading(string text, float size = 18f) => new()
    { Text = text, AutoSize = true, Font = Display(size), ForeColor = Ink, Margin = new Padding(0, 0, 0, 6) };

    public static Label Text(string text, float size = 10f, Color? color = null, int width = 580) => new()
    {
        Text = text, AutoSize = true, Font = Body(size), ForeColor = color ?? Soft, MaximumSize = new Size(width, 0),
        Margin = new Padding(0, 0, 0, 10),
    };

    public static Button Button(string text, bool primary = false)
    {
        // The design's .btn: flat, 14px corners, bold; forest green, or light beige (.btn.alt) for the others.
        var b = new RoundButton
        {
            Text = text, AutoSize = true, Font = Body(10.5f, FontStyle.Bold), Filled = true, Radius = 14,
            Padding = new Padding(18, 8, 18, 8), Margin = new Padding(0, 0, 10, 0), MinimumSize = new Size(0, 42),
            BackColor = primary ? Forest : Paper2, ForeColor = primary ? Paper : Ink, UseVisualStyleBackColor = false,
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

    // A light panel with a thin border. A plain panel ignores Padding for its contents, so the content is placed by hand.
    public static Panel Boxed(Control content)
    {
        var card = new CardPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, 18, 0, 18), Margin = new Padding(0, 6, 0, 6), MinimumSize = new Size(CardWidth, 0) };
        content.Location = new Point(card.Padding.Left, card.Padding.Top);
        if (content is FlowLayoutPanel f) f.MaximumSize = new Size(CardWidth, 0);
        card.Controls.Add(content);
        return card;
    }

    // A quieter button for things that remove something.
    public static Button Danger(string text)
    {
        var b = Button(text);
        b.ForeColor = Berry;
        return b;
    }

    public static Label Notice(string text, bool warning) => new()
    {
        Text = text, AutoSize = true, Font = Body(10f), MaximumSize = new Size(620, 0), Padding = new Padding(10, 8, 10, 8),
        BackColor = warning ? TangSoft : Moss, ForeColor = warning ? Color.FromArgb(120, 60, 20) : Forest, Margin = new Padding(0, 0, 0, 10),
    };

    // The design's .tag: a small pill. ok = green, warn = orange, bad = red.
    public static Label Tag(string text, string kind = "ok") => new()
    {
        Text = text, AutoSize = true, Font = Body(8.5f, FontStyle.Bold), Padding = new Padding(8, 3, 8, 3), Margin = new Padding(8, 0, 0, 0),
        BackColor = kind switch { "warn" => TangSoft, "bad" => Color.FromArgb(246, 226, 224), _ => Moss },
        ForeColor = kind switch { "warn" => Color.FromArgb(128, 64, 18), "bad" => Berry, _ => Deep },
    };

    // One row of the design's .list: title (and a small line under it) on the left, something on the right,
    // a hairline under the row.
    public static Control ListRow(string title, string? small = null, params Control[] right)
    {
        var row = new ListRowPanel { Width = CardWidth };
        var left = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = Padding.Empty };
        left.Controls.Add(new Label { Text = title, AutoSize = true, Font = Body(10.5f, FontStyle.Bold), ForeColor = Ink, Margin = Padding.Empty, MaximumSize = new Size(CardWidth - 200, 0) });
        if (!string.IsNullOrEmpty(small))
            left.Controls.Add(new Label { Text = small, AutoSize = true, Font = Body(9.5f), ForeColor = Soft, Margin = new Padding(0, 2, 0, 0), MaximumSize = new Size(CardWidth - 200, 0) });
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

    // Rows under a firm ink line, like a section in the design.
    public static Control List(IEnumerable<Control> rows, int width = CardWidth)
    {
        var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 6, 0, 12) };
        col.Controls.AddRange(rows.ToArray());
        var card = new CardPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, 4, 0, 0), Margin = new Padding(0, 6, 0, 10), MinimumSize = new Size(width, 0) };
        col.Location = new Point(0, 4);
        card.Controls.Add(col);
        return card;
    }

    // Small windows (new account, add a child, other days): the same padding, a heading, and Cancel on the left
    // of the main button, as in the main windows.
    public static void Dialog(Form f, string title, Control body, Button main, Button cancel)
    {
        f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = f.MinimizeBox = false; f.StartPosition = FormStartPosition.CenterParent;
        f.AutoSize = true; f.AutoSizeMode = AutoSizeMode.GrowAndShrink; f.BackColor = Paper; f.Font = Body(); f.Padding = new Padding(0, 0, 28, 24);
        f.ShowInTaskbar = false;
        cancel.DialogResult = DialogResult.Cancel;
        var buttons = Row(); buttons.Margin = new Padding(0, 14, 0, 0);
        cancel.Margin = new Padding(0, 0, 10, 0); main.Margin = Padding.Empty;
        buttons.Controls.AddRange(new Control[] { cancel, main });
        var col = Column(560);
        col.Controls.AddRange(new Control[] { Heading(title, 15f), body, buttons });
        col.Location = new Point(28, 22);
        f.Controls.Add(col);
        f.AcceptButton = main; f.CancelButton = cancel;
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
    private readonly Field _blocked = new(Ui.CardWidth - 40, multiline: true, height: 76);
    private readonly Field _only = new(Ui.CardWidth - 40, multiline: true, height: 76) { Visible = false };
    private readonly Radio _modeBlock = new() { Checked = true, Text = Txt.S("Block these sites", "Diese Seiten sperren") };
    private readonly Radio _modeOnly = new() { Text = Txt.S("Allow only these sites", "Nur diese Seiten erlauben") };
    private readonly Label _listHint = Ui.Text("", 9.5f, null, Ui.CardWidth - 40);
    private readonly FlowLayoutPanel _exceptionRows = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 6) };
    private List<DayException> _exceptionList = new();

    // Times of day in 15-minute steps.
    public static IEnumerable<(string, int)> Times() => Enumerable.Range(0, 96).Select(i => ($"{i / 4:00}:{i % 4 * 15:00}", i * 15));
    public static IEnumerable<(string, int)> Durations() => WeekModel.MinuteChoices.Select(m => (WeekModel.Format(m, Ui.German), m));

    public RulesEditor()
    {
        FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoSize = true; BackColor = Color.Transparent;

        // Name and presets
        var nameRow = Ui.Row();
        nameRow.Controls.Add(new Label { Text = Txt.S("Name", "Name"), AutoSize = true, Font = Ui.Body(10f, FontStyle.Bold), ForeColor = Ui.Ink, Padding = new Padding(0, 9, 12, 0) });
        nameRow.Controls.Add(_name);
        Controls.Add(nameRow);
        var presets = Ui.Row();
        presets.Controls.Add(new Label { Text = Txt.S("Start from:", "Vorlage:"), AutoSize = true, ForeColor = Ui.Soft, Font = Ui.Body(), Padding = new Padding(0, 10, 8, 0) });
        foreach (var pr in Presets.All)
        {
            var b = Ui.Button(Ui.German ? pr.German : pr.English);
            b.Click += (_, _) => SetWeek(Presets.Week(pr));
            presets.Controls.Add(b);
        }
        presets.Margin = new Padding(0, 0, 0, 14);
        Controls.Add(presets);

        // Week
        var week = Ui.Column(Ui.CardWidth - 40);
        week.Controls.Add(Ui.Heading(Txt.S("Weekly plan", "Wochenplan"), 13f));
        var grid = new TableLayoutPanel { ColumnCount = 5, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 4) };
        foreach (var head in new[] { "", Txt.S("Time a day", "Zeit pro Tag"), Txt.S("Bedtime", "Schlafenszeit"), Txt.S("from", "von"), Txt.S("to", "bis") })
            grid.Controls.Add(new Label { Text = head, AutoSize = true, ForeColor = Ui.Soft, Font = Ui.Body(9f), Margin = new Padding(0, 0, 4, 4) });
        for (var i = 0; i < 7; i++)
        {
            var idx = i;
            _time[i] = new ChoiceBox(130); _time[i].SetItems(Durations());
            _bedOn[i] = new Toggle { Margin = new Padding(6, 4, 6, 0) };
            _bedFrom[i] = new ChoiceBox(88); _bedFrom[i].SetItems(Times());
            _bedTo[i] = new ChoiceBox(88); _bedTo[i].SetItems(Times());
            _bedOn[i].CheckedChanged += (_, _) => _bedFrom[idx].Enabled = _bedTo[idx].Enabled = _bedOn[idx].Checked;
            grid.Controls.Add(new Label { Text = Ui.Day(ScheduleText.WeekOrder[i]), AutoSize = true, Font = Ui.Body(10f, FontStyle.Bold), ForeColor = Ui.Ink, Margin = new Padding(0, 9, 14, 0) });
            foreach (var c in new Control[] { _time[i], _bedOn[i], _bedFrom[i], _bedTo[i] }) { c.Margin = new Padding(c.Margin.Left, 3, 8, 3); grid.Controls.Add(c); }
        }
        week.Controls.Add(grid);
        var copy = new LinkLabel { Text = Txt.S("Copy Monday to Tuesday–Thursday", "Montag für Dienstag bis Donnerstag übernehmen"), AutoSize = true, LinkColor = Ui.Forest, ActiveLinkColor = Ui.Tang, Margin = new Padding(0, 8, 0, 4) };
        copy.LinkClicked += (_, _) => { var w = GetWeek(); SetWeek(new[] { w[0], w[0], w[0], w[0], w[4], w[5], w[6] }); };
        week.Controls.Add(copy);
        week.Controls.Add(Ui.Text(Txt.S("A bedtime past midnight belongs to the evening it starts on: Friday 22:00 to 08:00 also covers Saturday morning.",
                                        "Eine Schlafenszeit über Mitternacht gehört zum Abend, an dem sie beginnt: Freitag 22:00 bis 08:00 gilt auch Samstagmorgen."), 9f, null, Ui.CardWidth - 40));
        Controls.Add(Ui.Boxed(week));

        // Web
        var web = Ui.Column(Ui.CardWidth - 40);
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
        var ex = Ui.Column(Ui.CardWidth - 40);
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
            ? Txt.S("Allowed sites, one per line. Everything else is blocked. Good for young children or school time.",
                    "Erlaubte Seiten, eine pro Zeile. Alles andere ist gesperrt. Gut für kleine Kinder oder die Schulzeit.")
            : Txt.S("Blocked sites, one per line (subdomains are included).", "Gesperrte Seiten, eine pro Zeile (Unterseiten zählen mit).");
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
        _only.Box.Text = string.Join(Environment.NewLine, w.OnlyAllowed ?? new());
        _modeOnly.Checked = (w.OnlyAllowed?.Count ?? 0) > 0;
        _modeBlock.Checked = !_modeOnly.Checked;
        ShowListMode();
        EnableWeb(w.On);
        _exceptionList = ScheduleText.Tidy(link.Exceptions ?? new(), DateOnly.FromDateTime(DateTime.Now));
        ShowExceptions();
    }

    // The edited link. Anything this screen does not show (lock, extra time, "no bedtime tonight") is kept.
    public ChildLink Apply(ChildLink link)
    {
        var name = ChildName.Length > 0 ? ChildName : link.ChildName;
        var cur = link.Web ?? new WebFilterSettings();
        // Both lists are kept; "only these sites" is in force while that mode is chosen and its list is not empty.
        var web = cur with
        {
            On = _webOn.Checked, SafeSearch = _safeSearch.Checked, NoPrivateWindows = _noPrivate.Checked,
            Blocked = Sites(_blocked), OnlyAllowed = _modeOnly.Checked ? Sites(_only) : new List<string>(),
        };
        return WeekModel.ToLink(link, GetWeek()) with { ChildName = name, Web = web, Exceptions = _exceptionList.Count == 0 ? null : _exceptionList.ToList() };
    }

    private void SetWeek(DayRule[] days)
    {
        for (var i = 0; i < 7; i++)
        {
            _time[i].SelectValue(WeekModel.Nearest(days[i].LimitMinutes));
            _bedOn[i].Checked = days[i].BedtimeOn;
            _bedFrom[i].SelectValue(days[i].Start.Hour * 60 + days[i].Start.Minute);
            _bedTo[i].SelectValue(days[i].End.Hour * 60 + days[i].End.Minute);
            _bedFrom[i].Enabled = _bedTo[i].Enabled = days[i].BedtimeOn;
        }
    }

    private static TimeOnly At(ChoiceBox c) => new(c.SelectedValue / 60, c.SelectedValue % 60);

    private DayRule[] GetWeek() => Enumerable.Range(0, 7).Select(i => new DayRule(_time[i].SelectedValue, _bedOn[i].Checked, At(_bedFrom[i]), At(_bedTo[i]))).ToArray();

    private void ShowExceptions()
    {
        _exceptionRows.SuspendLayout();
        _exceptionRows.Controls.Clear();
        if (_exceptionList.Count == 0) _exceptionRows.Controls.Add(Ui.Text(Txt.S("None planned.", "Keine geplant."), 10f, Ui.Soft));
        foreach (var e in _exceptionList.ToList())
        {
            var row = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 6), Width = Ui.CardWidth - 40 };
            var when = e.From == e.To ? e.From.ToString("dd.MM.yyyy") : $"{e.From:dd.MM.} – {e.To:dd.MM.yyyy}";
            var what = $"{WeekModel.Format(e.Rule.LimitMinutes, Ui.German)} · " + (e.Rule.BedtimeOn ? $"{e.Rule.Start:HH\\:mm}–{e.Rule.End:HH\\:mm}" : Txt.S("no bedtime", "keine Schlafenszeit"));
            var text = new Label { AutoSize = true, Font = Ui.Body(10f), ForeColor = Ui.Ink, Text = $"{when}   {what}" + (e.Note != null ? $"   {e.Note}" : ""), Margin = new Padding(0, 9, 12, 0), MaximumSize = new Size(Ui.CardWidth - 170, 0) };
            var remove = Ui.Danger(Txt.S("Remove", "Entfernen"));
            var item = e;
            remove.Click += (_, _) => { _exceptionList.Remove(item); ShowExceptions(); };
            row.Controls.Add(text, 0, 0);
            row.Controls.Add(remove, 1, 0);
            _exceptionRows.Controls.Add(row);
        }
        _exceptionRows.ResumeLayout();
    }

    private void AddException()
    {
        using var dlg = new ExceptionDialog(GetWeek()[0]);
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
        if (_exceptionList.Count >= ScheduleText.MaxExceptions) return;
        _exceptionList.Add(dlg.Result!);
        _exceptionList = _exceptionList.OrderBy(x => x.From).ToList();
        ShowExceptions();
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
    private readonly Label _error = Ui.Text("", 9.5f, Ui.Berry);
    public DayException? Result { get; private set; }

    public ExceptionDialog(DayRule start)
    {
        Text = Txt.S("Days with other rules", "Tage mit anderen Regeln");
        _note.Box.MaxLength = 60;

        var today = DateTime.Today;
        var dates = Enumerable.Range(0, ScheduleText.MaxExceptionDays).Select(i => (today.AddDays(i).ToString(Ui.German ? "ddd dd.MM.yyyy" : "ddd dd.MM.yyyy"), i)).ToList();
        _from.SetItems(dates); _from.SelectedIndex = 0;
        _to.SetItems(dates); _to.SelectedIndex = 0;
        _from.SelectedIndexChanged += (_, _) => { if (_to.SelectedValue < _from.SelectedValue) _to.SelectValue(_from.SelectedValue); };
        _time.SetItems(RulesEditor.Durations()); _time.SelectValue(WeekModel.Nearest(start.LimitMinutes));
        _bedFrom.SetItems(RulesEditor.Times()); _bedFrom.SelectValue(start.Start.Hour * 60 + start.Start.Minute);
        _bedTo.SetItems(RulesEditor.Times()); _bedTo.SelectValue(start.End.Hour * 60 + start.End.Minute);
        _bed.Checked = start.BedtimeOn;
        _bed.CheckedChanged += (_, _) => _bedFrom.Enabled = _bedTo.Enabled = _bed.Checked;

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Color.Transparent };
        void Add(string label, params Control[] cs)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Soft, Font = Ui.Body(9.5f, FontStyle.Bold), Margin = new Padding(0, 12, 16, 0) });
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
            if (to < DateOnly.FromDateTime(DateTime.Today)) { _error.Text = Txt.S("These days are already over.", "Diese Tage sind schon vorbei."); return; }
            var rule = new DayRule(_time.SelectedValue, _bed.Checked, new TimeOnly(_bedFrom.SelectedValue / 60, _bedFrom.SelectedValue % 60), new TimeOnly(_bedTo.SelectedValue / 60, _bedTo.SelectedValue % 60));
            var note = _note.Box.Text.Trim();
            Result = new DayException(from, to, rule, note.Length == 0 ? null : note);
            DialogResult = DialogResult.OK;
        };
        var column = Ui.Column(520);
        column.Controls.AddRange(new Control[]
        {
            Ui.Text(Txt.S("Holidays, a birthday, a school trip: these days use their own time and bedtime.", "Ferien, ein Geburtstag, ein Ausflug: An diesen Tagen gelten eigene Zeit und Schlafenszeit."), 10f, Ui.Soft, 500),
            table, _error,
        });
        Ui.Dialog(this, Text, column, ok, cancel);
    }
}