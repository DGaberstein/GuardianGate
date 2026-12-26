using System.Diagnostics;
using System.Drawing;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;

namespace GuardianGate.Service;

// "GuardianGate-Setup.exe --preview": every screen with sample data, to see how it looks and works.
// Needs no administrator rights, installs nothing and changes nothing in Windows: the sample data lives in a
// temporary folder, and every step that would change the PC only says what it would do.
public static class Preview
{
    public static bool On { get; private set; }

    public static void Guard(string what)
    {
        if (On) throw new InvalidOperationException(Txt.S($"Preview: {what} is not done. Nothing on this PC is changed.",
                                                          $"Vorschau: {what} wird nicht ausgeführt. Auf diesem PC wird nichts geändert."));
    }

    public const string KaiSid = "S-1-5-21-0-0-0-1001", MiaSid = "S-1-5-21-0-0-0-1002", ParentSid = "S-1-5-21-0-0-0-1000";

    public static string ParentName => Txt.S("Parent", "Eltern");

    // Sample accounts only: the pictures never show a real account name.
    public static List<WinAccount> Accounts => new()
    {
        new(ParentName, ParentSid, true), new("Kai", KaiSid, false), new("Mia", MiaSid, false), new("Guest", "S-1-5-21-0-0-0-1003", false),
    };

    // Accounts the add-child dialog may offer: never the parent's own.
    public static List<WinAccount> ChildCandidates => Accounts.Where(a => a.Sid != ParentSid).ToList();

    // One sample family for every picture: Kai, 2 h on school days and 3 h at the weekend, bedtime 21:30 to 08:00
    // every day, 95 minutes used today; Mia with the youngest preset and a list of allowed sites.
    public static readonly TimeOnly BedStart = new(21, 30), BedEnd = new(8, 0);
    public const int UsedToday = 95;

    public static ChildLink SampleKai(DateOnly today)
    {
        var week = ScheduleText.WeekOrder.Select(d => new DayRule(d is DayOfWeek.Saturday or DayOfWeek.Sunday ? 180 : 120, true, BedStart, BedEnd)).ToArray();
        return WeekModel.ToLink(new ChildLink("kai", "Kai", KaiSid, 120, Web: new WebFilterSettings(Blocked: new() { "tiktok.com", "roblox.com" })), week) with
        {
            Exceptions = new() { new DayException(today.AddDays(5), today.AddDays(7), new DayRule(300, false), Txt.S("Holidays", "Ferien")) },
        };
    }

    public static int Run()
    {
        On = true;
        var dir = Path.Combine(Path.GetTempPath(), "GuardianGate-preview");
        try { Directory.Delete(dir, true); } catch { }
        ProtectedFolder.TrialDir = dir;
        Seed();
        var ui = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.DpiUnawareGdiScaled); // Windows scales the whole window, text stays sharp
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new PreviewLauncher());
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        try { Directory.Delete(dir, true); } catch { }
        return 0;
    }

    // Two children with a weekly plan, a holiday, websites and a week of activity.
    public static void Seed()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var kai = SampleKai(today);
        var mia = WeekModel.ToLink(new ChildLink("mia", "Mia", MiaSid, 90, Web: new WebFilterSettings(OnlyAllowed: new() { "wikipedia.org", "kinder.wdr.de" })),
            Presets.Week(Presets.All[0]));
        new SettingsStore().Save(new FamilySettings(new() { kai, mia }));

        var usage = new UsageStore();
        var activity = new ActivityStore();
        var rnd = new Random(7);
        for (var i = 6; i >= 0; i--)
        {
            var day = today.AddDays(-i);
            var kaiMinutes = i == 0 ? UsedToday : 70 + rnd.Next(80);
            usage.Add(KaiSid, day, kaiMinutes * 60);
            usage.Add(MiaSid, day, (i == 0 ? 40 : 30 + rnd.Next(50)) * 60);
            foreach (var (app, share) in new[] { ("Minecraft", 0.45), ("Microsoft Edge", 0.25), ("YouTube", 0.2), ("Rechner", 0.1) })
                activity.AddApp(KaiSid, day, app, (int)(kaiMinutes * 60 * share));
            if (i == 2) { activity.AddEvent(KaiSid, day, ActivityEvents.ExtraMinutes, 30); activity.AddEvent(KaiSid, day, ActivityEvents.TimeUp); }
            if (i == 4) activity.AddEvent(KaiSid, day, ActivityEvents.ScreenClosed);
        }
        usage.Flush();
        activity.Flush();
    }

    // Draws the main screens into PNG files (for documentation and review), without showing them on screen.
    // While taking screenshots, glows stand still (the same picture every time).
    public static bool Shooting { get; private set; }

    public static int Shots(string outDir)
    {
        On = true;
        Shooting = true;
        var dir = Path.Combine(Path.GetTempPath(), "GuardianGate-preview-shots");
        try { Directory.Delete(dir, true); } catch { }
        ProtectedFolder.TrialDir = dir;
        Seed();
        Directory.CreateDirectory(outDir);
        var done = 0;
        var ui = new Thread(() =>
        {
            Application.EnableVisualStyles();
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            void Shot(Form f, string name, Action? before = null)
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-5000, -5000);
                f.ShowInTaskbar = false;
                f.Show();
                for (var i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(15); }
                before?.Invoke();
                for (var i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(15); }
                using var bmp = new Bitmap(f.Width, f.Height);
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(Path.Combine(outDir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                done++;
            }
            void Call(object o, string method) =>
                o.GetType().GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, Type.EmptyTypes)!.Invoke(o, null);

            using (var l = new PreviewLauncher()) Shot(l, "0-preview");
            // Each screen on its own, so one that fails does not stop the others.
            void Try(string name, Action a) { try { a(); } catch (Exception ex) { Console.WriteLine($"{name}: {ex.GetType().Name}: {ex.Message}"); if (Environment.GetEnvironmentVariable("GG_SHOT_TRACE") == "1") Console.WriteLine(ex); } }
            Try("setup", () =>
            {
                using var w = new SetupWizard();
                Shot(w, "1-setup-welcome");
                Shot(w, "1b-setup-children", () => Call(w, "Children"));
                Shot(w, "1c-setup-rules", () =>
                {
                    var choices = (System.Collections.IList)typeof(SetupWizard).GetField("_choices", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(w)!;
                    foreach (var c in choices) c.GetType().GetField("Selected")!.SetValue(c, true);
                    Call(w, "Rules");
                });
                Shot(w, "1d-setup-done", () => Call(w, "Done"));
            });
            Try("new-account", () => { using var d = new NewAccountDialog(); Shot(d, "1e-new-account"); });
            Try("settings", () =>
            {
                using var s = new SettingsForm();
                Shot(s, "3-settings-children");
                Shot(s, "3b-settings-websites", () =>
                {
                    var page = (Panel)typeof(ParentWindow).GetField("Page", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(s)!;
                    page.AutoScrollPosition = new Point(0, page.DisplayRectangle.Height);
                });
                Shot(s, "4-settings-activity", () => Call(s, "ActivityPage"));
                Shot(s, "4c-settings-menu-folded", () =>
                {
                    static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(All(x)));
                    All(s).OfType<RoundButton>().First(b => b.AccessibleName == Txt.S("Fold the menu", "Menü einklappen")).PerformClick();
                    for (var i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(15); }
                });
                Shot(s, "4b-settings-phones", () => Call(s, "PhonesPage"));
                Shot(s, "5-settings-protection", () => Call(s, "ProtectionPage"));
            });
            Try("question", () =>
            {
                using var q = InApp.Card(Txt.S("Save your changes?", "Änderungen speichern?"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question,
                    yes: Txt.S("Save", "Speichern"), no: Txt.S("Don't save", "Nicht speichern"), cancel: Txt.S("Keep editing", "Weiter bearbeiten"));
                Shot(q, "9b-question");
            });
            Try("problem-report", () => { using var d = new CrashDialog(SampleReport()); Shot(d, "9-problem-report"); });
            Try("web-settings", () =>
            {
                if (!WebUi.Available) { Console.WriteLine("web-settings: WebView2 or the page files are missing"); return; }
                using var w = new WebWindow("GuardianGate") { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ShowInTaskbar = false };
                w.Show();
                var pages = new (string? Tab, string Name, string? Then)[]
                {
                    (null, "w1-settings-today", null), ("Rules", "w2-settings-rules", null), (Txt.S("Week", "Woche"), "w3-settings-report", null),
                    ("Phones", "w4-settings-phones", null), ("Protection", "w5-settings-protection", null), ("Web", "w6-settings-web", null),
                    (Txt.S("Family", "Familie"), "w7-settings-family", null),
                    ("Phones", "w8-settings-pairing", "document.querySelector('.view.on > .btn:last-of-type')?.click()"),
                };
                foreach (var (tab, name, then) in pages)
                {
                    if (w.Shot(Path.Combine(outDir, name + ".png"), tab, then)) done++; else { Console.WriteLine("web-settings: the page did not load"); break; }
                }
                // the same window made narrow, about the width of a phone: the menu shows icons only
                w.MinimumSize = Size.Empty;
                w.ClientSize = new Size(430, 860);
                if (w.Shot(Path.Combine(outDir, "w9-settings-narrow.png"), Txt.S("Today", "Heute"))) done++;
            });
            Try("add-child", () => { using var d = new AddChildDialog(ChildCandidates); Shot(d, "5b-add-child"); });
            Try("exception", () => { using var d = new ExceptionDialog(new DayRule(120)); Shot(d, "5c-other-day"); });
            Try("uninstall", () => { using var u = new UninstallForm(); Shot(u, "5d-uninstall"); });
            Try("child-window", () =>
            {
                var status = new StatusForm(new ServiceLink(), () => { });
                status.Update(ChildStatus("Allowed"));
                Shot(status, "6-child-window");
                Shot(status, "6b-child-ask", () => status.OpenAsk());
                Shot(status, "6c-child-waiting", () =>
                {
                    var s = ChildStatus("Allowed");
                    s["ask"] = new JsonObject { ["minutes"] = 30, ["status"] = "pending", ["given"] = 0 };
                    s["asksLeft"] = 2;
                    status.Update(s);
                });
                status.Dispose();
            });
            using (var note = WarningToast.TimeLeft(5)) { note.Opacity = 1; Shot(note, "8-child-warning"); }
            using (var note = WarningToast.TimeLeft(1)) { note.Opacity = 1; Shot(note, "8b-child-last-minute"); }
            using (var note = WarningToast.Answer(true, 30)) { note.Opacity = 1; Shot(note, "8c-child-more-time"); }
            void Block(string verdict, string file, string? press)
            {
                var bs = new BlockScreen(new ServiceLink(), () => { }, preview: true);
                bs.Show(ChildStatus(verdict));
                // press a button as the child or a parent would
                if (press != null)
                    ((Button)typeof(BlockScreen).GetField(press, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(bs)!).PerformClick();
                for (var i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(15); }
                var main = Application.OpenForms.Cast<Form>().Last(f => f.Text == "GuardianGate" && f.FormBorderStyle == FormBorderStyle.None);
                main.Location = new Point(-5000, -5000);
                main.Size = new Size(1280, 800);
                for (var i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(15); }
                using var bmp = new Bitmap(1280, 800);
                main.DrawToBitmap(bmp, new Rectangle(0, 0, 1280, 800));
                bmp.Save(Path.Combine(outDir, file + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                done++;
                bs.Hide();
            }
            Try("block", () => Block("OutOfTime", "7-child-time-is-up", null));
            Try("block-ask", () => Block("OutOfTime", "7b-child-time-is-up-ask", "_askButton"));
            Try("block-parent", () => Block("OutOfTime", "7c-child-time-is-up-parent", "_parentButton"));
            Try("bedtime", () => Block("Bedtime", "7d-child-bedtime", null));
            Try("other-screen", () =>
            {
                using var f = new LockForm { FormBorderStyle = FormBorderStyle.None, Size = new Size(576, 1024), BackColor = Look.Deep, StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000), ShowInTaskbar = false };
                var (title, info) = BlockScreen.OtherScreen(f, 1f, 576);
                title.Text = Txt.S("Your time is up for today", "Deine Zeit für heute ist um");
                info.Text = Txt.S("Well done, Kai. Save your things, see you tomorrow.", "Gut gemacht, Kai. Speichere deine Sachen, bis morgen.");
                Shot(f, "7e-child-other-screen");
            });
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        Console.WriteLine($"{done} screenshots in {outDir}");
        return done > 0 ? 0 : 1;
    }

    // A made-up problem report, for the preview.
    public static string SampleReport()
    {
        try { throw new InvalidOperationException(Txt.S("Sample error for the preview", "Beispielfehler für die Vorschau")); }
        catch (Exception ex) { return CrashLog.Format(ex, "preview", "window", DateTime.UtcNow); }
    }

    public static List<(bool Ok, string Text)> SampleChecks() => new()
    {
        (true, Txt.S("Protection is on", "Der Schutz ist an")),
        (true, Txt.S("Also works in Safe Mode", "Wirkt auch im abgesicherten Modus")),
        (true, Txt.S("Children cannot change the time zone", "Kinder können die Zeitzone nicht ändern")),
        (true, Txt.S("Kai uses a standard account", "Kai nutzt ein Standard-Konto")),
        (true, Txt.S("Mia uses a standard account", "Mia nutzt ein Standard-Konto")),
    };

    // What the service would tell the child's window.
    public static JsonObject ChildStatus(string verdict)
    {
        var limit = RuleEngine.RuleFor(SampleKai(DateOnly.FromDateTime(DateTime.Now)), DateOnly.FromDateTime(DateTime.Now)).LimitMinutes;
        return ChildStatus(verdict, limit);
    }

    private static JsonObject ChildStatus(string verdict, int limit) => new()
    {
        ["type"] = "status", ["linked"] = true, ["name"] = "Kai", ["verdict"] = verdict,
        ["minutesLeft"] = verdict == "Allowed" ? limit - UsedToday : 0, ["usedMinutes"] = UsedToday, ["limitMinutes"] = limit,
        ["bedtimeAt"] = verdict == "Allowed" ? BedStart.ToString("HH:mm") : null, ["freeAt"] = verdict == "Bedtime" ? BedEnd.ToString("HH:mm") : null,
        ["secondsUntilSignOut"] = verdict == "Allowed" ? null : 165,
        ["parents"] = new JsonArray(Txt.S("Parent", "Eltern")),
        ["ask"] = FakeAsk(), ["asksLeft"] = _fakeAsksLeft, ["web"] = new JsonObject { ["on"] = true, ["mode"] = "block", ["safeSearch"] = true, ["noPrivate"] = true }, ["dailyMinutes"] = limit,
    };

    // In the preview a request for more time is "answered" with yes after 6 seconds, so the whole flow can be seen.
    private static (int Minutes, DateTime At, bool Seen)? _fakeAsk;
    private static int _fakeAsksLeft = AskBox.MaxPerDay;

    private static JsonObject? FakeAsk()
    {
        if (_fakeAsk is not { } a) return null;
        var yes = DateTime.Now - a.At > TimeSpan.FromSeconds(6);
        return new JsonObject { ["minutes"] = a.Minutes, ["reason"] = "homework", ["status"] = yes ? "approved" : "pending", ["given"] = yes ? a.Minutes : 0 };
    }

    // Answers for the child's window in place of the service: any password works, nothing is saved.
    public static JsonObject? FakeService(JsonObject msg)
    {
        switch (msg["type"]?.GetValue<string>())
        {
            case "status": return ChildStatus("Allowed");
            case "parent-login": return new JsonObject { ["type"] = "login", ["ok"] = true, ["token"] = "preview", ["parent"] = Txt.S("Parent", "Eltern") };
            case "parent-action": return new JsonObject { ["type"] = "action", ["ok"] = true };
            case "ask":
                if (_fakeAsksLeft <= 0) return new JsonObject { ["type"] = "error", ["error"] = "limit" };
                _fakeAsk = (msg["minutes"]?.GetValue<int>() ?? 30, DateTime.Now, false);
                _fakeAsksLeft--;
                return new JsonObject { ["type"] = "ok" };
            case "ask-withdraw" or "ask-dismiss":
                _fakeAsk = null;
                return new JsonObject { ["type"] = "ok" };
            default: return null;
        }
    }
}

internal sealed class PreviewLauncher : ParentWindow
{
    public PreviewLauncher() : base(Txt.S("GuardianGate preview", "GuardianGate-Vorschau"))
    {
        ClientSize = new Size(780, 720);
        Header.Text = Txt.S("Preview · sample data · nothing is installed or changed", "Vorschau · Beispieldaten · nichts wird installiert oder geändert");
        var screens = new (string Label, string Hint, Action Open)[]
        {
            (Txt.S("Setup wizard", "Einrichtungs-Assistent"), Txt.S("What a parent sees when installing.", "Was Eltern beim Installieren sehen."), () => Open(new SetupWizard())),
            (Txt.S("Settings window", "Einstellungen"), Txt.S("Start menu, GuardianGate: children, rules, activity, phones, protection.", "Startmenü, GuardianGate: Kinder, Regeln, Aktivität, Handys, Schutz."), () => Open(new SettingsForm())),
            (Txt.S("Child: small window", "Kind: kleines Fenster"), Txt.S("From the tray icon: time left, the rules, and Ask for more time.", "Über das Symbol in der Taskleiste: Restzeit, die Regeln und Mehr Zeit anfragen."), ShowStatus),
            (Txt.S("Child: time is up", "Kind: Zeit ist um"), Txt.S("The full-screen notice. In the preview it has a Close button.", "Der Vollbild-Hinweis. In der Vorschau hat er einen Schließen-Knopf."), () => ShowBlock("OutOfTime")),
            (Txt.S("Child: bedtime", "Kind: Schlafenszeit"), Txt.S("The same notice at bedtime.", "Derselbe Hinweis zur Schlafenszeit."), () => ShowBlock("Bedtime")),
            (Txt.S("Child: warning", "Kind: Warnung"), Txt.S("The note 10, 5 and 1 minute before the end.", "Der Hinweis 10, 5 und 1 Minute vor dem Ende."),
                () => WarningToast.TimeLeft(5).Show()),
            (Txt.S("Problem report", "Problembericht"), Txt.S("What a parent sees if something goes wrong: Copy, and open an issue on GitHub.", "Was Eltern sehen, wenn etwas schiefgeht: Kopieren und ein Issue auf GitHub öffnen."),
                () => new CrashDialog(Preview.SampleReport()).ShowDialog(this)),
            (Txt.S("Phone app", "Handy-App"), Txt.S("Opens the phone app's preview in the browser.", "Öffnet die Vorschau der Handy-App im Browser."),
                () => Process.Start(new ProcessStartInfo(RelayHosts.Pick(RelayHosts.Primary) + "/app/#demo") { UseShellExecute = true })),
        };
        var grid = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(700, 0), WrapContents = true, BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 0) };
        var tones = new[] { GlowTone.Violet, GlowTone.Blue, GlowTone.Pink, GlowTone.Red, GlowTone.Teal, GlowTone.Gold, GlowTone.Violet };
        for (var i = 0; i < screens.Length; i++) grid.Controls.Add(new ClickCard(screens[i].Label, screens[i].Hint, screens[i].Open) { Tone = tones[i % tones.Length] });
        ShowPage(Ui.Heading(Txt.S("See every screen", "Alle Bildschirme ansehen"), 20f),
             Ui.Notice(Txt.S("Sample children (Kai and Mia). Needs no administrator rights, installs nothing; buttons that would change the PC only say what they would do.",
                             "Beispielkinder (Kai und Mia). Braucht keine Administratorrechte, installiert nichts; Knöpfe, die den PC ändern würden, sagen nur, was sie tun würden."), warning: false),
             grid);
        var close = Ui.Button(Txt.S("Close preview", "Vorschau schließen"));
        close.Click += (_, _) => Close();
        Buttons(close);
    }

    // One window at a time: the chosen screen takes this window's place; closing it (or Back) brings this back.
    private void Open(ParentWindow w)
    {
        w.ReturnTo = this;
        w.StartPosition = FormStartPosition.Manual;
        w.Location = new Point(Left + (Width - w.Width) / 2, Top + (Height - w.Height) / 2);
        w.FormClosed += (_, _) => Return(w.Bounds);
        Hide();
        w.Show();
    }

    private void Return(Rectangle where)
    {
        Location = new Point(where.X + (where.Width - Width) / 2, where.Y + (where.Height - Height) / 2);
        Show();
        Activate();
    }

    private void ShowStatus()
    {
        StatusForm? f = null;
        void Refresh() { if (f is { IsDisposed: false }) f.Update(Preview.ChildStatus("Allowed")); }
        f = new StatusForm(new ServiceLink(), Refresh);
        Refresh();
        // ask the "service" again every 2 seconds, like the real window does
        var poll = new System.Windows.Forms.Timer { Interval = 2000 };
        poll.Tick += (_, _) => { if (f.IsDisposed || !f.Visible) { poll.Dispose(); return; } Refresh(); };
        f.Shown += (_, _) => poll.Start();
        f.VisibleChanged += (_, _) => { if (!f.Visible && !Visible) Return(f.Bounds); };
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new Point(Left + (Width - 640) / 2, Top + 30);
        Hide();
        f.Show();
    }

    private void ShowBlock(string verdict)
    {
        var block = new BlockScreen(new ServiceLink(), () => { }, preview: true);
        block.Closed += () => BeginInvoke(() => Return(Bounds));
        Hide();
        block.Show(Preview.ChildStatus(verdict));
    }
}