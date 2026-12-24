using System.Drawing;
using System.Windows.Forms;

namespace GuardianGate.Service;

// GuardianGate settings (Start menu). Runs as administrator: children and their rules, phones, protection on/off, uninstall.
internal sealed class SettingsForm : ParentWindow
{
    private const string DefaultRelay = "https://guardiangate-relay.dgaberstein.workers.dev";
    private readonly SettingsStore _store = new();
    private readonly AccountService _accounts = new();
    private readonly Dictionary<string, ChildLink> _edits = new();
    private readonly List<Button> _nav = new();
    private RulesEditor? _editor;
    private string? _current;

    public SettingsForm() : base(Txt.S("GuardianGate settings", "GuardianGate-Einstellungen"))
    {
        Header.Text = Txt.S($"Settings · version {SetupActions.Version}", $"Einstellungen · Version {SetupActions.Version}");
        var nav = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 190, FlowDirection = FlowDirection.TopDown, BackColor = Ui.Card, Padding = new Padding(12, 18, 12, 12) };
        nav.Paint += (_, e) => { using var line = new Pen(Ui.Line); e.Graphics.DrawLine(line, nav.Width - 1, 0, nav.Width - 1, nav.Height); };
        foreach (var (label, open) in new (string, Action)[]
        {
            (Txt.S("Children and rules", "Kinder und Regeln"), ChildrenPage),
            (Txt.S("Activity", "Aktivität"), ActivityPage),
            (Txt.S("Phones", "Handys"), PhonesPage),
            (Txt.S("Protection", "Schutz"), ProtectionPage),
        })
        {
            var b = new Button
            {
                Text = label, Width = 164, Height = 38, FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft, Font = Ui.Body(10.5f),
                ForeColor = Ui.Ink, BackColor = Ui.Card, Margin = new Padding(0, 0, 0, 4), Cursor = Cursors.Hand, Padding = new Padding(8, 0, 0, 0),
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Ui.Paper;
            b.Click += (_, _) => { Select(b); open(); };
            _nav.Add(b);
            nav.Controls.Add(b);
        }
        Controls.Add(nav);
        Controls.SetChildIndex(nav, 1); // docked after the header and footer, before the page
        FormClosing += (_, e) =>
        {
            KeepEditor();
            if (!HasUnsaved()) return;
            var answer = MessageBox.Show(this, Txt.S("Save your changes?", "Änderungen speichern?"), "GuardianGate", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) e.Cancel = true;
            else if (answer == DialogResult.Yes) SaveEdits();
        };
        Shown += (_, _) => { Select(_nav[0]); ChildrenPage(); };
    }

    private void Select(Button chosen)
    {
        foreach (var b in _nav)
        {
            var on = b == chosen;
            b.BackColor = on ? Ui.Moss : Ui.Card;
            b.ForeColor = on ? Ui.Forest : Ui.Ink;
            b.Font = Ui.Body(10.5f, on ? FontStyle.Bold : FontStyle.Regular);
        }
    }

    // ---------- children and rules ----------

    private void KeepEditor()
    {
        if (_editor == null || _current == null) return;
        var basis = _edits.TryGetValue(_current, out var e) ? e : _store.Load().Links.FirstOrDefault(l => l.Sid == _current);
        if (basis != null) _edits[_current] = _editor.Apply(basis);
    }

    private bool HasUnsaved()
    {
        var saved = _store.Load().Links;
        return _edits.Any(kv => saved.FirstOrDefault(l => l.Sid == kv.Key) is ChildLink s &&
            System.Text.Json.JsonSerializer.Serialize(Managed(s)) != System.Text.Json.JsonSerializer.Serialize(Managed(kv.Value)));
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
        _edits.Clear();
    }

    private void ChildrenPage() => ChildrenPage(null);

    private void ChildrenPage(string? select)
    {
        KeepEditor();
        var links = _store.Load().Links.Select(l => _edits.TryGetValue(l.Sid, out var e) ? e : l).ToList();
        _current = select ?? (_current != null && links.Any(l => l.Sid == _current) ? _current : links.FirstOrDefault()?.Sid);
        _editor = null;

        var pick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240, Font = Ui.Body(11f) };
        pick.Items.AddRange(links.Select(l => (object)l.ChildName).ToArray());
        var add = Ui.Button(Txt.S("+ Add a child", "+ Kind hinzufügen"));
        var remove = Ui.Button(Txt.S("Remove child", "Kind entfernen"));
        add.Click += (_, _) => AddChild();
        remove.Click += (_, _) => RemoveChild();
        var top = Ui.Row();
        top.Controls.AddRange(new Control[] { pick, add, remove });
        var status = Ui.Text("", 10f, Ui.Forest);

        var content = new List<Control> { Ui.Heading(Txt.S("Children and rules", "Kinder und Regeln"), 20f), top, status };
        if (links.Count == 0)
        {
            content.Add(Ui.Text(Txt.S("No child is linked yet. Add one to set their rules.", "Noch kein Kind verknüpft. Füge eins hinzu, um Regeln festzulegen."), 10.5f, Ui.Ink));
            remove.Enabled = false;
        }
        else
        {
            var link = links.First(l => l.Sid == _current);
            pick.SelectedIndex = links.IndexOf(link);
            _editor = new RulesEditor();
            _editor.Load(link);
            content.Add(_editor);
            pick.SelectedIndexChanged += (_, _) => { if (pick.SelectedIndex >= 0 && links[pick.SelectedIndex].Sid != _current) ChildrenPage(links[pick.SelectedIndex].Sid); };
        }
        ShowPage(content.ToArray());

        var save = Ui.Button(Txt.S("Save", "Speichern"), primary: true);
        save.Enabled = links.Count > 0;
        save.Click += (_, _) =>
        {
            KeepEditor();
            SaveEdits();
            status.Text = Txt.S("Saved. The new rules apply within a few seconds.", "Gespeichert. Die neuen Regeln gelten in wenigen Sekunden.");
        };
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        close.Click += (_, _) => Close();
        Buttons(save, close);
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
        catch (Exception ex) { MessageBox.Show(this, Err(ex), "GuardianGate", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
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
        var sure = MessageBox.Show(this,
            Txt.S($"Stop protecting {link.ChildName}? Their Windows account stays; time limits, bedtime and website rules end for them.",
                  $"{link.ChildName} nicht mehr schützen? Das Windows-Konto bleibt; Zeitlimit, Schlafenszeit und Webseiten-Regeln enden."),
            "GuardianGate", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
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
        KeepEditor();
        _editor = null;
        var links = _store.Load().Links;
        var content = new List<Control> { Ui.Heading(Txt.S("Activity", "Aktivität"), 20f) };
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        close.Click += (_, _) => Close();
        if (links.Count == 0)
        {
            content.Add(Ui.Text(Txt.S("No child is linked yet.", "Noch kein Kind verknüpft."), 10.5f, Ui.Ink));
            ShowPage(content.ToArray()); Buttons(close); return;
        }
        var link = links.FirstOrDefault(l => l.Sid == sid) ?? links[0];
        var pick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240, Font = Ui.Body(11f) };
        pick.Items.AddRange(links.Select(l => (object)l.ChildName).ToArray());
        pick.SelectedIndex = links.IndexOf(link);
        pick.SelectedIndexChanged += (_, _) => ActivityPage(links[pick.SelectedIndex].Sid);
        content.Add(pick);
        content.Add(Ui.Text(Txt.S("The last 7 days. Your child sees in their GuardianGate window that you can see this. Only app names are kept, never window titles or screens.",
                                  "Die letzten 7 Tage. Dein Kind sieht in seinem GuardianGate-Fenster, dass du das sehen kannst. Gespeichert werden nur App-Namen, nie Fenstertitel oder Bildschirminhalte."), 10f));

        var report = new CommandHandler(_store, _accounts.ListAccounts, new UsageStore().Get, activity: new ActivityStore().Get).Report(link, 7);
        var days = Ui.Column(700);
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

            var row = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
            row.Controls.Add(new Label { Text = date.ToString("ddd dd.MM."), AutoSize = true, Font = Ui.Body(10f, FontStyle.Bold), ForeColor = Ui.Ink, Margin = new Padding(0, 2, 12, 0), Width = 90 });
            row.Controls.Add(new UsageBar(used, limit) { Margin = new Padding(0, 4, 12, 0) });
            row.Controls.Add(new Label
            {
                Text = $"{Txt.Minutes(used)} / {(limit >= 1440 ? Txt.S("no limit", "unbegrenzt") : Txt.Minutes(limit))}", AutoSize = true, ForeColor = Ui.Ink, Margin = new Padding(0, 2, 0, 0),
            });
            var detail = string.Join(" · ", apps.Concat(notes));
            var block = Ui.Column(700);
            block.Controls.Add(row);
            if (detail.Length > 0) block.Controls.Add(Ui.Text(detail, 9.5f, Ui.Soft, 680));
            days.Controls.Add(block);
        }
        content.Add(Ui.Boxed(days));
        ShowPage(content.ToArray());
        Buttons(close);
    }

    // ---------- phones ----------

    private async void PhonesPage()
    {
        KeepEditor();
        _editor = null;
        var status = Ui.Text("", 10f, Ui.Soft);
        var code = new Label { AutoSize = true, Font = new Font("Consolas", 30f, FontStyle.Bold), ForeColor = Ui.Forest, Margin = new Padding(0, 4, 0, 4) };
        var list = new ListView { View = View.Details, FullRowSelect = true, Width = 600, Height = 150, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        list.Columns.Add(Txt.S("Phone", "Handy"), 230);
        list.Columns.Add(Txt.S("Paired", "Gekoppelt"), 180);
        list.Columns.Add(Txt.S("Online", "Online"), 100);
        var pair = Ui.Button(Txt.S("Pair a phone", "Handy koppeln"), primary: true);
        var remove = Ui.Button(Txt.S("Remove selected phone", "Ausgewähltes Handy entfernen"));
        var row = Ui.Row(); row.Controls.AddRange(new Control[] { pair, remove }); row.Margin = new Padding(0, 10, 0, 10);
        var cfg = RelayConfigStore.Load();

        ShowPage(Ui.Heading(Txt.S("Phones", "Handys"), 20f),
             Ui.Text(Txt.S("A paired phone can see the time used and change the rules from anywhere. On the phone, open the address below, enter the code, and add the page to the home screen.",
                           "Ein gekoppeltes Handy sieht die genutzte Zeit und kann die Regeln von überall ändern. Öffne auf dem Handy die Adresse unten, gib den Code ein und lege die Seite auf den Startbildschirm."), 10.5f),
             new Label { Text = RelayConfigStore.AppUrl(cfg?.RelayUrl ?? DefaultRelay), AutoSize = true, Font = Ui.Body(12f, FontStyle.Bold), ForeColor = Ui.Ink, Margin = new Padding(0, 0, 0, 10) },
             list, row, code, status);
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        close.Click += (_, _) => Close();
        Buttons(close);

        List<RelayConfigStore.PhoneInfo> phones = new();
        async Task Reload()
        {
            list.Items.Clear();
            if (cfg == null) { remove.Enabled = false; status.Text = Txt.S("This PC is not connected to the relay yet. \"Pair a phone\" connects it.", "Dieser PC ist noch nicht mit dem Relay verbunden. \"Handy koppeln\" verbindet ihn."); return; }
            try
            {
                phones = await RelayConfigStore.ListPhonesAsync(cfg);
                foreach (var p in phones)
                {
                    var item = new ListViewItem(p.Name);
                    item.SubItems.Add(p.AddedAt is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime.ToString("g") : "–");
                    item.SubItems.Add(p.Online ? Txt.S("yes", "ja") : Txt.S("no", "nein"));
                    list.Items.Add(item);
                }
                status.Text = phones.Count == 0 ? Txt.S("No phone is paired yet.", "Noch kein Handy gekoppelt.") : "";
            }
            catch (Exception ex) { status.Text = Txt.S("The relay could not be reached: ", "Das Relay ist nicht erreichbar: ") + ex.Message; }
            remove.Enabled = phones.Count > 0;
        }

        pair.Click += async (_, _) =>
        {
            pair.Enabled = false;
            try
            {
                string c;
                if (cfg == null) { c = await RelayConfigStore.CreateFamilyAsync(DefaultRelay); cfg = RelayConfigStore.Load(); }
                else c = await RelayConfigStore.NewInviteAsync(cfg);
                code.Text = RelayConfigStore.FormatCode(c);
                status.Text = Txt.S("Enter this code on the phone within 10 minutes.", "Gib diesen Code innerhalb von 10 Minuten auf dem Handy ein.");
                await Reload();
                status.Text = Txt.S("Enter this code on the phone within 10 minutes.", "Gib diesen Code innerhalb von 10 Minuten auf dem Handy ein.");
            }
            catch (Exception ex) { status.Text = Txt.S("The relay could not be reached: ", "Das Relay ist nicht erreichbar: ") + ex.Message; }
            finally { pair.Enabled = true; }
        };
        remove.Click += async (_, _) =>
        {
            if (cfg == null || list.SelectedIndices.Count == 0) return;
            var phone = phones[list.SelectedIndices[0]];
            if (MessageBox.Show(this, Txt.S($"Remove \"{phone.Name}\"? It can no longer see or change anything.", $"\"{phone.Name}\" entfernen? Es kann dann nichts mehr sehen oder ändern."),
                    "GuardianGate", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { await RelayConfigStore.RevokePhoneAsync(cfg, phone.Id); } catch (Exception ex) { status.Text = ex.Message; return; }
            await Reload();
        };
        await Reload();
    }

    // ---------- protection ----------

    private void ProtectionPage()
    {
        KeepEditor();
        _editor = null;
        var checks = Ui.Column(640);
        foreach (var (ok, text) in ProtectionChecks.Run()) checks.Controls.Add(Ui.Text((ok ? "✓  " : "!  ") + text, 10.5f, ok ? Ui.Forest : Ui.Berry));
        var on = SetupActions.ProtectionOn;
        var toggle = Ui.Button(on ? Txt.S("Turn protection off", "Schutz ausschalten") : Txt.S("Turn protection on", "Schutz einschalten"), primary: !on);
        toggle.Click += (_, _) =>
        {
            if (on && MessageBox.Show(this,
                    Txt.S("Turn protection off? Until you turn it on again, there are no time limits, bedtimes or website rules on this PC.",
                          "Schutz ausschalten? Bis du ihn wieder einschaltest, gibt es auf diesem PC keine Zeitlimits, Schlafenszeiten oder Webseiten-Regeln."),
                    "GuardianGate", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            try { SetupActions.SetProtection(!on); }
            catch (Exception ex) { MessageBox.Show(this, Err(ex), "GuardianGate", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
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
        ShowPage(Ui.Heading(Txt.S("Protection", "Schutz"), 20f), Ui.Boxed(checks),
             Ui.Text(Txt.S("Turning protection off or uninstalling needs this administrator account, so your children cannot do it.",
                           "Schutz ausschalten oder deinstallieren geht nur mit diesem Administrator-Konto, deine Kinder können es nicht."), 10.5f),
             actions);
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        close.Click += (_, _) => Close();
        Buttons(close);
    }
}

// Time used against the limit, in the app's colours: green while inside, tangerine once over.
internal sealed class UsageBar : Control
{
    private readonly int _used, _limit;
    public UsageBar(int used, int limit) { _used = used; _limit = limit; Size = new Size(260, 12); DoubleBuffered = true; }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var back = new SolidBrush(Ui.Paper);
        using var line = new Pen(Ui.Line);
        e.Graphics.FillRectangle(back, 0, 0, Width - 1, Height - 1);
        var share = _limit is <= 0 or >= 1440 ? (_used > 0 ? 0.25 : 0) : Math.Min(1.0, _used / (double)_limit);
        using var fill = new SolidBrush(_limit > 0 && _limit < 1440 && _used > _limit ? Ui.Tang : Ui.Forest);
        e.Graphics.FillRectangle(fill, 0, 0, (int)((Width - 1) * share), Height - 1);
        e.Graphics.DrawRectangle(line, 0, 0, Width - 1, Height - 1);
    }
}

internal sealed class AddChildDialog : Form
{
    private readonly ListBox _list = new() { Width = 360, Height = 150, Font = Ui.Body(11f) };
    private readonly CheckBox _standard = new()
    {
        AutoSize = true, Checked = true, MaximumSize = new Size(380, 0),
        Text = Txt.S("Make it a standard account (recommended)", "In ein Standard-Konto umwandeln (empfohlen)"),
    };
    private readonly List<WinAccount> _accounts;
    public WinAccount? Account { get; private set; }
    public bool MakeStandard => _standard.Checked;

    public AddChildDialog(List<WinAccount> free)
    {
        _accounts = free;
        Text = Txt.S("Add a child", "Kind hinzufügen");
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterParent;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; BackColor = Ui.Paper; Font = Ui.Body(); Padding = new Padding(20);
        Fill();
        _list.SelectedIndexChanged += (_, _) => _standard.Visible = _list.SelectedIndex >= 0 && _accounts[_list.SelectedIndex].IsAdministrator;
        var create = Ui.Button(Txt.S("+ New account", "+ Neues Konto"));
        create.Click += (_, _) =>
        {
            using var dlg = new NewAccountDialog();
            if (dlg.ShowDialog(this) != DialogResult.OK || dlg.NewAccount == null) return;
            _accounts.Add(dlg.NewAccount);
            Fill();
            _list.SelectedIndex = _accounts.Count - 1;
        };
        var ok = Ui.Button(Txt.S("Add", "Hinzufügen"), primary: true);
        var cancel = Ui.Button(Txt.S("Cancel", "Abbrechen"));
        cancel.DialogResult = DialogResult.Cancel;
        ok.Click += (_, _) =>
        {
            if (_list.SelectedIndex < 0) return;
            Account = _accounts[_list.SelectedIndex];
            DialogResult = DialogResult.OK;
        };
        var buttons = Ui.Row(); buttons.Controls.AddRange(new Control[] { ok, cancel });
        var col = Ui.Column(400);
        col.Controls.AddRange(new Control[]
        {
            Ui.Text(Txt.S("Pick your child's Windows account, or create a new one.", "Wähle das Windows-Konto deines Kindes oder lege ein neues an."), 10.5f, Ui.Ink, 380),
            _list, create, _standard, buttons,
        });
        _standard.Visible = false;
        Controls.Add(col);
        AcceptButton = ok; CancelButton = cancel;
    }

    private void Fill()
    {
        _list.Items.Clear();
        foreach (var a in _accounts)
            _list.Items.Add($"{a.Name}   ·   {(a.IsAdministrator ? Txt.S("Administrator", "Administrator") : Txt.S("Standard", "Standard"))}");
    }
}
