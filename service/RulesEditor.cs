using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The parent-facing look, taken from the phone app's light theme: warm paper, forest green, tangerine.
internal static class Ui
{
    public static readonly Color Paper = Color.FromArgb(248, 245, 238);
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
        var b = new RoundButton
        {
            Text = text, AutoSize = true, Font = Body(10f, primary ? FontStyle.Bold : FontStyle.Regular), Filled = primary,
            Padding = new Padding(14, 6, 14, 6), Margin = new Padding(0, 0, 8, 0), MinimumSize = new Size(0, 36),
            BackColor = primary ? Forest : Card, ForeColor = primary ? Color.White : Ink, UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderColor = primary ? Forest : Line;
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
        var card = new Panel { AutoSize = true, BackColor = Card, Padding = new Padding(18, 16, 18, 16), Margin = new Padding(0, 0, 0, 14), MinimumSize = new Size(CardWidth, 0) };
        card.Paint += (_, e) => { using var pen = new Pen(Line); e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1); };
        content.Location = new Point(card.Padding.Left, card.Padding.Top);
        if (content is FlowLayoutPanel f) f.MaximumSize = new Size(CardWidth - 36, 0);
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

    public static string Day(DayOfWeek d) => German
        ? new[] { "Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag" }[(int)d]
        : d.ToString();
}

// Time and bedtime for each day of the week, the web filter, and dates with other rules.
// Used by the setup wizard and the settings window.
internal sealed class RulesEditor : FlowLayoutPanel
{
    private readonly TextBox _name = new() { Width = 260, Font = Ui.Body(11f) };
    private readonly ComboBox[] _time = new ComboBox[7];
    private readonly CheckBox[] _bedOn = new CheckBox[7];
    private readonly DateTimePicker[] _bedFrom = new DateTimePicker[7];
    private readonly DateTimePicker[] _bedTo = new DateTimePicker[7];
    private readonly CheckBox _webOn = new() { AutoSize = true, Text = Txt.S("Filter websites in Edge and Chrome", "Webseiten in Edge und Chrome filtern") };
    private readonly CheckBox _safeSearch = new() { AutoSize = true, Text = Txt.S("Safe search on Google, Bing and YouTube", "Sichere Suche bei Google, Bing und YouTube") };
    private readonly CheckBox _noPrivate = new() { AutoSize = true, Text = Txt.S("No private or incognito windows", "Keine privaten oder Inkognito-Fenster") };
    private readonly TextBox _blocked = new() { Multiline = true, Width = 560, Height = 60, ScrollBars = ScrollBars.Vertical, Font = Ui.Body(10f) };
    private readonly TextBox _only = new() { Multiline = true, Width = 560, Height = 60, ScrollBars = ScrollBars.Vertical, Font = Ui.Body(10f), Visible = false };
    private readonly RadioButton _modeBlock = new() { AutoSize = true, Checked = true, Text = Txt.S("Block these sites", "Diese Seiten sperren") };
    private readonly RadioButton _modeOnly = new() { AutoSize = true, Text = Txt.S("Allow only these sites (everything else is blocked)", "Nur diese Seiten erlauben (alles andere ist gesperrt)") };
    private readonly Label _listHint = Ui.Text("", 9.5f);
    private readonly ListView _exceptions = new()
    { View = View.Details, FullRowSelect = true, Width = Ui.CardWidth - 40, Height = 110, HeaderStyle = ColumnHeaderStyle.Nonclickable, Font = Ui.Body(9.5f) };
    private List<DayException> _exceptionList = new();

    public RulesEditor()
    {
        FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoSize = true; BackColor = Color.Transparent;

        // Name
        var nameRow = Ui.Row();
        nameRow.Controls.Add(new Label { Text = Txt.S("Name", "Name"), AutoSize = true, Font = Ui.Body(10f, FontStyle.Bold), ForeColor = Ui.Ink, Padding = new Padding(0, 6, 8, 0) });
        nameRow.Controls.Add(_name);
        Controls.Add(nameRow);

        // Presets
        var presets = Ui.Row();
        presets.Controls.Add(new Label { Text = Txt.S("Start from:", "Vorlage:"), AutoSize = true, ForeColor = Ui.Soft, Font = Ui.Body(), Padding = new Padding(0, 7, 6, 0) });
        foreach (var p in Presets.All)
        {
            var b = Ui.Button(Ui.German ? p.German : p.English);
            b.Click += (_, _) => SetWeek(Presets.Week(p));
            presets.Controls.Add(b);
        }
        Controls.Add(presets);

        // Week grid
        var grid = new TableLayoutPanel { ColumnCount = 5, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 4) };
        foreach (var head in new[] { "", Txt.S("Time a day", "Zeit pro Tag"), Txt.S("Bedtime", "Schlafenszeit"), Txt.S("from", "von"), Txt.S("to", "bis") })
            grid.Controls.Add(new Label { Text = head, AutoSize = true, ForeColor = Ui.Soft, Font = Ui.Body(9f), Margin = new Padding(4, 0, 4, 2) });
        for (var i = 0; i < 7; i++)
        {
            var day = ScheduleText.WeekOrder[i];
            _time[i] = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140, Font = Ui.Body() };
            _time[i].Items.AddRange(WeekModel.MinuteChoices.Select(m => (object)WeekModel.Format(m, Ui.German)).ToArray());
            _bedOn[i] = new CheckBox { AutoSize = true, Text = Txt.S("on", "an"), Margin = new Padding(8, 6, 4, 0) };
            _bedFrom[i] = TimePicker();
            _bedTo[i] = TimePicker();
            var idx = i;
            _bedOn[i].CheckedChanged += (_, _) => { _bedFrom[idx].Enabled = _bedTo[idx].Enabled = _bedOn[idx].Checked; };
            grid.Controls.Add(new Label { Text = Ui.Day(day), AutoSize = true, Font = Ui.Body(10f, FontStyle.Bold), ForeColor = Ui.Ink, Margin = new Padding(0, 7, 12, 0) });
            grid.Controls.Add(_time[i]);
            grid.Controls.Add(_bedOn[i]);
            grid.Controls.Add(_bedFrom[i]);
            grid.Controls.Add(_bedTo[i]);
        }
        Controls.Add(Ui.Boxed(grid));

        var copy = new LinkLabel { Text = Txt.S("Copy Monday to Tuesday–Thursday", "Montag für Dienstag bis Donnerstag übernehmen"), AutoSize = true, LinkColor = Ui.Forest, Margin = new Padding(0, 0, 0, 12) };
        copy.LinkClicked += (_, _) => { var w = GetWeek(); SetWeek(new[] { w[0], w[0], w[0], w[0], w[4], w[5], w[6] }); };
        Controls.Add(copy);
        Controls.Add(Ui.Text(Txt.S("A bedtime that runs past midnight belongs to the evening it starts on: Friday 22:00 to 08:00 also covers Saturday morning.",
                                   "Eine Schlafenszeit über Mitternacht gehört zum Abend, an dem sie beginnt: Freitag 22:00 bis 08:00 gilt auch Samstagmorgen."), 9f));

        // Web
        var web = Ui.Column(600);
        web.Controls.Add(Ui.Heading(Txt.S("Websites", "Webseiten"), 13f));
        web.Controls.AddRange(new Control[] { _webOn, _safeSearch, _noPrivate });
        var mode = Ui.Row();
        mode.Controls.AddRange(new Control[] { _modeBlock, _modeOnly });
        web.Controls.Add(mode);
        web.Controls.Add(_listHint);
        web.Controls.Add(_blocked);
        web.Controls.Add(_only);
        _modeOnly.CheckedChanged += (_, _) => ShowListMode();
        _webOn.CheckedChanged += (_, _) => EnableWeb(_webOn.Checked);
        ShowListMode();
        Controls.Add(Ui.Boxed(web));

        // Exceptions
        var ex = Ui.Column(620);
        ex.Controls.Add(Ui.Heading(Txt.S("Days with other rules", "Tage mit anderen Regeln"), 13f));
        ex.Controls.Add(Ui.Text(Txt.S("Holidays, birthdays or an exam day. These dates replace the weekly plan.",
                                      "Ferien, Geburtstage oder ein Prüfungstag. Diese Tage ersetzen den Wochenplan."), 9.5f));
        foreach (var (title, w) in new[] { (Txt.S("From", "Von"), 88), (Txt.S("To", "Bis"), 88), (Txt.S("Time", "Zeit"), 100), (Txt.S("Bedtime", "Schlafenszeit"), 100), (Txt.S("Note", "Notiz"), 160) })
            _exceptions.Columns.Add(title, w);
        ex.Controls.Add(_exceptions);
        var exButtons = Ui.Row();
        var add = Ui.Button(Txt.S("Add dates…", "Tage hinzufügen…"));
        var remove = Ui.Danger(Txt.S("Remove", "Entfernen"));
        add.Click += (_, _) => AddException();
        remove.Click += (_, _) =>
        {
            foreach (var i in _exceptions.SelectedIndices.Cast<int>().OrderByDescending(i => i)) _exceptionList.RemoveAt(i);
            ShowExceptions();
        };
        exButtons.Controls.AddRange(new Control[] { add, remove });
        exButtons.Margin = new Padding(0, 8, 0, 0);
        ex.Controls.Add(exButtons);
        Controls.Add(Ui.Boxed(ex));
    }

    private void EnableWeb(bool on) =>
        _safeSearch.Enabled = _noPrivate.Enabled = _blocked.Enabled = _only.Enabled = _modeBlock.Enabled = _modeOnly.Enabled = on;

    private void ShowListMode()
    {
        var only = _modeOnly.Checked;
        _blocked.Visible = !only; _only.Visible = only;
        _listHint.Text = only
            ? Txt.S("Allowed sites, one per line (subdomains are included). Good for young children or school time.",
                    "Erlaubte Seiten, eine pro Zeile (Unterseiten zählen mit). Gut für kleine Kinder oder die Schulzeit.")
            : Txt.S("Blocked sites, one per line or separated by commas (subdomains are included):",
                    "Gesperrte Seiten, eine pro Zeile oder mit Komma getrennt (Unterseiten zählen mit):");
    }

    private static readonly char[] SiteSeparators = { ',', ';', '\n', '\r', ' ' };

    private static List<string> Sites(TextBox box) =>
        WebFilterPolicy.CleanList(box.Text.Split(SiteSeparators, StringSplitOptions.RemoveEmptyEntries));

    private static DateTimePicker TimePicker() => new()
    { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = 80, Font = Ui.Body() };

    public string ChildName => _name.Text.Trim();

    public void Load(ChildLink link)
    {
        _name.Text = link.ChildName;
        SetWeek(WeekModel.FromLink(link));
        var w = link.Web ?? new WebFilterSettings();
        _webOn.Checked = w.On; _safeSearch.Checked = w.SafeSearch; _noPrivate.Checked = w.NoPrivateWindows;
        _blocked.Text = string.Join(Environment.NewLine, w.Blocked ?? new());
        _only.Text = string.Join(Environment.NewLine, w.OnlyAllowed ?? new());
        _modeOnly.Checked = (w.OnlyAllowed?.Count ?? 0) > 0;
        _modeBlock.Checked = !_modeOnly.Checked;
        ShowListMode();
        EnableWeb(w.On);
        _exceptionList = ScheduleText.Tidy(link.Exceptions ?? new(), DateOnly.FromDateTime(DateTime.Now));
        ShowExceptions();
    }

    // The edited link. Anything this screen does not show (lock, extra time, "only these sites") is kept.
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
            _time[i].SelectedIndex = Array.IndexOf(WeekModel.MinuteChoices, WeekModel.Nearest(days[i].LimitMinutes));
            _bedOn[i].Checked = days[i].BedtimeOn;
            _bedFrom[i].Value = DateTime.Today + days[i].Start.ToTimeSpan();
            _bedTo[i].Value = DateTime.Today + days[i].End.ToTimeSpan();
            _bedFrom[i].Enabled = _bedTo[i].Enabled = days[i].BedtimeOn;
        }
    }

    private DayRule[] GetWeek() => Enumerable.Range(0, 7).Select(i => new DayRule(
        WeekModel.MinuteChoices[Math.Max(0, _time[i].SelectedIndex)], _bedOn[i].Checked,
        TimeOnly.FromDateTime(_bedFrom[i].Value), TimeOnly.FromDateTime(_bedTo[i].Value))).ToArray();

    private void ShowExceptions()
    {
        _exceptions.Items.Clear();
        foreach (var e in _exceptionList)
        {
            var item = new ListViewItem(e.From.ToString("dd.MM.yyyy"));
            item.SubItems.Add(e.To.ToString("dd.MM.yyyy"));
            item.SubItems.Add(WeekModel.Format(e.Rule.LimitMinutes, Ui.German));
            item.SubItems.Add(e.Rule.BedtimeOn ? $"{e.Rule.Start:HH\\:mm}–{e.Rule.End:HH\\:mm}" : Txt.S("none", "keine"));
            item.SubItems.Add(e.Note ?? "");
            _exceptions.Items.Add(item);
        }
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
    private readonly DateTimePicker _from = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly DateTimePicker _to = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly ComboBox _time = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly CheckBox _bed = new() { AutoSize = true, Text = Txt.S("Bedtime", "Schlafenszeit") };
    private readonly DateTimePicker _bedFrom = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = 80 };
    private readonly DateTimePicker _bedTo = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = 80 };
    private readonly TextBox _note = new() { Width = 300, MaxLength = 60 };
    private readonly Label _error = Ui.Text("", 9.5f, Ui.Berry);
    public DayException? Result { get; private set; }

    public ExceptionDialog(DayRule start)
    {
        Text = Txt.S("Days with other rules", "Tage mit anderen Regeln");
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterParent;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; BackColor = Ui.Paper; Font = Ui.Body(); Padding = new Padding(18);

        _from.Value = _to.Value = DateTime.Today;
        _time.Items.AddRange(WeekModel.MinuteChoices.Select(m => (object)WeekModel.Format(m, Ui.German)).ToArray());
        _time.SelectedIndex = Array.IndexOf(WeekModel.MinuteChoices, WeekModel.Nearest(start.LimitMinutes));
        _bed.Checked = start.BedtimeOn;
        _bedFrom.Value = DateTime.Today + start.Start.ToTimeSpan();
        _bedTo.Value = DateTime.Today + start.End.ToTimeSpan();
        _bed.CheckedChanged += (_, _) => _bedFrom.Enabled = _bedTo.Enabled = _bed.Checked;

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top };
        void Add(string label, params Control[] cs)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Soft, Margin = new Padding(0, 8, 12, 0) });
            var row = Ui.Row(); row.Margin = new Padding(0, 2, 0, 2); row.Controls.AddRange(cs); table.Controls.Add(row);
        }
        Add(Txt.S("From", "Von"), _from);
        Add(Txt.S("To", "Bis"), _to);
        Add(Txt.S("Time that day", "Zeit an dem Tag"), _time);
        Add("", _bed, _bedFrom, new Label { Text = "–", AutoSize = true, Padding = new Padding(0, 5, 0, 0) }, _bedTo);
        Add(Txt.S("Note", "Notiz"), _note);

        var ok = Ui.Button(Txt.S("Add", "Hinzufügen"), primary: true);
        var cancel = Ui.Button(Txt.S("Cancel", "Abbrechen"));
        cancel.DialogResult = DialogResult.Cancel;
        ok.Click += (_, _) =>
        {
            var from = DateOnly.FromDateTime(_from.Value);
            var to = DateOnly.FromDateTime(_to.Value);
            if (to < from) { _error.Text = Txt.S("The last day is before the first.", "Der letzte Tag liegt vor dem ersten."); return; }
            if (to.DayNumber - from.DayNumber >= ScheduleText.MaxExceptionDays) { _error.Text = Txt.S("At most one year.", "Höchstens ein Jahr."); return; }
            if (to < DateOnly.FromDateTime(DateTime.Today)) { _error.Text = Txt.S("These days are already over.", "Diese Tage sind schon vorbei."); return; }
            var rule = new DayRule(WeekModel.MinuteChoices[_time.SelectedIndex], _bed.Checked,
                TimeOnly.FromDateTime(_bedFrom.Value), TimeOnly.FromDateTime(_bedTo.Value));
            Result = new DayException(from, to, rule, string.IsNullOrWhiteSpace(_note.Text) ? null : _note.Text.Trim());
            DialogResult = DialogResult.OK;
        };
        var buttons = Ui.Row(); buttons.Controls.AddRange(new Control[] { ok, cancel });
        var column = Ui.Column(460);
        column.Controls.AddRange(new Control[] { table, _error, buttons });
        Controls.Add(column);
        AcceptButton = ok; CancelButton = cancel;
    }
}
