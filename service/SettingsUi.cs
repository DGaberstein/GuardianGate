using System.Drawing;
using System.Windows.Forms;

namespace GuardianGate.Service;

// GuardianGate settings (Start menu). Runs as administrator: children and their rules, phones, protection on/off, uninstall.
internal sealed class SettingsForm : ParentWindow
{
    private const string DefaultRelay = RelayHosts.Primary;
    // The same words as pc_phones_unpaired in app/src/liveText.js.
    internal static string PhonesUnpairedText => Txt.S(
        "GuardianGate's data folder belonged to another account. For safety, all phones were unpaired. Pair your phone again on the Phones page, and check or set a new parent PIN on the Protection page.",
        "Der Datenordner von GuardianGate gehörte einem anderen Konto. Zur Sicherheit wurden alle Handys entkoppelt. Koppel dein Handy auf der Seite Handys neu und prüfe die Eltern-PIN auf der Seite Schutz oder lege eine neue fest.");
    private readonly SettingsStore _store = new();
    private readonly AccountService _accounts = new();
    private readonly Dictionary<string, ChildLink> _edits = new();
    private readonly List<RoundButton> _nav = new();
    private const int NavOpen = 208, NavFolded = 68;
    private RulesEditor? _editor;
    private string? _current;

    public SettingsForm() : base(Txt.S("GuardianGate settings", "GuardianGate-Einstellungen"))
    {
        Header.Text = Txt.S($"Settings · version {SetupActions.Version}", $"Einstellungen · Version {SetupActions.Version}");
        // The side menu: icons and names; the button on top folds it to icons only and opens it again.
        // As the menu of the web page: on the dark of a button's panel, a row of dots between the entries.
        var nav = new FlowLayoutPanel { Dock = DockStyle.Left, Width = NavOpen, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Ui.Panel, Padding = new Padding(10, 14, 10, 12) };
        nav.Paint += (_, e) =>
        {
            using var line = new Pen(Ui.Divider); e.Graphics.DrawLine(line, nav.Width - 1, 0, nav.Width - 1, nav.Height);
            foreach (var b in _nav.Skip(1)) Anim.Rule(e.Graphics, b.Left, b.Top - 4, b.Width);
        };
        var tips = new ToolTip();
        var fold = new RoundButton { Size = new Size(42, 42), Quiet = true, ForeColor = Ui.Muted, Glyph = Icons.Fold, Margin = new Padding(0, 0, 0, 10), AccessibleName = Txt.S("Fold the menu", "Menü einklappen") };
        nav.Controls.Add(fold);
        foreach (var (label, icon, open) in new (string, Action<Graphics, RectangleF, Color>, Action)[]
        {
            (Txt.S("Children and rules", "Kinder und Regeln"), Icons.Children, ChildrenPage),
            (Txt.S("Activity", "Aktivität"), Icons.Activity, ActivityPage),
            (Txt.S("Phones", "Handys"), Icons.Phones, PhonesPage),
            (Txt.S("Protection", "Schutz"), Icons.Protection, ProtectionPage),
        })
        {
            var b = new RoundButton
            {
                Text = label, Width = NavOpen - 20, Height = 44, AlignLeft = true, Quiet = true, Font = Ui.Body(10.5f, FontStyle.Bold), Glyph = icon, Tag = label,
                ForeColor = Ui.Muted, Margin = new Padding(0, 0, 0, 6), AccessibleName = label,
            };
            b.Click += (_, _) => open();
            _nav.Add(b);
            nav.Controls.Add(b);
        }
        var folded = false;
        void SetFolded(bool on)
        {
            folded = on;
            var to = on ? NavFolded : NavOpen;
            fold.Glyph = on ? Icons.Menu : Icons.Fold;
            fold.AccessibleName = on ? Txt.S("Open the menu", "Menü öffnen") : Txt.S("Fold the menu", "Menü einklappen");
            tips.SetToolTip(fold, fold.AccessibleName);
            foreach (var b in _nav)
            {
                b.Text = on ? "" : (string)b.Tag!;
                tips.SetToolTip(b, on ? (string)b.Tag! : null);
            }
            // in one step (sliding the width made the whole page lay out again every frame, and left stripes)
            Frozen(this, () =>
            {
                SuspendLayout();
                nav.Width = Anim.S(to);
                foreach (var b in _nav) b.Width = Anim.S(to - 20);
                ResumeLayout(true);
            });
        }
        fold.Click += (_, _) => SetFolded(!folded);
        tips.SetToolTip(fold, fold.AccessibleName);        Controls.Add(nav);
        Controls.SetChildIndex(nav, 1); // docked after the header and footer, before the page
        FormClosing += (_, e) =>
        {
            KeepEditor();
            if (!HasUnsaved()) return;
            var answer = InApp.Show(this, Txt.S("Save your changes?", "Änderungen speichern?"), "GuardianGate", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question,
                yes: Txt.S("Save", "Speichern"), no: Txt.S("Don't save", "Nicht speichern"), cancel: Txt.S("Keep editing", "Weiter bearbeiten"));
            if (answer == DialogResult.Cancel) e.Cancel = true;
            else if (answer == DialogResult.Yes && _editor?.Problem() is string problem) { e.Cancel = true; Say(problem); }
            else if (answer == DialogResult.Yes) SaveEdits();
        };
        Shown += (_, _) => ChildrenPage();
        _live.Tick += (_, _) => RefreshToday();
        Shown += (_, _) => _live.Start();
        FormClosed += (_, _) => _live.Dispose();
    }

    // The page shows which item it belongs to, also when opened from code (after saving, in the preview).
    private void Mark(int i) { if (i < _nav.Count) Select(_nav[i]); }

    private void Select(Button chosen)
    {
        foreach (var b in _nav)
        {
            // the open page is lit and has the purple dot in front, as the open tab of the web page
            var on = b == chosen;
            b.Current = on;
            b.ForeColor = on ? Ui.Fg : Ui.Muted;
            b.Invalidate();
        }
    }

    // ---------- children and rules ----------

    private void KeepEditor()
    {
        if (_editor == null || _current == null) return;
        var basis = _edits.TryGetValue(_current, out var e) ? e : _store.Load().Links.FirstOrDefault(l => l.Sid == _current);
        if (basis != null) _edits[_current] = _editor.Apply(basis);
    }

    // What the editor gave back right after loading a child, before any change: the editor tidies some values
    // (the week plan, empty lists), so comparing with the stored settings would see changes nobody made.
    private readonly Dictionary<string, string> _baseline = new();
    private static string Ser(ChildLink l) => System.Text.Json.JsonSerializer.Serialize(Managed(l));

    private bool HasUnsaved()
    {
        var saved = _store.Load().Links;
        return _edits.Any(kv => saved.FirstOrDefault(l => l.Sid == kv.Key) is ChildLink s &&
            Ser(kv.Value) != (_baseline.TryGetValue(kv.Key, out var b) ? b : Ser(s)));
    }

    // The parts this window edits. The rest (lock, extra time, "no bedtime tonight") may change meanwhile
    // from the phone or the child's screen, so saving keeps the newest values of those.
    private static object Managed(ChildLink l) => new { l.ChildName, l.DailyLimitMinutes, l.BedtimeOn, l.BedtimeStart, l.BedtimeEnd, l.Week, l.Exceptions, l.Web };

    private static ChildLink Merge(ChildLink fresh, ChildLink edited) => fresh with
    {
        ChildName = edited.ChildName, DailyLimitMinutes = edited.DailyLimitMinutes, BedtimeOn = edited.BedtimeOn,
        BedtimeStart = edited.BedtimeStart, BedtimeEnd = edited.BedtimeEnd, Week = edited.Week, Exceptions = edited.Exceptions, Web = edited.Web,
    };

    private void SaveEdits()
    {
        _store.Update(s => s with { Links = s.Links.Select(l => _edits.TryGetValue(l.Sid, out var e) ? Merge(l, e) : l).ToList() });
        foreach (var kv in _edits) _baseline[kv.Key] = Ser(kv.Value);
        _edits.Clear();
    }

    private void ChildrenPage() => ChildrenPage(null);

    private void ChildrenPage(string? select)
    {
        Mark(0);
        KeepEditor();
        var links = _store.Load().Links.Select(l => _edits.TryGetValue(l.Sid, out var e) ? e : l).ToList();
        _current = select ?? (_current != null && links.Any(l => l.Sid == _current) ? _current : links.FirstOrDefault()?.Sid);
        _editor = null;

        var pick = new ChoiceBox(240) { Margin = new Padding(0, 4, 10, 0) };
        pick.SetItems(links.Select((l, i) => (l.ChildName, i)));
        var add = Ui.Button(Txt.S("+ Add a child", "+ Kind hinzufügen"));
        var remove = Ui.RemoveButton(Txt.S("Remove child", "Kind entfernen"));
        remove.Margin = new Padding(24, 0, 0, 0); // set apart from Add
        add.Click += (_, _) => AddChild();
        remove.Click += (_, _) => RemoveChild();
        var top = Ui.Row();
        top.Controls.AddRange(new Control[] { pick, add, remove });
        var content = new List<Control> { Ui.Heading(Txt.S("Children and rules", "Kinder und Regeln"), 20f), top };
        if (links.Count == 0)
        {
            content.Add(Ui.Text(Txt.S("No child is linked yet. Add one to set their rules.", "Noch kein Kind verknüpft. Füge eins hinzu, um Regeln festzulegen."), 10.5f, Ui.Fg));
            remove.Enabled = false;
        }
        else
        {
            var link = links.First(l => l.Sid == _current);
            pick.SelectedIndex = links.IndexOf(link);
            if (_store.Load().Links.FirstOrDefault(l => l.Sid == link.Sid) is ChildLink saved)
            {
                _todayBox = Ui.Boxed(TodayCard(saved), GlowTone.Violet);
                _todayKey = TodayKey(saved);
                content.Add(_todayBox);
            }
            _editor = new RulesEditor();
            _editor.Load(link);
            if (!_baseline.ContainsKey(link.Sid)) _baseline[link.Sid] = Ser(_editor.Apply(link));
            content.Add(_editor);
            pick.SelectedIndexChanged += (_, _) => { if (pick.SelectedIndex >= 0 && links[pick.SelectedIndex].Sid != _current) ChildrenPage(links[pick.SelectedIndex].Sid); };
        }
        ShowPage(content.ToArray());

        var save = Ui.Button(Txt.S("Save", "Speichern"), primary: true);
        save.Enabled = links.Count > 0;
        save.Click += (_, _) =>
        {
            if (_editor?.Problem() is string problem) { Say(problem); return; }
            KeepEditor();
            SaveEdits();
            Say(Txt.S("Saved. The new rules apply within a few seconds.", "Gespeichert. Die neuen Regeln gelten in wenigen Sekunden."));
        };
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        close.Click += (_, _) => Close();
        Buttons(save, close);
    }

    // A change from a phone (lock, more time, no bedtime tonight) shows here within a few seconds.
    private Panel? _todayBox;
    private string _todayKey = "";
    private readonly System.Windows.Forms.Timer _live = new() { Interval = 4000 };

    private static string TodayKey(ChildLink l) =>
        $"{l.Locked}|{l.ExtraMinutes}|{l.ExtraDate}|{l.LessMinutes}|{l.LessDate}|{l.BedtimeSkipDate}|{l.ChildName}|{new UsageStore().Get(l.Sid, DateOnly.FromDateTime(Preview.Now)) / 60}";

    private void RefreshToday()
    {
        if (_todayBox is not { IsDisposed: false } box || box.Parent is not Control parent || _current == null) return;
        if (_store.Load().Links.FirstOrDefault(l => l.Sid == _current) is not ChildLink saved) return;
        var key = TodayKey(saved);
        if (key == _todayKey) return;
        _todayKey = key;
        Frozen(parent, () =>
        {
            var at = parent.Controls.GetChildIndex(box);
            var fresh = Ui.Boxed(TodayCard(saved), GlowTone.Violet);
            parent.Controls.Add(fresh);
            parent.Controls.SetChildIndex(fresh, at);
            parent.Controls.Remove(box);
            box.Dispose();
            _todayBox = fresh;
        });
    }

    // Today at a glance, with the same quick actions as the phone app and the child's screen.
    private Control TodayCard(ChildLink saved)
    {
        var now = Preview.Now; // the PC's clock; the sample moment while pictures are taken
        var day = DateOnly.FromDateTime(now);
        var used = new UsageStore().Get(saved.Sid, day);
        var verdict = RuleEngine.Evaluate(saved, used, now);
        var limit = RuleEngine.LimitMinutes(saved, day);
        var left = RuleEngine.MinutesLeft(saved, used, now);
        var rule = RuleEngine.RuleFor(saved, day);
        var skipped = saved.BedtimeSkipDate == RuleEngine.TonightDate(saved, now);
        var state = verdict switch
        {
            Verdict.Locked => Txt.S("locked by a parent", "von Eltern gesperrt"),
            Verdict.Bedtime => Txt.S("bedtime", "Schlafenszeit"),
            Verdict.OutOfTime => Txt.S("time is up", "Zeit ist um"),
            _ => Txt.S("can use the PC", "darf den PC nutzen"),
        };
        var limitText = limit >= 1440 ? Txt.S("no limit", "unbegrenzt") : Txt.Minutes(limit);

        var col = Ui.Column(680);
        col.Controls.Add(Ui.Heading(Txt.S("Today", "Heute"), 13f));
        col.Controls.Add(Ui.Text(Txt.S($"{Txt.Minutes(used / 60)} used of {limitText} · {Txt.Minutes(left)} left · {state}",
                                       $"{Txt.Minutes(used / 60)} von {limitText} genutzt · noch {Txt.Minutes(left)} · {state}"), 10.5f, Ui.Fg));
        if (rule.BedtimeOn)
            col.Controls.Add(Ui.Text(skipped ? Txt.S("No bedtime tonight.", "Heute keine Schlafenszeit.")
                                             : Txt.S($"Bedtime {rule.Start:HH\\:mm} to {rule.End:HH\\:mm}.", $"Schlafenszeit {rule.Start:HH\\:mm} bis {rule.End:HH\\:mm}."), 9.5f));

        void Change(Func<ChildLink, ChildLink> f, string message)
        {
            KeepEditor();
            _store.Update(s => s with { Links = s.Links.Select(l => l.Sid == saved.Sid ? f(l) : l).ToList() });
            ChildrenPage(saved.Sid);
            Say(message);
        }
        var row = Ui.Row();
        row.Margin = new Padding(0, 4, 0, 0);
        var lockButton = Ui.Button(saved.Locked ? Txt.S("Unlock", "Entsperren") : Txt.S("Lock now", "Jetzt sperren"), primary: !saved.Locked);
        lockButton.Click += (_, _) => Change(l => l with { Locked = !l.Locked },
            saved.Locked ? Txt.S($"{saved.ChildName}'s PC is unlocked.", $"Der PC von {saved.ChildName} ist entsperrt.") : Txt.S($"{saved.ChildName}'s PC is locked.", $"Der PC von {saved.ChildName} ist gesperrt."));
        row.Controls.Add(lockButton);
        row.Controls.Add(new Label { Text = Txt.S("More time today:", "Mehr Zeit heute:"), AutoSize = true, ForeColor = Ui.Muted, Font = Ui.Body(10f), Margin = new Padding(14, 15, 6, 0) });
        foreach (var m in new[] { 15, 30, 60 })
        {
            var b = Ui.Button($"+{m}");
            b.MinimumSize = new Size(54, 48);
            b.Margin = new Padding(0, 0, 6, 0);
            // time that was taken away today is given back first, as from a phone
            b.Click += (_, _) => Change(l => RuleEngine.GiveBack(l, day, m, out var back) with { ExtraMinutes = RuleEngine.ExtraToday(l, day) + m - back, ExtraDate = day },
                Txt.S($"+{m} min for {saved.ChildName} today.", $"+{m} Min. für {saved.ChildName} heute."));
            row.Controls.Add(b);
        }
        if (rule.BedtimeOn)
        {
            var bed = Ui.Button(skipped ? Txt.S("Bedtime back on", "Schlafenszeit wieder an") : Txt.S("No bedtime tonight", "Heute keine Schlafenszeit"));
            bed.Click += (_, _) => Change(l => l with { BedtimeSkipDate = skipped ? null : RuleEngine.TonightDate(l, DateTime.Now) },
                skipped ? Txt.S("Bedtime is back on tonight.", "Die Schlafenszeit gilt heute wieder.") : Txt.S($"No bedtime tonight for {saved.ChildName}.", $"Heute keine Schlafenszeit für {saved.ChildName}."));
            row.Controls.Add(bed);
        }
        col.Controls.Add(row);
        if (rule.BedtimeOn && row.Controls[^1] is Button bedButton && row.Controls.Count > 5)
        {
            // Bedtime gets its own line under the time buttons, so the row never wraps in the middle.
            row.Controls.Remove(bedButton);
            bedButton.Margin = new Padding(0, 8, 0, 0);
            col.Controls.Add(bedButton);
        }
        return col;
    }

    private void AddChild()
    {
        var linked = _store.Load().Links.Select(l => l.Sid).ToHashSet();
        var me = SetupActions.CurrentUserSid;
        var free = _accounts.ListAccounts().Where(a => a.Sid != me && !linked.Contains(a.Sid) && !a.Sid.EndsWith("-500") && !a.Sid.EndsWith("-501")).ToList();
        using var dlg = new AddChildDialog(free);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Account == null) return;
        var a = dlg.Account;
        try { if (a.IsAdministrator && dlg.MakeStandard) _accounts.DemoteToStandard(a.Sid); }
        catch (Exception ex) { InApp.Show(this, Err(ex), "GuardianGate", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        var link = WeekModel.ToLink(new ChildLink(Guid.NewGuid().ToString("N")[..8], a.Name, a.Sid, 120, Web: new WebFilterSettings()), Presets.Week(Presets.All[1]));
        KeepEditor();
        _store.Update(s => s with { Links = s.Links.Where(l => l.Sid != a.Sid).Append(link).ToList() });
        ChildrenPage(a.Sid);
    }

    private void RemoveChild()
    {
        if (_current == null) return;
        var link = _store.Load().Links.FirstOrDefault(l => l.Sid == _current);
        if (link == null) return;
        var sure = InApp.Show(this,
            Txt.S($"Stop protecting {link.ChildName}? Their Windows account stays; time limits, bedtime and website rules end for them.",
                  $"{link.ChildName} nicht mehr schützen? Das Windows-Konto bleibt; Zeitlimit, Schlafenszeit und Webseiten-Regeln enden."),
            "GuardianGate", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            yes: Txt.S("Stop protecting", "Nicht mehr schützen"), no: Txt.S("Keep protecting", "Weiter schützen"), safe: DialogResult.No);
        if (sure != DialogResult.Yes) return;
        _store.Update(s => s with { Links = s.Links.Where(l => l.Sid != link.Sid).ToList() });
        _edits.Remove(link.Sid);
        SetupActions.RemoveBrowserRules(link.Sid);
        _current = null; _editor = null;
        ChildrenPage();
    }

    // ---------- activity ----------

    private void ActivityPage() => ActivityPage(null);

    private void ActivityPage(string? sid)
    {
        Mark(1);
        KeepEditor();
        _editor = null;
        var links = _store.Load().Links;
        var content = new List<Control> { Ui.Heading(Txt.S("Activity", "Aktivität"), 20f) };
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        close.Click += (_, _) => Close();
        if (links.Count == 0)
        {
            content.Add(Ui.Text(Txt.S("No child is linked yet.", "Noch kein Kind verknüpft."), 10.5f, Ui.Fg));
            ShowPage(content.ToArray()); Buttons(close); return;
        }
        var link = links.FirstOrDefault(l => l.Sid == sid) ?? links[0];
        var pick = new ChoiceBox(240) { Margin = new Padding(0, 0, 0, 10) };
        pick.SetItems(links.Select((l, i) => (l.ChildName, i)));
        pick.SelectedIndex = links.IndexOf(link);
        pick.SelectedIndexChanged += (_, _) => ActivityPage(links[pick.SelectedIndex].Sid);
        content.Add(pick);
        content.Add(Ui.Text(Txt.S("The last 7 days. Your child sees in their GuardianGate window that you can see this. Only app names are kept, never window titles or screens.",
                                  "Die letzten 7 Tage. Dein Kind sieht in seinem GuardianGate-Fenster, dass du das sehen kannst. Gespeichert werden nur App-Namen, nie Fenstertitel oder Bildschirminhalte."), 10f));

        var report = new CommandHandler(_store, _accounts.ListAccounts, new UsageStore().Get, now: () => Preview.Now, activity: new ActivityStore().Get).Report(link, 7);
        var days = Ui.Column(Ui.CardWidth - Ui.CardPad * 2);
        int weekUsed = 0, overDays = 0;
        foreach (var d in report["days"]!.AsArray().Reverse())
        {
            var date = DateOnly.ParseExact(d!["date"]!.GetValue<string>(), "yyyy-MM-dd");
            var used = d["usedMinutes"]!.GetValue<int>();
            var limit = d["limitMinutes"]!.GetValue<int>();
            var apps = d["apps"]!.AsArray().Take(3).Select(a => $"{a!["app"]!.GetValue<string>()} {Txt.Minutes(a["minutes"]!.GetValue<int>())}");
            var ev = d["events"]!.AsObject();
            int E(string k) => ev[k]?.GetValue<int>() ?? 0;
            var notes = new List<string>();
            if (E(ActivityEvents.ExtraMinutes) > 0) notes.Add(Txt.S($"+{E(ActivityEvents.ExtraMinutes)} min from a parent", $"+{E(ActivityEvents.ExtraMinutes)} Min. von Eltern"));
            if (E(ActivityEvents.ParentUnlock) > 0) notes.Add(Txt.S("unlocked by a parent", "von Eltern entsperrt"));
            if (E(ActivityEvents.BedtimeSkipped) > 0) notes.Add(Txt.S("no bedtime", "keine Schlafenszeit"));
            if (E(ActivityEvents.TimeUp) > 0) notes.Add(Txt.S($"signed out at the end {E(ActivityEvents.TimeUp)}×", $"am Ende abgemeldet {E(ActivityEvents.TimeUp)}×"));
            if (E(ActivityEvents.ScreenClosed) > 0) notes.Add(Txt.S($"tried to get around the notice {E(ActivityEvents.ScreenClosed)}×", $"Hinweis umgangen {E(ActivityEvents.ScreenClosed)}×"));
            if (E(ActivityEvents.WrongPassword) > 0) notes.Add(Txt.S($"wrong parent password {E(ActivityEvents.WrongPassword)}×", $"falsches Eltern-Passwort {E(ActivityEvents.WrongPassword)}×"));
            if (E(ActivityEvents.OtherBrowser) > 0) notes.Add(Txt.S($"{Txt.Minutes(E(ActivityEvents.OtherBrowser))} in a browser without the website rules", $"{Txt.Minutes(E(ActivityEvents.OtherBrowser))} in einem Browser ohne die Webseiten-Regeln"));
            if (E(ActivityEvents.ClockBack) > 0) notes.Add(Txt.S("PC clock set back", "PC-Uhr zurückgestellt"));
            if (E(ActivityEvents.WindowMissing) > 0) notes.Add(Txt.S("GuardianGate's window could not run", "GuardianGate-Fenster konnte nicht laufen"));

            weekUsed += used; if (used > limit && limit is > 0 and < 1440) overDays++;
            // one list row per day: the day and the time on top, the bar, then the apps
            var inner = Ui.CardWidth - Ui.CardPad * 2;
            var head = Ui.ListRow(Txt.Date(date), null,
                new Label { Text = Txt.Minutes(used), AutoSize = true, Font = Ui.Body(10.5f, FontStyle.Bold), ForeColor = used > limit && limit < 1440 ? Ui.AccentHi : Ui.Fg, Margin = Padding.Empty, BackColor = Color.Transparent },
                new Label { Text = "/ " + (limit >= 1440 ? Txt.S("no limit", "unbegrenzt") : Txt.Minutes(limit)), AutoSize = true, Font = Ui.Body(10f), ForeColor = Ui.Muted, Margin = new Padding(4, 1, 0, 0), BackColor = Color.Transparent });
            ((ListRowPanel)head).LastRow = true;
            head.Width = inner;
            var block = Ui.Column(inner);
            block.Margin = Padding.Empty;
            block.Controls.Add(head);
            block.Controls.Add(new UsageBar(used, limit, inner) { Margin = new Padding(0, 0, 0, 8) });
            var detail = string.Join(" · ", apps.Concat(notes));
            if (detail.Length > 0) block.Controls.Add(Ui.Text(detail, 9.5f, Ui.Muted, inner));
            days.Controls.Add(block);
            days.Controls.Add(new RuleLine(inner) { Margin = new Padding(0, 2, 0, 0) });
        }
        if (days.Controls.Count > 0) days.Controls.RemoveAt(days.Controls.Count - 1); // no line under the last day
        // the week at a glance, on a display panel with the time in dots
        var week = Ui.Column(Ui.CardWidth - Ui.CardPad * 2);
        week.Controls.Add(Ui.Caption(Txt.S("This week", "Diese Woche")));
        week.Controls.Add(new DotText { Dot = 5f, Text = DotText.Duration(weekUsed) });
        week.Controls.Add(Ui.Text(Txt.S($"About {Txt.Minutes(weekUsed / 7)} a day", $"Etwa {Txt.Minutes(weekUsed / 7)} am Tag")
            + (overDays > 0 ? Txt.S($" · over the limit on {Txt.Days(overDays)}", $" · an {Txt.Days(overDays)} über dem Limit") : Txt.S(" · always inside the limit", " · immer im Limit")), 10f, Ui.BodyFg));
        content.Add(Ui.Boxed(week, GlowTone.Violet));
        content.Add(Ui.Boxed(days));
        ShowPage(content.ToArray());
        Buttons(close);
    }

    // ---------- phones ----------

    private async void PhonesPage()
    {
        Mark(2);
        KeepEditor();
        _editor = null;
        var status = Ui.Text("", 10f, Ui.Muted);
        var code = new Label { AutoSize = true, Font = Ui.Mono(18f), ForeColor = Ui.AccentHi, Margin = new Padding(0, 4, 0, 4), Visible = false };
        var qr = new PictureBox { SizeMode = PictureBoxSizeMode.AutoSize, Visible = false, Margin = new Padding(0, 6, 0, 6) };
        var copy = Ui.Button(Txt.S("Copy link", "Link kopieren"));
        copy.Visible = false;
        string? link = null;
        copy.Click += (_, _) => { if (link != null) { Clipboard.SetText(link); Say(Txt.S("Link copied.", "Link kopiert.")); status.Text = Txt.S("Link copied. It holds the phone's key: send it only to your own phone.", "Link kopiert. Er enthält den Schlüssel des Handys: Schick ihn nur an dein eigenes Handy."); } };
        // The paired phones as list rows (the design's .list), each with its own Remove button.
        var list = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = Padding.Empty };
        var listBox = Ui.Boxed(list);
        var pair = Ui.Button(Txt.S("Pair a phone", "Handy koppeln"), primary: true);
        var row = Ui.Row(); row.Controls.Add(pair); row.Margin = new Padding(0, 4, 0, 10);
        var cfg = RelayConfigStore.Load();
        // Without a relay there is nothing to wait for: what the list and the line under it say is known now and is
        // part of the page from the start. Put in after the page stood, it made the whole page lay itself out and
        // draw itself a second time, which took longer than everything else on this page together.
        void NoRelayYet()
        {
            list.Controls.Add(Ui.Text(Txt.S("No phone yet.", "Noch kein Handy."), 10.5f, Ui.Fg));
            status.Text = Txt.S("This PC is not connected to the relay yet. \"Pair a phone\" connects it.", "Dieser PC ist noch nicht mit dem Relay verbunden. \"Handy koppeln\" verbindet ihn.");
        }
        if (cfg == null) NoRelayYet();

        // The same warning as in the web settings window: the data folder had been made by another account, so every
        // phone was unpaired. This window opens only when the web one cannot, and then it is the only place to say so.
        var unpaired = Ui.Text(FolderNote.PhonesNeedPairing(DateTime.UtcNow) ? PhonesUnpairedText : "", 10.5f, Ui.Warm);
        unpaired.Visible = unpaired.Text.Length > 0;
        ShowPage(Ui.Heading(Txt.S("Phones", "Handys"), 20f), unpaired,
             Ui.Text(Txt.S("A paired phone can see the time used and change the rules from anywhere. Click Pair a phone and scan the QR code with the phone's camera. Messages between the phone and this PC are end-to-end encrypted: the relay passes them on without being able to read them.",
                           "Ein gekoppeltes Handy sieht die genutzte Zeit und kann die Regeln von überall ändern. Klicke auf Handy koppeln und scanne den QR-Code mit der Kamera des Handys. Nachrichten zwischen Handy und diesem PC sind Ende-zu-Ende-verschlüsselt: Das Relay reicht sie weiter, ohne sie lesen zu können."), 10.5f),
             new Label { Text = RelayConfigStore.AppUrl(cfg?.RelayUrl ?? RelayHosts.Pick(DefaultRelay)), AutoSize = true, Font = Ui.Mono(11f), ForeColor = Ui.Fg, Margin = new Padding(0, 0, 0, 10) },
             listBox, status, row, qr, code, copy, Ui.Boxed(LocalLinkBox()));
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        close.Click += (_, _) => Close();
        Buttons(close);

        List<RelayConfigStore.PhoneInfo> phones = new();
        async Task Reload()
        {
            foreach (var c in list.Controls.Cast<Control>().ToList()) c.Dispose();
            list.Controls.Clear();
            if (cfg == null) { NoRelayYet(); return; }
            try
            {
                phones = await RelayConfigStore.ListPhonesAsync(cfg);
                foreach (var p in phones)
                {
                    var paired = p.AddedAt is long ms ? Txt.S("Paired ", "Gekoppelt ") + DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime.ToString("g") : null;
                    if (PhoneLastSeen.For(p.Id) is { } last)
                        paired += "\n" + (last.Ok
                            ? Txt.S($"Last change: {last.Type} at {last.At:t}, done", $"Letzte Änderung: {last.Type} um {last.At:t}, erledigt")
                            : last.Why == "too old"
                                ? Txt.S($"Last message at {last.At:t} was refused: the phone's clock is off by more than 5 minutes", $"Letzte Nachricht um {last.At:t} abgelehnt: Die Uhr des Handys geht mehr als 5 Minuten falsch")
                                : Txt.S($"Last message at {last.At:t} did not work: {last.Why}", $"Letzte Nachricht um {last.At:t} hat nicht geklappt: {last.Why}"));
                    var remove = Ui.SmallButton(Txt.S("Remove", "Entfernen"));
                    remove.ForeColor = Ui.Danger;
                    var phone = p;
                    remove.Click += async (_, _) => await Remove(phone);
                    list.Controls.Add(Ui.ListRow(p.Name, paired, Ui.Tag(p.Online ? Txt.S("Online", "Online") : Txt.S("Offline", "Offline"), p.Online ? "ok" : "warn"), remove));
                }
                if (phones.Count == 0) list.Controls.Add(Ui.Text(Txt.S("No phone is paired yet.", "Noch kein Handy gekoppelt."), 10.5f, Ui.Fg));
                status.Text = "";
            }
            catch (Exception ex) { status.Text = Txt.S("The relay could not be reached: ", "Das Relay ist nicht erreichbar: ") + ex.Message; }
        }

        async Task Remove(RelayConfigStore.PhoneInfo phone)
        {
            if (cfg == null) return;
            if (InApp.Show(this, Txt.S($"Remove \"{phone.Name}\"? It can no longer see or change anything.", $"\"{phone.Name}\" entfernen? Es kann dann nichts mehr sehen oder ändern."),
                    "GuardianGate", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    yes: Txt.S("Remove phone", "Handy entfernen"), no: Txt.S("Keep phone", "Handy behalten"), safe: DialogResult.No) != DialogResult.Yes) return;
            try { await RelayConfigStore.RevokePhoneAsync(cfg, phone.Id); } catch (Exception ex) { status.Text = ex.Message; return; }
            Say(Txt.S($"{phone.Name} removed.", $"{phone.Name} entfernt."));
            await Reload();
        }

        pair.Click += async (_, _) =>
        {
            pair.Enabled = false;
            try
            {
                var (c, l) = Preview.On
                    ? ("K7QF3MZP", RelayConfigStore.PairingLink(DefaultRelay, "K7QF3MZP", new byte[32]))
                    : await RelayConfigStore.NewPairingAsync(cfg?.RelayUrl ?? DefaultRelay);
                cfg = RelayConfigStore.Load();
                link = l;
                qr.Image?.Dispose();
                qr.Image = QrPicture.Make(QrCode.EncodeText(l), 6);
                qr.Visible = copy.Visible = code.Visible = true;
                code.Text = Txt.S("Code: ", "Code: ") + RelayConfigStore.FormatCode(c);
                await Reload();
                status.Text = Txt.S("Scan the QR code with the phone's camera within 10 minutes. It works once.", "Scanne den QR-Code innerhalb von 10 Minuten mit der Kamera des Handys. Er funktioniert einmal.");
            }
            catch (Exception ex) { status.Text = Txt.S("The relay could not be reached: ", "Das Relay ist nicht erreichbar: ") + ex.Message; }
            finally { pair.Enabled = true; }
        };

        if (cfg != null) await Reload(); // the paired phones come from the relay
    }

    private Control LocalLinkBox()
    {
        var col = Ui.Column(640);
        col.Controls.Add(Ui.Heading(Txt.S("Direct link on the home Wi-Fi", "Direkte Verbindung im WLAN zu Hause"), 13f));
        col.Controls.Add(Ui.Text(Txt.S("For the installed GuardianGate phone app: at home it talks to this PC directly, also when the internet is down. Other devices on your network can reach the port, but nothing works without a paired phone's key. The web app in the browser always uses the relay.",
                                       "Für die installierte GuardianGate-Handy-App: Zu Hause spricht sie direkt mit diesem PC, auch wenn das Internet weg ist. Andere Geräte im Netz erreichen den Port, aber ohne den Schlüssel eines gekoppelten Handys geht nichts. Die Web-App im Browser nutzt immer das Relay."), 10f));
        var box = new Toggle { Checked = _store.Load().LocalLink, Font = Ui.Body(10.5f), ForeColor = Ui.Fg,
            Text = Txt.S($"Allow the direct link (port {LocalLink.Port}, only from this home network)", $"Direkte Verbindung erlauben (Port {LocalLink.Port}, nur aus diesem Heimnetz)") };
        var note = Ui.Text("", 9.5f, Ui.Accent);
        box.CheckedChanged += (_, _) =>
        {
            _store.Update(s => s with { LocalLink = box.Checked });
            Say(box.Checked ? Txt.S("Direct link on.", "Direkte Verbindung an.") : Txt.S("Direct link off.", "Direkte Verbindung aus."));
            note.Text = box.Checked
                ? Txt.S("On within 15 seconds. The phone learns the address the next time it connects through the relay.", "In 15 Sekunden an. Das Handy lernt die Adresse, wenn es sich das nächste Mal über das Relay verbindet.")
                : Txt.S("Off. Phones use the relay again.", "Aus. Handys nutzen wieder das Relay.");
        };
        col.Controls.AddRange(new Control[] { box, note });
        return col;
    }

    // ---------- protection ----------

    private void ProtectionPage()
    {
        Mark(3);
        KeepEditor();
        _editor = null;
        var checks = Ui.List(ProtectionChecks.Run().Select(c => Ui.CheckRow(c.Ok, c.Text)));
        var on = SetupActions.ProtectionOn;
        var toggle = Ui.Button(on ? Txt.S("Turn protection off", "Schutz ausschalten") : Txt.S("Turn protection on", "Schutz einschalten"), primary: !on);
        toggle.Click += (_, _) =>
        {
            if (on && InApp.Show(this,
                    Txt.S("Turn protection off? Until you turn it on again, there are no time limits, bedtimes or website rules on this PC.",
                          "Schutz ausschalten? Bis du ihn wieder einschaltest, gibt es auf diesem PC keine Zeitlimits, Schlafenszeiten oder Webseiten-Regeln."),
                    "GuardianGate", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    yes: Txt.S("Turn off", "Ausschalten"), no: Txt.S("Keep protection on", "Schutz eingeschaltet lassen"), safe: DialogResult.No) != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            try { SetupActions.SetProtection(!on); }
            catch (Exception ex) { InApp.Show(this, Err(ex), "GuardianGate", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { Cursor = Cursors.Default; }
            ProtectionPage();
        };
        var uninstall = Ui.Button(Txt.S("Uninstall GuardianGate…", "GuardianGate deinstallieren…"));
        uninstall.Click += (_, _) =>
        {
            using var u = new UninstallForm();
            u.ShowDialog(this);
            if (!SetupActions.IsInstalled) Close();
        };
        var actions = Ui.Row(); actions.Controls.AddRange(new Control[] { toggle, uninstall });

        // Web filter for the whole PC (DNS).
        var dns = Ui.Column(640);
        dns.Controls.Add(Ui.Heading(Txt.S("Web filter for the whole PC", "Webfilter für den ganzen PC"), 13f));
        dns.Controls.Add(Ui.Text(Txt.S("For the whole PC, every account including yours, through Cloudflare's free family DNS. Edge, Chrome and Firefox cannot use their own secure DNS, and well-known public DNS servers are blocked while it is on. VPNs and other secure-DNS servers can still go around it.",
                                       "Für den ganzen PC, jedes Konto, auch deins, über das kostenlose Familien-DNS von Cloudflare. Edge, Chrome und Firefox können ihr eigenes sicheres DNS nicht nutzen, und bekannte öffentliche DNS-Server sind gesperrt, solange er an ist. VPNs und andere sichere DNS-Server können ihn trotzdem umgehen."), 10f));
        var current = DnsFilter.Normalize(_store.Load().DnsFilter);
        var dnsStatus = Ui.Text("", 9.5f, Ui.Accent);
        foreach (var (level, label) in new[]
        {
            (DnsFilter.Off, Txt.S("Off", "Aus")),
            (DnsFilter.Malware, Txt.S("Block dangerous sites (malware, phishing)", "Gefährliche Seiten sperren (Schadsoftware, Phishing)")),
            (DnsFilter.Family, Txt.S("Also block adult content", "Auch Inhalte für Erwachsene sperren")),
        })
        {
            var radio = new Radio { Text = label, Checked = current == level };
            radio.CheckedChanged += (_, _) =>
            {
                if (!radio.Checked) return;
                _store.Update(s => s with { DnsFilter = level });
                Cursor = Cursors.WaitCursor;
                try { DnsFilter.Apply(level); Say(Txt.S("Done. Open web pages may need a reload.", "Erledigt. Offene Webseiten brauchen eventuell ein Neuladen.")); }
                catch (Exception ex) { Say(Err(ex), error: true); }
                finally { Cursor = Cursors.Default; }
            };
            dns.Controls.Add(radio);
        }
        dns.Controls.Add(dnsStatus);

        // Who is signed in right now, and whether their time counts.
        var signedIn = Ui.Column(640);
        signedIn.Controls.Add(Ui.Heading(Txt.S("Signed in now", "Gerade angemeldet"), 13f));
        var linked = _store.Load().Links;
        var sessions = SessionApi.List();
        if (sessions.Count == 0) signedIn.Controls.Add(Ui.Text(Txt.S("Nobody.", "Niemand."), 10.5f, Ui.Fg));
        foreach (var s in sessions)
        {
            var child = linked.FirstOrDefault(l => l.Sid == s.Sid);
            var who = child != null ? $"{child.ChildName} ({s.User})" : s.User;
            var what = child == null ? Txt.S("not limited", "nicht eingeschränkt")
                : s.Locked ? Txt.S("lock screen: time stops", "Sperrbildschirm: Zeit läuft nicht")
                : RuleEngine.CountsAsUse(s) ? Txt.S("using the PC: time counts", "nutzt den PC: Zeit läuft")
                : Txt.S("in the background: time stops", "im Hintergrund: Zeit läuft nicht");
            signedIn.Controls.Add(Ui.ListRow(who, what, Ui.Tag(child == null ? Txt.S("Parent", "Eltern") : RuleEngine.CountsAsUse(s) && !s.Locked ? Txt.S("Counting", "Zählt") : Txt.S("Paused", "Pause"), child == null ? "ok" : "warn")));
        }
        ShowPage(Ui.Heading(Txt.S("Protection", "Schutz"), 20f), checks,
             Ui.Text(Txt.S("Turning protection off or uninstalling needs this administrator account, so your children cannot do it.",
                           "Schutz ausschalten oder deinstallieren geht nur mit diesem Administrator-Konto, deine Kinder können es nicht."), 10.5f),
             actions, Ui.Boxed(UpdatesBox()), Ui.Boxed(dns), Ui.Boxed(signedIn), Ui.Boxed(ProblemReports()));
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        close.Click += (_, _) => Close();
        Buttons(close);
    }
    // Automatic updates: on unless the parent turns them off.
    private Control UpdatesBox()
    {
        var col = Ui.Column(Ui.CardWidth - Ui.CardPad * 2);
        col.Controls.Add(Ui.Heading(Txt.S("Updates", "Updates"), 13f));
        col.Controls.Add(Ui.Text(Txt.S($"This is version {SetupActions.Version}. New versions come from the GuardianGate releases on GitHub and are installed by themselves. Children, rules, used time and paired phones stay as they are; a copy of all settings is saved before each update.",
                                       $"Das ist Version {SetupActions.Version}. Neue Versionen kommen aus den GuardianGate-Releases auf GitHub und werden von selbst installiert. Kinder, Regeln, genutzte Zeit und gekoppelte Handys bleiben, wie sie sind; vor jedem Update wird eine Kopie aller Einstellungen gespeichert."), 10f, null, Ui.CardWidth - Ui.CardPad * 2));
        var on = new Toggle { Checked = _store.Load().AutoUpdate != false, TextWidth = 460, Text = Txt.S("Install updates automatically", "Updates automatisch installieren") };
        on.CheckedChanged += (_, _) =>
        {
            _store.Update(s => s with { AutoUpdate = on.Checked });
            Say(on.Checked ? Txt.S("Updates are installed automatically.", "Updates werden automatisch installiert.") : Txt.S("Automatic updates are off.", "Automatische Updates sind aus."));
        };
        col.Controls.Add(on);
        return col;
    }

    // Problem reports GuardianGate wrote when something went wrong, with Copy and Report on GitHub.
    private Control ProblemReports()
    {
        var col = Ui.Column(Ui.CardWidth - Ui.CardPad * 2);
        col.Controls.Add(Ui.Heading(Txt.S("Problem reports", "Problemberichte"), 13f));
        col.Controls.Add(Ui.Text(Txt.S("When something goes wrong, GuardianGate writes a short report (no passwords, rules or names). Copy it and open an issue on GitHub so it can be fixed.",
                                       "Wenn etwas schiefgeht, schreibt GuardianGate einen kurzen Bericht (ohne Passwörter, Regeln oder Namen). Kopiere ihn und öffne ein Issue auf GitHub, damit es behoben werden kann."), 10f, null, Ui.CardWidth - Ui.CardPad * 2));
        var reports = CrashLog.Recent();
        if (reports.Count == 0) col.Controls.Add(Ui.Text(Txt.S("No problems so far.", "Bisher keine Probleme."), 10.5f, Ui.Fg));
        var rows = new List<Control>();
        foreach (var (path, at) in reports)
        {
            string text;
            try { text = File.ReadAllText(path); } catch (Exception ex) { text = ex.Message; }
            var part = text.Split('\n').FirstOrDefault(l => l.StartsWith("Part: "))?.Substring(6).Trim() ?? "";
            var error = text.Split('\n').SkipWhile(l => l.Trim().Length > 0).Skip(1).FirstOrDefault()?.Trim() ?? "";
            var copy = Ui.SmallButton(Txt.S("Copy", "Kopieren"));
            copy.Click += (_, _) => { try { Clipboard.SetText(text); Say(Txt.S("Report copied.", "Bericht kopiert.")); } catch (Exception) { } };
            var report = Ui.SmallButton(Txt.S("Report", "Melden"), primary: true);
            report.Click += (_, _) => { CrashLog.Report(text); Say(Txt.S("Copied. Paste it into the new issue.", "Kopiert. Füge ihn im neuen Issue ein.")); };
            rows.Add(Ui.ListRow(at.ToString("g") + (part.Length > 0 ? "  ·  " + part : ""), error.Length > 70 ? error[..70] + "…" : error, copy, report));
        }
        if (rows.Count > 0) col.Controls.Add(Ui.List(rows, Ui.CardWidth - Ui.CardPad * 2));
        var open = Ui.Button(Txt.S("Open GitHub issues", "GitHub-Issues öffnen"));
        open.Margin = new Padding(0, 6, 0, 0);
        open.Click += (_, _) => WebUi.OpenOutside(CrashLog.IssueUrl);
        col.Controls.Add(open);
        return col;
    }
}

// A QR code as a picture: black on white with the usual quiet border, so every phone camera reads it.
internal static class QrPicture
{
public static Bitmap Make(QrCode qr, int scale)
{
    const int border = 4;
    var size = (qr.Size + border * 2) * scale;
    var bmp = new Bitmap(size, size);
    using var g = Graphics.FromImage(bmp);
    g.Clear(Color.White);
    for (var y = 0; y < qr.Size; y++)
        for (var x = 0; x < qr.Size; x++)
            if (qr[x, y]) g.FillRectangle(Brushes.Black, (x + border) * scale, (y + border) * scale, scale, scale);
    return bmp;
}
}

// Time used against the limit as a bar of dots: light inside the limit, purple once over.
internal sealed class UsageBar : Control
{
    private readonly int _used, _limit;
    private float _shown;

    public UsageBar(int used, int limit, int width = 260)
    {
        _used = used; _limit = limit;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(width, 8); BackColor = Color.Transparent;
        // its dots light up once when the page opens (at once when Windows animations are off)
        HandleCreated += (_, _) => Anim.Run(this, 350, t => { _shown = t; Invalidate(); });
    }

    private bool Over => _limit > 0 && _limit < 1440 && _used > _limit;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        var share = _limit is <= 0 or >= 1440 ? (_used > 0 ? 0.25 : 0) : Math.Min(1.0, _used / (double)_limit);
        Anim.DotBar(g, new RectangleF(0, 0, Width, Height), (float)(share * _shown), Over ? Ui.Accent : Ui.Fg);
    }
}
// Pick the child's Windows account: the accounts as list rows with a round choice on the right.
internal sealed class AddChildDialog : Form
{
    private readonly FlowLayoutPanel _rows = new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent, Margin = Padding.Empty };
    private readonly Toggle _standard = new()
    {
        Checked = true, TextWidth = 420, Margin = new Padding(0, 10, 0, 0),
        Text = Txt.S("Make it a standard account (recommended)", "In ein Standard-Konto umwandeln (empfohlen)"),
    };
    private readonly List<WinAccount> _accounts;
    private readonly List<Radio> _picks = new();
    private int _picked = -1;
    public WinAccount? Account { get; private set; }
    public bool MakeStandard => _standard.Checked;

    public AddChildDialog(List<WinAccount> free)
    {
        _accounts = free;
        Text = Txt.S("Add a child", "Kind hinzufügen");
        Fill();
        var create = Ui.Button(Txt.S("+ New account", "+ Neues Konto"));
        create.Margin = new Padding(0, 4, 0, 0);
        create.Click += (_, _) =>
        {
            using var dlg = new NewAccountDialog();
            if (dlg.ShowDialog(this) != DialogResult.OK || dlg.NewAccount == null) return;
            _accounts.Add(dlg.NewAccount);
            Fill();
            Pick(_accounts.Count - 1);
        };
        var ok = Ui.Button(Txt.S("Add", "Hinzufügen"), primary: true);
        var cancel = Ui.Button(Txt.S("Cancel", "Abbrechen"));
        ok.Click += (_, _) =>
        {
            if (_picked < 0) return;
            Account = _accounts[_picked];
            DialogResult = DialogResult.OK;
        };
        var col = Ui.Column(560);
        col.Controls.AddRange(new Control[]
        {
            Ui.Text(Txt.S("Pick your child's Windows account, or create a new one.", "Wähle das Windows-Konto deines Kindes oder lege ein neues an."), 10.5f, Ui.Muted, 520),
            Ui.List(new Control[] { _rows }, 500), create, _standard,
        });
        _standard.Visible = false;
        Ui.Dialog(this, Text, col, ok, cancel);
    }

    private void Pick(int i)
    {
        _picked = i;
        for (var n = 0; n < _picks.Count; n++) _picks[n].Checked = n == i;
        _standard.Visible = i >= 0 && _accounts[i].IsAdministrator;
    }

    private void Fill()
    {
        foreach (var c in _rows.Controls.Cast<Control>().ToList()) c.Dispose();
        _rows.Controls.Clear();
        _picks.Clear();
        if (_accounts.Count == 0)
            _rows.Controls.Add(Ui.Text(Txt.S("There is no other account yet. Create one below.", "Es gibt noch kein anderes Konto. Lege unten eins an."), 10.5f, Ui.Fg));
        for (var i = 0; i < _accounts.Count; i++)
        {
            var a = _accounts[i];
            var n = i;
            var radio = new Radio { Text = "", AccessibleName = a.Name, Size = new Size(26, 26), Margin = Padding.Empty };
            radio.Click += (_, _) => Pick(n);
            _picks.Add(radio);
            var row = Ui.ListRow(a.Name, a.IsAdministrator ? Txt.S("Administrator", "Administrator") : Txt.S("Standard account", "Standard-Konto"), radio);
            row.Cursor = Cursors.Hand;
            foreach (var c in new[] { row }.Concat(row.Controls.Cast<Control>()).Concat(row.Controls.Cast<Control>().SelectMany(x => x.Controls.Cast<Control>())))
                if (c != radio) c.Click += (_, _) => Pick(n);
            row.Width = 500;
            _rows.Controls.Add(row);
        }
        if (_rows.Controls.Count > 0 && _rows.Controls[^1] is ListRowPanel last) last.LastRow = true;
        if (_picked >= _accounts.Count) _picked = -1;
        Pick(_picked);
    }
}
