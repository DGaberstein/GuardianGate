using System.Drawing;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The programs a parent sees: the setup wizard (GuardianGate-Setup.exe), the settings window
// (Start menu, GuardianGate) and the uninstaller (Apps & features). All need administrator rights;
// without them they restart themselves and Windows asks for an administrator's password.
public static class ParentApp
{
    public static int Setup(string[] args) => Start(args, () => SetupActions.IsInstalled && SetupActions.RunningFromInstallDir ? new SettingsForm() : new SetupWizard());
    public static int Settings(string[] args) => Start(args, () => SetupActions.IsInstalled ? new SettingsForm() : new SetupWizard());
    public static int Uninstall(string[] args) => Start(args, () => new UninstallForm());
    public static int Cleanup(string[] args) => Start(args, () => new UninstallForm(cleanupOnly: true));

    private static int Start(string[] args, Func<Form> make)
    {
        if (!SetupActions.IsAdmin)
        {
            SetupActions.RelaunchElevated(args);
            return 0;
        }
        var ui = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(make());
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        return 0;
    }
}

// A window with a header, a scrolling page and buttons at the bottom.
internal abstract class ParentWindow : Form
{
    protected readonly Panel Page = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Ui.Paper, Padding = new Padding(32, 24, 32, 24) };
    protected readonly FlowLayoutPanel Footer = new()
    { Dock = DockStyle.Bottom, Height = 64, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(24, 13, 24, 0), BackColor = Ui.Card };
    protected readonly Label Header = new() { AutoSize = true, Font = Ui.Body(9.5f), ForeColor = Ui.Soft, Location = new Point(62, 38) };
    private readonly Toast _toast = new();

    // The short message after an action, like in the phone app.
    protected void Say(string text, bool error = false) => _toast.Say(this, text, error);

    protected ParentWindow(string title)
    {
        Text = title; Font = Ui.Body(); BackColor = Ui.Paper; StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(860, 700); MinimumSize = new Size(760, 560);
        var top = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Ui.Card };
        top.Paint += (_, e) =>
        {
            using var line = new Pen(Ui.Line); e.Graphics.DrawLine(line, 0, top.Height - 1, top.Width, top.Height - 1);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var shield = new SolidBrush(Ui.Forest);
            e.Graphics.FillPolygon(shield, new[] { new Point(32, 14), new Point(48, 19), new Point(48, 31), new Point(32, 50), new Point(16, 31), new Point(16, 19) });
            using var check = new Pen(Color.White, 3f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            e.Graphics.DrawLines(check, new[] { new Point(25, 31), new Point(30, 36), new Point(40, 25) });
        };
        top.Controls.Add(new Label { Text = "GuardianGate", AutoSize = true, Font = Ui.Display(14f), ForeColor = Ui.Ink, Location = new Point(60, 10) });
        top.Controls.Add(Header);
        Footer.Paint += (_, e) => { using var line = new Pen(Ui.Line); e.Graphics.DrawLine(line, 0, 0, Footer.Width, 0); };
        Controls.Add(Page);
        Controls.Add(Footer);
        Controls.Add(top);
        Controls.Add(_toast);
        DoubleBuffered = true;
    }

    protected void ShowPage(params Control[] content)
    {
        Page.SuspendLayout();
        Page.Controls.Clear();
        var column = Ui.Column(760);
        column.Controls.AddRange(content);
        // A scrolling panel ignores Padding for its contents. The page slides up a little as it appears.
        var top = Page.Padding.Top;
        column.Location = new Point(Page.Padding.Left, top + 18);
        column.Margin = new Padding(0, 0, 0, Page.Padding.Bottom);
        Page.Controls.Add(column);
        Page.ResumeLayout();
        Page.AutoScrollPosition = new Point(0, 0);
        Anim.Run(column, 200, t => column.Top = (int)(top + 18 * (1 - t)));
    }

    protected void Buttons(params Button[] buttons)
    {
        Footer.Controls.Clear();
        foreach (var b in buttons) { b.Margin = new Padding(10, 0, 0, 0); b.MinimumSize = new Size(104, 38); }
        Footer.Controls.AddRange(buttons); // right to left: the first is the main button on the right
    }

    protected static string Err(Exception ex) => ex is System.ComponentModel.Win32Exception w ? $"{w.Message} ({w.NativeErrorCode})" : ex.Message;
}

internal sealed class SetupWizard : ParentWindow
{
    private sealed class Choice
    {
        public required WinAccount Account;
        public bool Selected;
        public bool MakeStandard = true;
        public ChildLink? Link;
    }

    private readonly AccountService _accounts = new();
    private readonly SettingsStore _store = new();
    private readonly bool _update = SetupActions.IsInstalled;
    private List<Choice> _choices = new();
    private int _ruleIndex;
    private RulesEditor? _editor;

    public SetupWizard() : base(Txt.S("Set up GuardianGate", "GuardianGate einrichten"))
    {
        Shown += (_, _) => Welcome();
    }

    private void Step(int n, int of, string name) =>
        Header.Text = Txt.S($"Step {n} of {of} · {name}", $"Schritt {n} von {of} · {name}");

    private int Steps => _update ? 3 : 5;

    // ---------- 1. welcome and the parent's password ----------

    private void Welcome()
    {
        Step(1, Steps, Txt.S("Welcome", "Willkommen"));
        var me = Environment.UserName;
        var content = new List<Control>
        {
            Ui.Heading(_update ? Txt.S("Update GuardianGate", "GuardianGate aktualisieren") : Txt.S("Set up GuardianGate on this PC", "GuardianGate auf diesem PC einrichten"), 22f),
        };
        if (_update)
        {
            content.Add(Ui.Text(Txt.S($"This installs version {SetupActions.Version}. Your children, their rules, the time they used and your phones stay as they are.",
                                      $"Das installiert Version {SetupActions.Version}. Deine Kinder, ihre Regeln, die genutzte Zeit und deine Handys bleiben, wie sie sind."), 11f));
        }
        else
        {
            content.Add(Ui.Text(Txt.S("GuardianGate is open, not hidden: your child sees that it is there and what the rules are. It does not take screenshots, log keys or read chats.",
                                      "GuardianGate ist offen, nicht versteckt: Dein Kind sieht, dass es da ist und welche Regeln gelten. Es macht keine heimlichen Screenshots, zeichnet keine Tasten auf und liest keine Chats."), 11f));
            var how = Ui.Column(640);
            foreach (var line in new[]
            {
                Txt.S("You keep this administrator account. Only you can change rules, turn protection off or uninstall.",
                      "Du behältst dieses Administrator-Konto. Nur du kannst Regeln ändern, den Schutz ausschalten oder deinstallieren."),
                Txt.S("Each child uses a standard Windows account, so they cannot switch GuardianGate off.",
                      "Jedes Kind nutzt ein Standard-Konto, so kann es GuardianGate nicht ausschalten."),
                Txt.S("The rules run on this PC, so they keep working without internet.",
                      "Die Regeln laufen auf diesem PC und funktionieren auch ohne Internet."),
                Txt.S("When time is up, your child sees a notice. You can unlock or give more time there with your password.",
                      "Wenn die Zeit um ist, sieht dein Kind einen Hinweis. Dort kannst du mit deinem Passwort entsperren oder mehr Zeit geben."),
            })
                how.Controls.Add(Ui.Text("•  " + line, 10.5f, Ui.Ink, 620));
            content.Add(Ui.Boxed(how));
        }

        var next = Ui.Button(Txt.S("Continue", "Weiter"), primary: true);
        next.Click += (_, _) => { if (_update) Install(); else Children(); };
        var cancel = Ui.Button(Txt.S("Cancel", "Abbrechen"));
        cancel.Click += (_, _) => Close();

        bool blank;
        try { blank = SetupActions.HasBlankPassword(me); } catch { blank = false; }
        if (blank)
        {
            next.Enabled = false;
            content.Add(Ui.Notice(Txt.S($"Your account \"{me}\" has no password. Then a child could pass the Windows admin prompt just by clicking Yes. Please set one now:",
                                        $"Dein Konto \"{me}\" hat kein Passwort. Dann könnte ein Kind die Windows-Admin-Abfrage einfach mit Ja bestätigen. Bitte lege jetzt eins fest:"), warning: true));
            var p1 = new TextBox { UseSystemPasswordChar = true, Width = 240, Font = Ui.Body(11f) };
            var p2 = new TextBox { UseSystemPasswordChar = true, Width = 240, Font = Ui.Body(11f) };
            var msg = Ui.Text("", 9.5f, Ui.Berry);
            var set = Ui.Button(Txt.S("Set password", "Passwort festlegen"), primary: true);
            set.Click += (_, _) =>
            {
                if (p1.Text.Length < 4) { msg.Text = Txt.S("At least 4 characters.", "Mindestens 4 Zeichen."); return; }
                if (p1.Text != p2.Text) { msg.Text = Txt.S("The two passwords are not the same.", "Die beiden Passwörter sind nicht gleich."); return; }
                try { SetupActions.SetPassword(SetupActions.CurrentUserSid, p1.Text); }
                catch (Exception ex) { msg.Text = Err(ex); return; }
                p1.Text = p2.Text = "";
                msg.ForeColor = Ui.Forest; msg.Text = Txt.S("Done. Remember this password: you need it to unlock your child's PC.", "Erledigt. Merke dir das Passwort: Du brauchst es, um den PC deines Kindes zu entsperren.");
                next.Enabled = true; set.Enabled = false;
            };
            var form = Ui.Column(640);
            form.Controls.AddRange(new Control[] { Ui.Text(Txt.S("New password", "Neues Passwort"), 9.5f), p1, Ui.Text(Txt.S("Repeat it", "Wiederholen"), 9.5f), p2, msg, set });
            content.Add(Ui.Boxed(form));
        }
        else
        {
            content.Add(Ui.Notice(Txt.S($"You are signed in as \"{me}\", an administrator. This is the parent account.",
                                        $"Du bist als \"{me}\" angemeldet, ein Administrator. Das ist das Eltern-Konto."), warning: false));
        }
        ShowPage(content.ToArray());
        Buttons(next, cancel);
    }

    // ---------- 2. which accounts are children ----------

    private void Children()
    {
        Step(2, Steps, Txt.S("Children", "Kinder"));
        if (_choices.Count == 0) LoadChoices();
        var list = Ui.Column(680);
        void Fill()
        {
            list.Controls.Clear();
            if (_choices.Count == 0)
                list.Controls.Add(Ui.Text(Txt.S("There is no other account on this PC yet. Create one for your child below.",
                                                "Auf diesem PC gibt es noch kein anderes Konto. Lege unten eins für dein Kind an."), 10.5f, Ui.Ink));
            foreach (var c in _choices)
            {
                var row = Ui.Column(660);
                var pick = new CheckBox
                {
                    AutoSize = true, Checked = c.Selected, Font = Ui.Body(11f, FontStyle.Bold), ForeColor = Ui.Ink,
                    Text = $"{c.Account.Name}   ·   {(c.Account.IsAdministrator ? Txt.S("Administrator", "Administrator") : Txt.S("Standard account", "Standard-Konto"))}",
                };
                pick.CheckedChanged += (_, _) => c.Selected = pick.Checked;
                row.Controls.Add(pick);
                if (c.Account.IsAdministrator)
                {
                    var std = new CheckBox
                    {
                        AutoSize = true, Checked = c.MakeStandard, Margin = new Padding(24, 2, 0, 4), ForeColor = Ui.Ink,
                        Text = Txt.S("Make it a standard account (recommended: an administrator can switch GuardianGate off)",
                                     "In ein Standard-Konto umwandeln (empfohlen: ein Administrator kann GuardianGate ausschalten)"),
                    };
                    std.CheckedChanged += (_, _) => c.MakeStandard = std.Checked;
                    row.Controls.Add(std);
                }
                list.Controls.Add(Ui.Boxed(row));
            }
        }
        Fill();

        var add = Ui.Button(Txt.S("+ New account for a child", "+ Neues Konto für ein Kind"));
        add.Click += (_, _) =>
        {
            using var dlg = new NewAccountDialog();
            if (dlg.ShowDialog(this) != DialogResult.OK || dlg.NewAccount == null) return;
            _choices.Add(new Choice { Account = dlg.NewAccount, Selected = true, MakeStandard = false });
            Fill();
        };
        var error = Ui.Text("", 10f, Ui.Berry);
        ShowPage(Ui.Heading(Txt.S("Who uses this PC?", "Wer nutzt diesen PC?"), 20f),
             Ui.Text(Txt.S("Tick the accounts of your children. Your own account is not listed: it is never limited.",
                           "Hake die Konten deiner Kinder an. Dein eigenes Konto steht nicht in der Liste: Es wird nie eingeschränkt."), 10.5f),
             list, add, error);

        var next = Ui.Button(Txt.S("Continue", "Weiter"), primary: true);
        next.Click += (_, _) =>
        {
            if (!_choices.Any(c => c.Selected)) { error.Text = Txt.S("Tick at least one child.", "Hake mindestens ein Kind an."); return; }
            _ruleIndex = 0;
            Rules();
        };
        var back = Ui.Button(Txt.S("Back", "Zurück"));
        back.Click += (_, _) => Welcome();
        Buttons(next, back);
    }

    private void LoadChoices()
    {
        var me = SetupActions.CurrentUserSid;
        var linked = _store.Load().Links;
        _choices = _accounts.ListAccounts()
            .Where(a => a.Sid != me && !IsBuiltIn(a))
            .Select(a => new Choice { Account = a, Selected = linked.Any(l => l.Sid == a.Sid), Link = linked.FirstOrDefault(l => l.Sid == a.Sid) })
            .ToList();
    }

    // The built-in Administrator (RID 500) and Guest (501) accounts.
    private static bool IsBuiltIn(WinAccount a) => a.Sid.EndsWith("-500") || a.Sid.EndsWith("-501");

    // ---------- 3. rules for each child ----------

    private void Rules()
    {
        var picked = _choices.Where(c => c.Selected).ToList();
        var c = picked[_ruleIndex];
        c.Link ??= WeekModel.ToLink(new ChildLink(Guid.NewGuid().ToString("N")[..8], c.Account.Name, c.Account.Sid, 120, Web: new WebFilterSettings()),
            Presets.Week(Presets.All[1]));
        Step(3, Steps, Txt.S("Rules", "Regeln"));
        _editor = new RulesEditor();
        _editor.Load(c.Link);
        ShowPage(Ui.Heading(picked.Count > 1 ? Txt.S($"Rules for {c.Account.Name} ({_ruleIndex + 1} of {picked.Count})", $"Regeln für {c.Account.Name} ({_ruleIndex + 1} von {picked.Count})")
                                         : Txt.S($"Rules for {c.Account.Name}", $"Regeln für {c.Account.Name}"), 20f),
             Ui.Text(Txt.S("A starting point: you can change every rule later in GuardianGate settings.",
                           "Ein Startpunkt: Du kannst jede Regel später in den GuardianGate-Einstellungen ändern."), 10.5f),
             _editor);

        var last = _ruleIndex == picked.Count - 1;
        var next = Ui.Button(last ? Txt.S("Install and protect", "Installieren und schützen") : Txt.S("Next child", "Nächstes Kind"), primary: true);
        next.Click += (_, _) =>
        {
            c.Link = _editor.Apply(c.Link);
            if (last) Install(); else { _ruleIndex++; Rules(); }
        };
        var back = Ui.Button(Txt.S("Back", "Zurück"));
        back.Click += (_, _) =>
        {
            c.Link = _editor.Apply(c.Link);
            if (_ruleIndex == 0) Children(); else { _ruleIndex--; Rules(); }
        };
        Buttons(next, back);
    }

    // ---------- 4. install ----------

    private async void Install()
    {
        Step(_update ? 2 : 4, Steps, Txt.S("Installing", "Installation"));
        var log = Ui.Column(680);
        var bar = new ProgressBar { Style = ProgressBarStyle.Marquee, Width = 600, Height = 8, Margin = new Padding(0, 6, 0, 14) };
        ShowPage(Ui.Heading(Txt.S("Setting up protection…", "Schutz wird eingerichtet…"), 20f), bar, log);
        Buttons();
        var progress = new Progress<string>(line => log.Controls.Add(Ui.Text("✓  " + line, 10.5f, Ui.Ink)));
        var picked = _choices.Where(c => c.Selected).ToList();
        try
        {
            if (Preview.On)
            {
                // Shows the steps without doing them.
                IProgress<string> p = progress;
                foreach (var line in new[]
                {
                    Txt.S("Saving the rules (preview: not saved)", "Regeln werden gespeichert (Vorschau: nicht gespeichert)"),
                    Txt.S("Copying the program", "Programm wird kopiert"), Txt.S("Setting up the GuardianGate service", "GuardianGate-Dienst wird eingerichtet"),
                    Txt.S("Adding GuardianGate to the Start menu and Apps", "GuardianGate wird ins Startmenü und zu den Apps hinzugefügt"), Txt.S("Starting protection", "Schutz wird gestartet"),
                })
                { p.Report(line); await Task.Delay(450); }
                Done();
                return;
            }
            await Task.Run(() =>
            {
                IProgress<string> p = progress;
                if (!_update)
                {
                    foreach (var c in picked.Where(c => c.Account.IsAdministrator && c.MakeStandard))
                    {
                        p.Report(Txt.S($"Making {c.Account.Name} a standard account", $"{c.Account.Name} wird ein Standard-Konto"));
                        _accounts.DemoteToStandard(c.Account.Sid);
                    }
                    p.Report(Txt.S("Saving the rules", "Regeln werden gespeichert"));
                    _store.Update(s => s with
                    {
                        Links = s.Links.Where(l => picked.All(c => c.Account.Sid != l.Sid)).Concat(picked.Select(c => c.Link!)).ToList(),
                    });
                }
                SetupActions.Install(p);
                Thread.Sleep(3000); // the service applies the Safe Mode and time zone protection as it starts
            });
            Done();
        }
        catch (Exception ex)
        {
            bar.Visible = false;
            log.Controls.Add(Ui.Notice(Txt.S("Something went wrong: ", "Etwas ist schiefgelaufen: ") + Err(ex), warning: true));
            var retry = Ui.Button(Txt.S("Try again", "Nochmal versuchen"), primary: true);
            retry.Click += (_, _) => Install();
            var close = Ui.Button(Txt.S("Close", "Schließen"));
            close.Click += (_, _) => Close();
            Buttons(retry, close);
        }
    }

    // ---------- 5. done ----------

    private void Done()
    {
        Step(Steps, Steps, Txt.S("Done", "Fertig"));
        var checks = ProtectionChecks.Run();
        var list = Ui.Column(680);
        foreach (var (ok, text) in checks) list.Controls.Add(Ui.Text((ok ? "✓  " : "!  ") + text, 10.5f, ok ? Ui.Forest : Ui.Berry));
        ShowPage(Ui.Heading(checks.All(c => c.Ok) ? Txt.S("This PC is protected", "Dieser PC ist geschützt") : Txt.S("Almost done", "Fast fertig"), 22f),
             Ui.Boxed(list),
             Ui.Text(Txt.S("Children who are signed in right now should sign out and in once, so every rule applies.",
                           "Kinder, die gerade angemeldet sind, sollten sich einmal ab- und wieder anmelden, damit alle Regeln gelten."), 10.5f, Ui.Ink),
             Ui.Text(Txt.S("To change rules later: Start menu, GuardianGate. Windows asks for your password.",
                           "Regeln später ändern: Startmenü, GuardianGate. Windows fragt nach deinem Passwort."), 10.5f, Ui.Ink));
        var finish = Ui.Button(Txt.S("Finish", "Fertig"), primary: true);
        finish.Click += (_, _) => Close();
        var settings = Ui.Button(Txt.S("Open settings", "Einstellungen öffnen"));
        settings.Click += (_, _) =>
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SetupActions.InstalledExe, "--settings") { UseShellExecute = true });
            Close();
        };
        Buttons(finish, settings);
    }
}

// The same checks as "gg check", as lines for the screens.
internal static class ProtectionChecks
{
    public static List<(bool Ok, string Text)> Run()
    {
        if (Preview.On) return Preview.SampleChecks();
        var result = new List<(bool, string)>();
        bool running;
        try { running = SetupActions.ProtectionOn; } catch { running = false; }
        result.Add((running, running ? Txt.S("Protection is on", "Der Schutz ist an") : Txt.S("Protection is off", "Der Schutz ist aus")));
        try
        {
            var hs = SystemHardening.Check();
            result.Add((hs.SafeModeProtected, hs.SafeModeProtected ? Txt.S("Also works in Safe Mode", "Wirkt auch im abgesicherten Modus")
                                                                   : Txt.S("Does not run in Safe Mode yet", "Läuft noch nicht im abgesicherten Modus")));
            result.Add((!hs.UsersCanChangeTimeZone, !hs.UsersCanChangeTimeZone ? Txt.S("Children cannot change the time zone", "Kinder können die Zeitzone nicht ändern")
                                                                              : Txt.S("Children can still change the time zone", "Kinder können die Zeitzone noch ändern")));
        }
        catch (Exception ex) { result.Add((false, ex.Message)); }
        var dns = DnsFilter.Normalize(new SettingsStore().Load().DnsFilter);
        if (dns != DnsFilter.Off)
        {
            bool inPlace;
            try { inPlace = DnsFilter.InPlace(dns); } catch { inPlace = false; }
            result.Add((inPlace, inPlace ? Txt.S("The web filter for the whole PC is on", "Der Webfilter für den ganzen PC ist an")
                                         : Txt.S("The web filter for the whole PC is not in place yet (it is applied within a minute)", "Der Webfilter für den ganzen PC wirkt noch nicht (er wird in einer Minute gesetzt)")));
        }
        var accounts = new AccountService().ListAccounts();
        foreach (var l in new SettingsStore().Load().Links)
        {
            var a = accounts.FirstOrDefault(x => x.Sid == l.Sid);
            if (a == null) result.Add((false, Txt.S($"{l.ChildName}: the account no longer exists", $"{l.ChildName}: Das Konto gibt es nicht mehr")));
            else result.Add((!a.IsAdministrator, a.IsAdministrator
                ? Txt.S($"{l.ChildName} is an administrator and could switch GuardianGate off", $"{l.ChildName} ist Administrator und könnte GuardianGate ausschalten")
                : Txt.S($"{l.ChildName} uses a standard account", $"{l.ChildName} nutzt ein Standard-Konto")));
        }
        return result;
    }
}

internal sealed class NewAccountDialog : Form
{
    private readonly TextBox _name = new() { Width = 260, MaxLength = 20, Font = Ui.Body(11f) };
    private readonly TextBox _p1 = new() { Width = 260, UseSystemPasswordChar = true, Font = Ui.Body(11f) };
    private readonly TextBox _p2 = new() { Width = 260, UseSystemPasswordChar = true, Font = Ui.Body(11f) };
    private readonly Label _error = Ui.Text("", 9.5f, Ui.Berry, 360);
    public WinAccount? NewAccount { get; private set; }

    public NewAccountDialog()
    {
        Text = Txt.S("New account for a child", "Neues Konto für ein Kind");
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterParent;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; BackColor = Ui.Paper; Font = Ui.Body(); Padding = new Padding(20);
        var ok = Ui.Button(Txt.S("Create account", "Konto anlegen"), primary: true);
        var cancel = Ui.Button(Txt.S("Cancel", "Abbrechen"));
        cancel.DialogResult = DialogResult.Cancel;
        ok.Click += (_, _) =>
        {
            if (_p1.Text != _p2.Text) { _error.Text = Txt.S("The two passwords are not the same.", "Die beiden Passwörter sind nicht gleich."); return; }
            try { NewAccount = SetupActions.CreateChildAccount(_name.Text, _p1.Text); DialogResult = DialogResult.OK; }
            catch (Exception ex) { _error.Text = ex.Message; }
        };
        var buttons = Ui.Row(); buttons.Controls.AddRange(new Control[] { ok, cancel });
        var col = Ui.Column(380);
        col.Controls.AddRange(new Control[]
        {
            Ui.Text(Txt.S("Name (what your child sees on the sign-in screen)", "Name (so sieht dein Kind es beim Anmelden)"), 9.5f), _name,
            Ui.Text(Txt.S("Password (leave empty for none)", "Passwort (leer lassen für keins)"), 9.5f), _p1,
            Ui.Text(Txt.S("Repeat the password", "Passwort wiederholen"), 9.5f), _p2,
            Ui.Text(Txt.S("A standard account: your child can use the PC but not change Windows settings or install programs for everyone.",
                          "Ein Standard-Konto: Dein Kind kann den PC nutzen, aber keine Windows-Einstellungen ändern oder Programme für alle installieren."), 9f, null, 360),
            _error, buttons,
        });
        Controls.Add(col);
        AcceptButton = ok; CancelButton = cancel;
    }
}

internal sealed class UninstallForm : ParentWindow
{
    // One line per item: nothing left, removed now, or could not be removed (with what to do).
    private static void ShowLeftovers(FlowLayoutPanel log, List<SetupActions.Leftover> items)
    {
        var col = Ui.Column(640);
        col.Controls.Add(Ui.Heading(Txt.S("Checked for leftovers", "Auf Reste geprüft"), 13f));
        foreach (var i in items)
        {
            var (mark, color, note) = i switch
            {
                { WasLeft: false } => ("✓", Ui.Forest, Txt.S("nothing left", "nichts übrig")),
                { Error: null } => ("✓", Ui.Forest, Txt.S("was left, removed now", "war übrig, jetzt entfernt")),
                _ => ("!", Ui.Berry, i.Error!),
            };
            col.Controls.Add(Ui.Text($"{mark}  {i.What}: {note}", 10f, color));
        }
        var failed = items.Count(i => i.Error != null);
        log.Controls.Add(Ui.Boxed(col));
        log.Controls.Add(failed == 0
            ? Ui.Notice(Txt.S("GuardianGate is removed. Nothing is left on this PC.", "GuardianGate ist entfernt. Auf diesem PC ist nichts übrig."), warning: false)
            : Ui.Notice(Txt.S("Some things could not be removed. Restart the PC and run GuardianGate-Setup.exe --cleanup, or use the restore point.",
                              "Einiges konnte nicht entfernt werden. Starte den PC neu und führe GuardianGate-Setup.exe --cleanup aus, oder nutze den Wiederherstellungspunkt."), warning: true));
    }

    private void CleanupOnly()
    {
        Header.Text = Txt.S("Clean up", "Aufräumen");
        var log = Ui.Column(640);
        ShowPage(Ui.Heading(Txt.S("Remove what GuardianGate left behind", "Reste von GuardianGate entfernen"), 20f),
             Ui.Text(Txt.S("Checks the service, Safe Mode entry, time zone right, DNS settings, browser policies, firewall rule, Start menu, Apps entry and PATH, and puts back whatever is still there. Your rules and used time are not touched.",
                           "Prüft Dienst, Eintrag für den abgesicherten Modus, Zeitzonen-Recht, DNS-Einstellungen, Browser-Richtlinien, Firewall-Regel, Startmenü, Apps-Eintrag und PATH und setzt zurück, was noch da ist. Regeln und genutzte Zeit bleiben unberührt."), 10.5f, Ui.Ink),
             log);
        var go = Ui.Button(Txt.S("Check and clean up", "Prüfen und aufräumen"), primary: true);
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        close.Click += (_, _) => Close();
        go.Click += async (_, _) =>
        {
            go.Enabled = false;
            log.Controls.Clear();
            ShowLeftovers(log, await Task.Run(SetupActions.CleanupLeftovers));
            go.Enabled = true;
        };
        Buttons(go, close);
    }

    public UninstallForm(bool cleanupOnly = false) : base(Txt.S("Uninstall GuardianGate", "GuardianGate deinstallieren"))
    {
        ClientSize = new Size(720, 560);
        if (cleanupOnly) { CleanupOnly(); return; }
        Header.Text = Txt.S("Uninstall", "Deinstallieren");
        var keep = new CheckBox
        {
            AutoSize = true, Checked = true, ForeColor = Ui.Ink, Font = Ui.Body(10.5f),
            Text = Txt.S("Keep the rules and used time, in case GuardianGate is installed again", "Regeln und genutzte Zeit behalten, falls GuardianGate wieder installiert wird"),
        };
        var log = Ui.Column(640);
        ShowPage(Ui.Heading(Txt.S("Remove GuardianGate from this PC?", "GuardianGate von diesem PC entfernen?"), 20f),
             Ui.Text(Txt.S("Your children's accounts stay as they are. Time limits, bedtime and website rules stop. The Safe Mode and time zone settings go back to the Windows defaults.",
                           "Die Konten deiner Kinder bleiben, wie sie sind. Zeitlimits, Schlafenszeit und Webseiten-Regeln enden. Abgesicherter Modus und Zeitzone kommen auf die Windows-Standards zurück."), 10.5f, Ui.Ink),
             keep, log);
        var go = Ui.Button(Txt.S("Uninstall", "Deinstallieren"), primary: true);
        go.BackColor = Ui.Berry; go.FlatAppearance.BorderColor = Ui.Berry;
        var cancel = Ui.Button(Txt.S("Cancel", "Abbrechen"));
        cancel.Click += (_, _) => Close();
        go.Click += async (_, _) =>
        {
            go.Enabled = cancel.Enabled = keep.Enabled = false;
            var progress = new Progress<string>(line => log.Controls.Add(Ui.Text("✓  " + line, 10.5f, Ui.Ink)));
            try
            {
                var leftovers = await Task.Run(() => SetupActions.Uninstall(!keep.Checked, progress));
                ShowLeftovers(log, leftovers);
            }
            catch (Exception ex) { log.Controls.Add(Ui.Notice(Err(ex), warning: true)); }
            var close = Ui.Button(Txt.S("Close", "Schließen"), primary: true);
            close.Click += (_, _) => Close();
            Buttons(close);
        };
        Buttons(go, cancel);
    }
}
