using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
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

    // A picture or measuring run: no window comes onto the desktop. Every window is made off screen, without a
    // taskbar button, is never activated and never on top, so the person at the PC is not disturbed.
    public static bool Quiet { get; private set; }
    public static readonly Point OffScreen = new(-5000, -5000);

    // The clock of the pictures: always the same Wednesday afternoon, so a picture is the same on every day.
    public static readonly DateTime SampleNow = new(2026, 11, 11, 16, 5, 0);
    public static DateTime Now => NowWhen(Shooting);
    internal static DateTime NowWhen(bool shooting) => shooting ? SampleNow : DateTime.Now;

    // The window style of a quiet window: does not take the keyboard, not in Alt+Tab, never on top.
    internal const int WsExTopmost = 0x00000008, WsExToolWindow = 0x00000080, WsExNoActivate = 0x08000000;
    internal static int QuietStyle(int exStyle) => (exStyle | WsExNoActivate | WsExToolWindow) & ~WsExTopmost;

    // Where a quiet run keeps a window. Some windows centre themselves on the screen when they load: put back.
    internal static void Place(Form f)
    {
        f.StartPosition = FormStartPosition.Manual;
        f.Location = OffScreen;
        f.ShowInTaskbar = false;
        f.TopMost = false;
        f.Load += (_, _) => f.Location = OffScreen;
    }

    // A picture of a window as the screen shows it. Windows draws the controls of one parent into a picture from the
    // front to the back, so a control that lies over another one would end up under it. Each such control is drawn
    // once more, in the screen's order, where its parents let it be seen.
    internal static Bitmap Picture(Control window)
    {
        var bmp = new Bitmap(window.Width, window.Height);
        window.DrawToBitmap(bmp, new Rectangle(0, 0, window.Width, window.Height));
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor; // a copy, dot for dot
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        DrawInFront(window, g, window.Parent?.PointToScreen(window.Location) ?? window.Location, new Rectangle(0, 0, window.Width, window.Height));
        return bmp;
    }

    private static void DrawInFront(Control parent, Graphics g, Point origin, Rectangle seen)
    {
        var inside = parent.RectangleToScreen(parent.ClientRectangle);
        inside.Offset(-origin.X, -origin.Y);
        seen.Intersect(inside);
        if (seen.IsEmpty) return;
        var children = parent.Controls.Cast<Control>().Where(c => c.Visible && c.Width > 0 && c.Height > 0).ToList(); // the first is in front
        for (var i = children.Count - 1; i >= 0; i--)
        {
            var c = children[i];
            if (children.Skip(i + 1).Any(behind => behind.Bounds.IntersectsWith(c.Bounds)))
            {
                var at = parent.PointToScreen(c.Location);
                using var part = new Bitmap(c.Width, c.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                c.DrawToBitmap(part, new Rectangle(0, 0, c.Width, c.Height));
                g.SetClip(seen);
                g.DrawImage(part, new Rectangle(at.X - origin.X, at.Y - origin.Y, c.Width, c.Height), 0, 0, c.Width, c.Height, GraphicsUnit.Pixel);
                g.ResetClip();
            }
            DrawInFront(c, g, origin, seen);
        }
    }
    private delegate IntPtr CbtProc(int code, IntPtr w, IntPtr l);
    private static CbtProc? _noActivate; // kept, so the hook stays alive
    [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int kind, CbtProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    // For the thread of a quiet run: Windows asks before it activates a window of this thread, and the answer is no.
    internal static void KeepInBackground()
    {
        const int cbt = 5, activate = 5;
        _noActivate = (code, w, l) => code == activate ? 1 : CallNextHookEx(IntPtr.Zero, code, w, l);
        SetWindowsHookEx(cbt, _noActivate, IntPtr.Zero, GetCurrentThreadId());
    }

    // Sample data in a temporary folder, for a run that shows nothing on the desktop.
    internal static void BeginQuiet(string folder, bool shooting)
    {
        On = true;
        Quiet = true;
        Shooting = shooting;
        var dir = Path.Combine(Path.GetTempPath(), folder);
        try { Directory.Delete(dir, true); } catch { }
        ProtectedFolder.TrialDir = dir;
        Seed();
    }

    // The WebView2 profile of every preview (never the real settings window's).
    internal static string WebFolder => Path.Combine(Path.GetTempPath(), "GuardianGate-preview-wv2");

    // For the page in a picture run: its clock starts at the sample moment.
    internal static string ClockScript(DateTime at) =>
        $"(()=>{{const R=Date,off=new R({at.Year},{at.Month - 1},{at.Day},{at.Hour},{at.Minute},{at.Second}).getTime()-R.now();"
        + "class D extends R{constructor(...a){if(a.length)super(...a);else super(R.now()+off)}static now(){return R.now()+off}}"
        + "globalThis.Date=D})();";

    // Every picture of --preview-shots with its group. "--only" takes picture names and group names.
    public static readonly (string Name, string Group)[] Pictures =
    {
        ("0-preview", "setup"), ("1-setup-welcome", "setup"), ("1b-setup-children", "setup"), ("1c-setup-rules", "setup"), ("1d-setup-done", "setup"),
        ("5d-uninstall", "setup"),
        ("3-settings-children", "settings"), ("3b-settings-websites", "settings"), ("4-settings-activity", "settings"),
        ("4c-settings-menu-folded", "settings"), ("4b-settings-phones", "settings"), ("5-settings-protection", "settings"),
        ("1e-new-account", "dialogs"), ("5b-add-child", "dialogs"), ("5c-other-day", "dialogs"), ("9-problem-report", "dialogs"), ("9b-question", "dialogs"),
        ("w1-settings-today", "web"), ("w2-settings-rules", "web"), ("w3-settings-report", "web"), ("w4-settings-phones", "web"),
        ("w5-settings-protection", "web"), ("w6-settings-web", "web"), ("w7-settings-family", "web"), ("w8-settings-pairing", "web"), ("w9-settings-narrow", "web"),
        ("p1-phone-today", "phone"), ("p2-phone-rules", "phone"), ("p3-phone-web", "phone"), ("p4-phone-report", "phone"), ("p5-phone-family", "phone"),
        ("p6-phone-pairing", "phone"),
        ("d1-demo", "demo"),
        ("r1-relay-start", "relay"),
        ("6-child-window", "child"), ("6b-child-ask", "child"), ("6c-child-waiting", "child"),
        ("8-child-warning", "notes"), ("8b-child-last-minute", "notes"), ("8c-child-more-time", "notes"), ("8d-child-less-time", "notes"),
        ("7-child-time-is-up", "notice"), ("7b-child-time-is-up-ask", "notice"), ("7c-child-time-is-up-parent", "notice"), ("7d-child-bedtime", "notice"),
        ("7e-child-other-screen", "notice"),
        ("t1-tray-parent", "tray"), ("t2-tray-child", "tray"),
    };

    // The pictures of pages with the sphere of dots, which are taken with the sphere standing still.
    public static readonly string[] StillPictures = { "w4-settings-phones", "w8-settings-pairing", "p6-phone-pairing" };

    // "a,b" of --only as a set; null (take everything) without it.
    public static HashSet<string>? ParseOnly(string? list) =>
        string.IsNullOrWhiteSpace(list) ? null : list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

    // True when a picture is to be taken: no --only, or it names the picture or its group.
    public static bool Wanted(IReadOnlyCollection<string>? only, string name, string group) =>
        only == null || only.Contains(name, StringComparer.OrdinalIgnoreCase) || only.Contains(group, StringComparer.OrdinalIgnoreCase);

    public static List<string> Selected(IReadOnlyCollection<string>? only) => Pictures.Where(p => Wanted(only, p.Name, p.Group)).Select(p => p.Name).ToList();

    // What --only names that is neither a picture nor a group.
    public static List<string> UnknownNames(IReadOnlyCollection<string>? only) =>
        (only ?? Array.Empty<string>()).Where(o => !Pictures.Any(p => p.Name.Equals(o, StringComparison.OrdinalIgnoreCase) || p.Group.Equals(o, StringComparison.OrdinalIgnoreCase))).ToList();
    public static void Guard(string what)
    {
        if (On) throw new InvalidOperationException(Txt.S($"Preview: {what} is not done. Nothing on this PC is changed.",
                                                          $"Vorschau: {what} wird nicht ausgeführt. Auf diesem PC wird nichts geändert."));
    }

    public const string KaiSid = "S-1-5-21-0-0-0-1001", MiaSid = "S-1-5-21-0-0-0-1002", ParentSid = "S-1-5-21-0-0-0-1000";

    public static string ParentName => Txt.S("Parent", "Eltern");

    // The PC's name in the preview (the phone app shows it): never this PC's real name.
    public static string PcName => Txt.S("Family PC", "Familien-PC");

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
        var today = DateOnly.FromDateTime(Now);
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
    // While taking screenshots nothing moves (Anim.Motion) and the clock is the sample moment (the same picture every time).
    public static bool Shooting { get; private set; }

    // only: picture names and group names, comma separated ("w1-settings-today,notes"); without it every picture.
    public static int Shots(string outDir, string? only = null)
    {
        var want = ParseOnly(only);
        if (UnknownNames(want) is { Count: > 0 } unknown)
        {
            Console.WriteLine("--only: no picture or group is called " + string.Join(", ", unknown));
            Console.WriteLine("groups: " + string.Join(", ", Pictures.Select(p => p.Group).Distinct()));
            return 2;
        }
        BeginQuiet("GuardianGate-preview-shots", shooting: true);
        try { Directory.Delete(WebFolder, true); } catch { } // the page starts without anything an earlier preview kept
        Directory.CreateDirectory(outDir);
        var done = 0;
        var ui = new Thread(() =>
        {
            Application.EnableVisualStyles();
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            KeepInBackground();
            bool Want(string name) => Wanted(want, name, Pictures.First(p => p.Name == name).Group);
            void Settle(int rounds = 20) { for (var i = 0; i < rounds; i++) { Application.DoEvents(); Thread.Sleep(15); } }
            void Shot(Form f, string name, Action? before = null)
            {
                if (!Want(name)) return;
                if (!f.Visible) { Place(f); f.Show(); }
                Settle();
                before?.Invoke();
                Settle();
                using var bmp = Picture(f);
                bmp.Save(Path.Combine(outDir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                done++;
            }
            void Call(object o, string method) =>
                o.GetType().GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, Type.EmptyTypes)!.Invoke(o, null);

            // Each screen on its own, so one that fails does not stop the others. A window is only made when one of
            // its pictures is wanted, and each picture sets up what it shows, so it is the same alone and in a full run.
            void Try(string name, string[] pictures, Action a)
            {
                if (!pictures.Any(Want)) return;
                try { a(); }
                catch (Exception ex) { Console.WriteLine($"{name}: {ex.GetType().Name}: {ex.Message}"); if (Environment.GetEnvironmentVariable("GG_SHOT_TRACE") == "1") Console.WriteLine(ex); }
            }
            Try("launcher", new[] { "0-preview" }, () => { using var l = new PreviewLauncher(); Shot(l, "0-preview"); });
            Try("setup", new[] { "1-setup-welcome", "1b-setup-children", "1c-setup-rules", "1d-setup-done" }, () =>
            {
                using var w = new SetupWizard();
                void ChooseAll()
                {
                    var choices = (System.Collections.IList)typeof(SetupWizard).GetField("_choices", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(w)!;
                    foreach (var c in choices) c.GetType().GetField("Selected")!.SetValue(c, true);
                }
                Shot(w, "1-setup-welcome");
                Shot(w, "1b-setup-children", () => Call(w, "Children"));
                Shot(w, "1c-setup-rules", () => { ChooseAll(); Call(w, "Rules"); });
                Shot(w, "1d-setup-done", () => { ChooseAll(); Call(w, "Done"); });
            });
            Try("new-account", new[] { "1e-new-account" }, () => { using var d = new NewAccountDialog(); Shot(d, "1e-new-account"); });
            Try("settings", new[] { "3-settings-children", "3b-settings-websites", "4-settings-activity", "4c-settings-menu-folded", "4b-settings-phones", "5-settings-protection" }, () =>
            {
                using var s = new SettingsForm();
                var folded = false;
                void Fold()
                {
                    if (folded) return;
                    folded = true;
                    static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(All(x)));
                    All(s).OfType<RoundButton>().First(b => b.AccessibleName == Txt.S("Fold the menu", "Menü einklappen")).PerformClick();
                    Settle(30);
                }
                Shot(s, "3-settings-children");
                Shot(s, "3b-settings-websites", () =>
                {
                    var page = (Panel)typeof(ParentWindow).GetField("Page", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(s)!;
                    page.AutoScrollPosition = new Point(0, page.DisplayRectangle.Height);
                });
                Shot(s, "4-settings-activity", () => Call(s, "ActivityPage"));
                Shot(s, "4c-settings-menu-folded", () => { Call(s, "ActivityPage"); Fold(); });
                Shot(s, "4b-settings-phones", () => { Fold(); Call(s, "PhonesPage"); });
                Shot(s, "5-settings-protection", () => { Fold(); Call(s, "ProtectionPage"); });
            });
            Try("question", new[] { "9b-question" }, () =>
            {
                using var q = InApp.Card(Txt.S("Save your changes?", "Änderungen speichern?"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question,
                    yes: Txt.S("Save", "Speichern"), no: Txt.S("Don't save", "Nicht speichern"), cancel: Txt.S("Keep editing", "Weiter bearbeiten"));
                Shot(q, "9b-question");
            });
            Try("problem-report", new[] { "9-problem-report" }, () => { using var d = new CrashDialog(SampleReport()); Shot(d, "9-problem-report"); });

            // The web pictures: one quiet window per layout, a click on the menu entry, then the picture.
            void Web(string name, (string? Tab, string Name, string? Then)[] pages, Func<WebWindow> make)
            {
                Try(name, pages.Select(p => p.Name).ToArray(), () =>
                {
                    if (!WebUi.Available) { Console.WriteLine($"{name}: WebView2 or the page files are missing"); return; }
                    using var w = make();
                    w.Show();
                    foreach (var (tab, picture, then) in pages)
                    {
                        if (!Want(picture)) continue;
                        // A page with the moving sphere is taken as someone who asked for less motion sees it: the
                        // sphere stands still as the page was built, so the picture is the same in every run. The
                        // sphere reads that wish when its page opens: a page that is already open is loaded again.
                        if (StillPictures.Contains(picture))
                        {
                            WebWindow.Wait(() => w.Loaded.Task.IsCompleted, 20000);
                            if (w.DevTools("Emulation.setEmulatedMedia", PreviewPerf.StillMedia) == null)
                            { Console.WriteLine($"{name}: the page could not be told to stand still"); break; }
                            if (tab == null && then == null) { w.Eval("location.reload()"); WebWindow.Wait(() => false, 1200); }
                        }
                        if (w.Shot(Path.Combine(outDir, picture + ".png"), tab, then)) done++; else { Console.WriteLine($"{name}: the page did not load, or its picture stayed empty"); break; }
                        if (StillPictures.Contains(picture)) w.DevTools("Emulation.setEmulatedMedia", "{\"features\":[]}");
                    }
                });
            }
            Web("web-settings", new (string?, string, string?)[]
            {
                (null, "w1-settings-today", null), ("Rules", "w2-settings-rules", null), (Txt.S("Week", "Woche"), "w3-settings-report", null),
                ("Phones", "w4-settings-phones", null), ("Protection", "w5-settings-protection", null), ("Web", "w6-settings-web", null),
                (Txt.S("Family", "Familie"), "w7-settings-family", null),
                ("Phones", "w8-settings-pairing", "document.querySelector('.page > .btn-main')?.click()"),
            }, () => new WebWindow("GuardianGate") { Quiet = true });
            // the same window made narrow, about the width of a phone: the menu shows icons only
            Web("web-narrow", new (string?, string, string?)[] { (Txt.S("Today", "Heute"), "w9-settings-narrow", null) },
                () => new WebWindow("GuardianGate") { Quiet = true, MinimumSize = Size.Empty, ClientSize = new Size(430, 860) });
            // the parent's phone app, fed by the sample family
            Web("phone", new (string?, string, string?)[]
            {
                (null, "p1-phone-today", null), ("Rules", "p2-phone-rules", null), ("Web", "p3-phone-web", null),
                (Txt.S("Week", "Woche"), "p4-phone-report", null), (Txt.S("Family", "Familie"), "p5-phone-family", null),
            }, () => new WebWindow("GuardianGate", "#phone") { Quiet = true, MinimumSize = Size.Empty, ClientSize = new Size(390, 844) });
            // the phone app before it is paired: the first screen a parent sees on a phone
            Web("phone-pairing", new (string?, string, string?)[] { (null, "p6-phone-pairing", null) },
                () => new WebWindow("GuardianGate", "#phone-pair") { Quiet = true, MinimumSize = Size.Empty, ClientSize = new Size(390, 844) });
            // the demo, which the relay's start page and the pairing screen link to: the parent's phone and the child's PC
            Web("demo", new (string?, string, string?)[] { (null, "d1-demo", null) },
                () => new WebWindow("GuardianGate", "#demo") { Quiet = true, MinimumSize = Size.Empty, ClientSize = new Size(1366, 900) });
            // the relay's start page, written to a file by tools/render-status-page.mjs
            if (Want("r1-relay-start") && !System.IO.File.Exists(Environment.GetEnvironmentVariable(WebUi.RelayPageVariable) ?? ""))
                Console.WriteLine($"relay: no picture. Run  node tools/render-status-page.mjs <file>  and set {WebUi.RelayPageVariable} to that file.");
            else
                Web("relay", new (string?, string, string?)[] { (null, "r1-relay-start", null) },
                    () => new WebWindow("GuardianGate", "/" + WebUi.RelayPagePath) { Quiet = true, MinimumSize = Size.Empty, ClientSize = new Size(760, 900) });

            Try("add-child", new[] { "5b-add-child" }, () => { using var d = new AddChildDialog(ChildCandidates); Shot(d, "5b-add-child"); });
            Try("exception", new[] { "5c-other-day" }, () => { using var d = new ExceptionDialog(new DayRule(120)); Shot(d, "5c-other-day"); });
            Try("uninstall", new[] { "5d-uninstall" }, () => { using var u = new UninstallForm(); Shot(u, "5d-uninstall"); });
            Try("child-window", new[] { "6-child-window", "6b-child-ask", "6c-child-waiting" }, () =>
            {
                using var status = new StatusForm(new ServiceLink(), () => { });
                status.Update(ChildStatus("Allowed"));
                Shot(status, "6-child-window");
                Shot(status, "6b-child-ask", () => status.OpenAsk());
                Shot(status, "6c-child-waiting", () =>
                {
                    status.OpenAsk();
                    var s = ChildStatus("Allowed");
                    s["ask"] = new JsonObject { ["minutes"] = 30, ["status"] = "pending", ["given"] = 0 };
                    s["asksLeft"] = 2;
                    status.Update(s);
                });
            });
            void Note(string name, Func<WarningToast> make) => Try(name, new[] { name }, () => { using var note = make(); note.Opacity = 1; Shot(note, name); });
            Note("8-child-warning", () => WarningToast.TimeLeft(5));
            Note("8b-child-last-minute", () => WarningToast.TimeLeft(1));
            Note("8c-child-more-time", () => WarningToast.Answer(true, 30));
            Note("8d-child-less-time", () => WarningToast.LessTime(15, 25));
            void Block(string verdict, string file, string? press) => Try(file, new[] { file }, () =>
            {
                var bs = new BlockScreen(new ServiceLink(), () => { }, preview: true);
                bs.Show(ChildStatus(verdict));
                // press a button as the child or a parent would
                if (press != null)
                    ((Button)typeof(BlockScreen).GetField(press, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(bs)!).PerformClick();
                Settle(40);
                // the quiet notice is one window of 1280 x 800, off the desktop
                var main = Application.OpenForms.Cast<Form>().Last(f => f.Text == "GuardianGate" && f.FormBorderStyle == FormBorderStyle.None);
                using var bmp = Picture(main);
                bmp.Save(Path.Combine(outDir, file + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                done++;
                bs.Hide();
            });
            Block("OutOfTime", "7-child-time-is-up", null);
            Block("OutOfTime", "7b-child-time-is-up-ask", "_askButton");
            Block("OutOfTime", "7c-child-time-is-up-parent", "_parentButton");
            Block("Bedtime", "7d-child-bedtime", null);
            Try("other-screen", new[] { "7e-child-other-screen" }, () =>
            {
                using var f = new LockForm { FormBorderStyle = FormBorderStyle.None, Size = new Size(576, 1024), BackColor = Look.Deep };
                var (title, info) = BlockScreen.OtherScreen(f, 1f, 576);
                title.Text = Txt.S("Your time is up for today", "Deine Zeit für heute ist um");
                info.Text = Txt.S("Well done, Kai. Save your things, see you tomorrow.", "Gut gemacht, Kai. Speichere deine Sachen, bis morgen.");
                Shot(f, "7e-child-other-screen");
            });
            // The menus of the two icons beside the clock, made where the icons make them (TrayMenus). A menu is
            // drawn into its picture without being opened.
            void Menu(string name, Func<ContextMenuStrip> make) => Try(name, new[] { name }, () =>
            {
                using var menu = make();
                using var bmp = TrayMenus.Picture(menu);
                bmp.Save(Path.Combine(outDir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                done++;
            });
            Menu("t1-tray-parent", () =>
            {
                var (menu, state) = TrayMenus.Parent(() => { });
                state.Text = TrayMenus.ParentLine(running: true); // what the icon's code writes there after its first look
                return menu;
            });
            Menu("t2-tray-child", () => TrayMenus.Child(() => { }, () => { }));
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        Console.WriteLine($"{done} screenshots in {outDir}");
        if (WebWindow.CaptureStep is string step) Console.WriteLine("web pictures: " + step);
        Console.WriteLine(WebWindow.WasOnScreen
            ? "quiet: no, the web window was on the screen behind the other windows while its pictures were taken"
            : "quiet: yes");
        return done > 0 ? 0 : 1;
    }

    // A made-up problem report, for the preview. The report names the line of its sample error. That line keeps
    // its number, whatever is added above it in this file: the picture 9-problem-report shows it.
    public static string SampleReport()
    {
#line 422
        try { throw new InvalidOperationException(Txt.S("Sample error for the preview", "Beispielfehler für die Vorschau")); }
#line default
        catch (Exception ex) { return CrashLog.Format(ex, "preview", "window", Now.ToUniversalTime()); }
    }

    public static List<(bool Ok, string Text)> SampleChecks() => new()
    {
        (true, Txt.S("Protection is on", "Der Schutz ist an")),
        (true, Txt.S("Also works in Safe Mode", "Wirkt auch im abgesicherten Modus")),
        (true, Txt.S("Children cannot change the time zone", "Kinder können die Zeitzone nicht ändern")),
        (true, Txt.S("Kai uses a standard account", "Kai nutzt ein Standard-Konto")),
        (true, Txt.S("Mia uses a standard account", "Mia nutzt ein Standard-Konto")),
    };

    // What the sample children do right now, for the Today page: Kai is at the PC in a game, Mia is not signed in.
    public static LiveChild? SampleLive(string sid) =>
        sid == KaiSid ? new LiveChild(true, true, "Minecraft") : sid == MiaSid ? new LiveChild(false, false, null) : null;

    // What the service would tell the child's window.
    public static JsonObject ChildStatus(string verdict)
    {
        var today = DateOnly.FromDateTime(Now);
        var limit = RuleEngine.RuleFor(SampleKai(today), today).LimitMinutes;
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
            (Txt.S("Phone app", "Handy-App"), Txt.S("The parent's phone app with the sample family, in a window the size of a phone.", "Die Handy-App der Eltern mit der Beispielfamilie, in einem Fenster so groß wie ein Handy."), ShowPhone),
        };
        var grid = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(700, 0), WrapContents = true, BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 0) };
        foreach (var screen in screens) grid.Controls.Add(new ClickCard(screen.Label, screen.Hint, screen.Open));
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

    // The phone app in a window of its own, fed by the sample family (no browser and no internet needed).
    // Without WebView2 the app's own preview opens in the browser instead.
    private void ShowPhone()
    {
        if (!WebUi.Available)
        {
            Process.Start(new ProcessStartInfo(RelayHosts.Pick(RelayHosts.Primary) + "/app/#demo") { UseShellExecute = true });
            return;
        }
        var w = new WebWindow("GuardianGate", "#phone") { MinimumSize = Size.Empty, ClientSize = new Size(390, 844), StartPosition = FormStartPosition.Manual };
        w.Location = new Point(Left + (Width - w.Width) / 2, Math.Max(0, Top + (Height - w.Height) / 2));
        w.FormClosed += (_, _) => Return(w.Bounds);
        Hide();
        w.Show();
    }

    private void ShowBlock(string verdict)
    {
        var block = new BlockScreen(new ServiceLink(), () => { }, preview: true);
        block.Closed += () => BeginInvoke(() => Return(Bounds));
        Hide();
        block.Show(Preview.ChildStatus(verdict));
    }
}