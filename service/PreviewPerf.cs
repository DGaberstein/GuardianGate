using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Web.WebView2.Core;

namespace GuardianGate.Service;

// "GuardianGate.exe --preview-perf <out.json> [--runs N]": measures how fast the windows start, build up and change
// pages, what they cost while nothing happens, how the pages fit every screen size, and how long one pass of the
// service's rules takes. Sample data, no administrator rights, nothing appears on the desktop; animations run as a
// person sees them. Every number is taken N times (5 unless told) and written as median, smallest and largest.
// tools/perf-report.mjs turns two of these files into before/after tables.
public static class PreviewPerf
{
    public static readonly string[] Sections = { "process", "windows", "screens", "idle", "serviceTick", "sizes", "resize", "machine" };
    public const int DefaultRuns = 5, IdleSeconds = 20, TickPasses = 200, ResizeSteps = 20;

    internal static readonly string[] PcTabs = { "today", "rules", "web", "report", "family", "phones", "protection" };
    internal static readonly string[] PhoneTabs = { "today", "rules", "web", "report", "family" };
    internal static readonly Size[] PhoneSizes = { new(320, 568), new(360, 640), new(390, 844), new(430, 932) };
    internal static readonly Size[] PcSizes = { new(720, 520), new(820, 600), new(1080, 760), new(1366, 768), new(1920, 1080), new(2560, 1440), new(3840, 2160) };

    internal static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0;
        var sorted = values.OrderBy(v => v).ToList();
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    // What is written for one number: the median of its runs, the smallest, the largest, and how many runs.
    internal static JsonObject Stat(IReadOnlyList<double> values) => new()
    {
        ["median"] = Math.Round(Median(values), 2),
        ["min"] = Math.Round(values.Count == 0 ? 0 : values.Min(), 2),
        ["max"] = Math.Round(values.Count == 0 ? 0 : values.Max(), 2),
        ["n"] = values.Count,
    };

    // Everything measured, by path ("windows/notice/shownMs"): numbers taken once per run, and facts taken once.
    internal sealed class Samples
    {
        private readonly List<string> _order = new();
        private readonly Dictionary<string, List<double>> _numbers = new();
        private readonly Dictionary<string, JsonNode?> _facts = new();

        public void Add(string path, double value)
        {
            if (!_numbers.TryGetValue(path, out var list)) { _numbers[path] = list = new(); _order.Add(path); }
            list.Add(value);
        }

        public void Fact(string path, JsonNode? value)
        {
            if (!_facts.ContainsKey(path) && !_numbers.ContainsKey(path)) _order.Add(path);
            _facts[path] = value;
        }

        // One object per section, always all of them and in the same order; a path's parts become nested objects.
        public JsonObject ToJson()
        {
            var root = new JsonObject();
            foreach (var section in Sections) root[section] = new JsonObject();
            foreach (var path in _order)
            {
                var parts = path.Split('/');
                var at = root;
                foreach (var part in parts[..^1]) at = at[part] as JsonObject ?? (JsonObject)(at[part] = new JsonObject())!;
                at[parts[^1]] = _numbers.TryGetValue(path, out var list) ? Stat(list) : _facts[path]?.DeepClone();
            }
            return root;
        }

        // The sections that got nothing: a run with one of these did not work.
        public List<string> Empty() => Sections.Where(s => !_order.Any(p => p.StartsWith(s + "/", StringComparison.Ordinal))).ToList();
    }

    public static int Run(string outFile, int runs)
    {
        runs = Math.Clamp(runs, 1, 50);
        Preview.BeginQuiet("GuardianGate-preview-perf", shooting: false);
        var s = new Samples();
        var started = Stopwatch.StartNew();
        Machine(s, runs);
        for (var run = 0; run < runs; run++) Try("process", () => ProcessStart(s));
        for (var run = 0; run < runs; run++) { var r = run; Try("serviceTick", () => ServiceTick(s, r)); }
        var ui = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.DpiUnawareGdiScaled); // as the real windows
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            Preview.KeepInBackground();
            for (var run = 0; run < runs; run++)
            {
                Console.WriteLine($"run {run + 1} of {runs} ({started.Elapsed.TotalSeconds:0} s)");
                var first = run == 0;
                Try("windows", () => NativeWindows(s));
                Try("web", () => Web(s, first));
                Try("phone", () => Phone(s));
                Try("settings", () => Settings(s));
                Try("child", () => ChildWindows(s));
            }
            Console.WriteLine($"sizes ({started.Elapsed.TotalSeconds:0} s)");
            Try("sizes", () => Sizes(s));
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        s.Fact("machine/seconds", Math.Round(started.Elapsed.TotalSeconds));

        var full = Path.GetFullPath(outFile);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, s.ToJson().ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
        Console.WriteLine($"measured in {started.Elapsed.TotalSeconds:0} s: {full}");
        Console.WriteLine(WebWindow.WasOnScreen ? "quiet: no" : "quiet: yes");
        var empty = s.Empty();
        if (empty.Count > 0) Console.WriteLine("nothing measured for: " + string.Join(", ", empty));
        return empty.Count == 0 && _failed == 0 ? 0 : 1;
    }

    private static int _failed;

    private static void Try(string name, Action a)
    {
        try { a(); }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"{name}: {ex.GetType().Name}: {ex.Message}");
            if (Environment.GetEnvironmentVariable("GG_SHOT_TRACE") == "1") Console.WriteLine(ex);
        }
    }

    // ---------- the PC and the build ----------

    private static void Machine(Samples s, int runs)
    {
        string cpu;
        try { cpu = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? "unknown"; }
        catch (Exception) { cpu = "unknown"; }
        string webView;
        try { webView = CoreWebView2Environment.GetAvailableBrowserVersionString() ?? "missing"; } catch (Exception) { webView = "missing"; }
        var screen = Screen.PrimaryScreen?.Bounds ?? Rectangle.Empty;
        s.Fact("machine/cpu", cpu.Trim());
        s.Fact("machine/cores", Environment.ProcessorCount);
        s.Fact("machine/memoryGb", Math.Round(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824.0, 1));
        s.Fact("machine/windows", Environment.OSVersion.VersionString);
        s.Fact("machine/dotnet", RuntimeInformation.FrameworkDescription);
        s.Fact("machine/webView2", webView);
        s.Fact("machine/screen", $"{screen.Width}x{screen.Height}");
        s.Fact("machine/animations", SystemInformation.UIEffectsEnabled);
#if DEBUG
        s.Fact("machine/build", "Debug");
#else
        s.Fact("machine/build", "Release");
#endif
        s.Fact("machine/version", SetupActions.Version);
        s.Fact("machine/commit", Commit(AppContext.BaseDirectory));
        s.Fact("machine/runs", runs);
        s.Fact("machine/date", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
    }

    // The commit of the source folder this build lies in (read from .git; "unknown" for an installed program).
    internal static string Commit(string from)
    {
        try
        {
            for (var dir = new DirectoryInfo(from); dir != null; dir = dir.Parent)
            {
                var git = Path.Combine(dir.FullName, ".git");
                if (!Directory.Exists(git)) continue;
                var head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
                if (!head.StartsWith("ref: ", StringComparison.Ordinal)) return Short(head);
                var name = head[5..];
                var file = Path.Combine(git, name.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(file)) return Short(File.ReadAllText(file).Trim());
                var packed = Path.Combine(git, "packed-refs");
                var line = File.Exists(packed) ? File.ReadLines(packed).FirstOrDefault(l => l.EndsWith(" " + name, StringComparison.Ordinal)) : null;
                return line == null ? "unknown" : Short(line.Split(' ')[0]);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return "unknown";
        static string Short(string hash) => hash.Length >= 7 ? hash[..7] : "unknown";
    }

    // ---------- starting the program ----------

    // The cost of starting this program at all: "gg help" from start to end.
    private static void ProcessStart(Samples s)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("the program path is not known");
        var sw = Stopwatch.StartNew();
        using var p = Process.Start(new ProcessStartInfo(exe, "help") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })
            ?? throw new InvalidOperationException("the program did not start");
        p.ErrorDataReceived += (_, _) => { };
        p.BeginErrorReadLine();
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        s.Add("process/helpMs", sw.Elapsed.TotalMilliseconds);
    }

    // ---------- one pass of the service ----------

    // A PC for the rules loop that changes nothing in Windows: the sample accounts and Kai signed in.
    private sealed class SampleHost : IPcHost
    {
        public DateTime Now { get; set; }
        public List<WinAccount> Accounts() => Preview.Accounts;
        public List<UserSession> Sessions() => new() { new UserSession(3, "Kai", "PC", Preview.KaiSid, Active: true) };
        public void Disconnect(int sessionId) { }
        public void Logoff(int sessionId) { }
        public void StartChildWindow(int sessionId) { }
        public bool ApplyWeb(string sid, WebFilterSettings? settings) => true;
        public List<string> ApplyDns(string? level) => new();
        public void Harden() { }
        public void ProblemReport(Exception ex, string where) { }
    }

    private static void ServiceTick(Samples s, int run)
    {
        // every run on its own Wednesday afternoon, so Kai is allowed and time counts in each
        var host = new SampleHost { Now = Preview.SampleNow.AddDays(7 * run) };
        var children = new ChildSessions();
        var worker = new RulesWorker(NullLogger<RulesWorker>.Instance, host, new SettingsStore(), new UsageStore(), children, new ActivityStore(), new Alerts());
        var ms = new List<double>(TickPasses);
        for (var i = 0; i < TickPasses; i++)
        {
            // Kai's window answers, as it does every two seconds on a real PC: a pass with a silent window is the
            // rare one (it ends in the alert that the window is kept from running)
            children.Report(3, Preview.KaiSid, false, false, host.Now);
            var sw = Stopwatch.StartNew();
            worker.RunTick(5);
            ms.Add(sw.Elapsed.TotalMilliseconds);
            host.Now = host.Now.AddSeconds(5);
        }
        s.Add("serviceTick/meanMs", ms.Skip(1).Average());
        s.Add("serviceTick/worstMs", ms.Skip(1).Max());
        s.Add("serviceTick/firstMs", ms[0]); // the first pass also reads the accounts and writes the browser rules
        s.Fact("serviceTick/passes", TickPasses);
    }

    // ---------- helpers for windows ----------

    [DllImport("user32.dll")] private static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr handles, uint ms, uint wake, uint flags);

    // Lets the windows work for a while as in a normal message loop: sleeps until a message comes (no busy waiting,
    // so the idle numbers are the windows' own).
    private static void Pump(int ms)
    {
        var end = Environment.TickCount64 + ms;
        while (true)
        {
            Application.DoEvents();
            var left = end - Environment.TickCount64;
            if (left <= 0) return;
            MsgWaitForMultipleObjectsEx(0, IntPtr.Zero, (uint)left, 0x04FF /* any message */, 0x0004 /* also ones already waiting */);
        }
    }

    // From before the constructor until the window is shown and has painted itself and everything in it.
    private static T Open<T>(Samples s, string key, Func<T> make) where T : Form
    {
        var sw = Stopwatch.StartNew();
        var f = make();
        Preview.Place(f);
        f.Show();
        Application.DoEvents();
        s.Add($"windows/{key}/shownMs", sw.Elapsed.TotalMilliseconds);
        return f;
    }

    private static void Call(object o, string method) =>
        o.GetType().GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, Type.EmptyTypes)!.Invoke(o, null);

    // Tells a window it is the one in use, as when a parent works in it (a quiet window is never really activated).
    private static void InUse(Form f) =>
        typeof(Form).GetMethod("OnActivated", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(f, new object[] { EventArgs.Empty });

    private sealed class TimerCount : IMessageFilter
    {
        public int Count;
        public bool PreFilterMessage(ref Message m) { if (m.Msg == 0x0113) Count++; return false; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, Id; public IntPtr Heap; public uint Module, Threads, Parent; public int Priority; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe;
    }
    [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    // The WebView2 processes that belong to this program: its children and their children.
    private static List<int> WebProcesses()
    {
        var parents = new List<(int Id, int Parent, string Exe)>();
        var snapshot = CreateToolhelp32Snapshot(0x2, 0);
        if (snapshot == new IntPtr(-1)) return new();
        try
        {
            var e = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            for (var more = Process32FirstW(snapshot, ref e); more; more = Process32NextW(snapshot, ref e)) parents.Add(((int)e.Id, (int)e.Parent, e.Exe));
        }
        finally { CloseHandle(snapshot); }
        var mine = new HashSet<int> { Environment.ProcessId };
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var p in parents)
                if (mine.Contains(p.Parent) && p.Exe.StartsWith("msedgewebview2", StringComparison.OrdinalIgnoreCase) && mine.Add(p.Id)) grew = true;
        }
        mine.Remove(Environment.ProcessId);
        return mine.ToList();
    }

    private static double CpuMs(IEnumerable<int> processes)
    {
        var sum = 0.0;
        foreach (var id in processes)
        {
            try { using var p = Process.GetProcessById(id); sum += p.TotalProcessorTime.TotalMilliseconds; }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        return sum;
    }

    // Processor time and timer ticks per minute while the window is open and nothing happens.
    private static void Idle(Samples s, string key, WebWindow? web = null)
    {
        Pump(1500); // entrances and first answers are over
        var processes = new List<int> { Environment.ProcessId };
        if (web != null) processes.AddRange(WebProcesses());
        var count = new TimerCount();
        Application.AddMessageFilter(count);
        var calls = PageCalls(web);
        var asked = web?.Asked ?? 0;
        var cpu = CpuMs(processes);
        var sw = Stopwatch.StartNew();
        Pump(IdleSeconds * 1000);
        var minutes = sw.Elapsed.TotalMinutes;
        var used = CpuMs(processes) - cpu;
        Application.RemoveMessageFilter(count);
        s.Add($"idle/{key}/cpuMsPerMinute", used / minutes);
        s.Add($"idle/{key}/timerTicksPerMinute", count.Count / minutes);
        if (web != null)
        {
            // what the page starts by itself (timers, frames), and what it asks of this program
            s.Add($"idle/{key}/pageCallsPerMinute", (PageCalls(web) - calls) / minutes);
            s.Add($"idle/{key}/asksPerMinute", (web.Asked - asked) / minutes);
            s.Add($"idle/{key}/processes", processes.Count);
        }
        s.Fact("idle/seconds", IdleSeconds);
    }

    // ---------- the native windows ----------

    private static void NativeWindows(Samples s)
    {
        void Shut(Form f) { f.Close(); f.Dispose(); Application.DoEvents(); }
        Shut(Open(s, "previewLauncher", () => new PreviewLauncher()));
        var setup = Open(s, "setupWizard", () => new SetupWizard());
        Resize(s, "setupWizard", setup);
        Shut(setup);
        Shut(Open(s, "uninstallForm", () => new UninstallForm()));
        Shut(Open(s, "crashDialog", () => new CrashDialog(Preview.SampleReport())));
    }

    private static void Settings(Samples s)
    {
        var f = Open(s, "settingsForm", () => new SettingsForm());
        Pump(800);
        // The Phones page asks which relay answers, at most once in 5 minutes. That is a look into the network and
        // no part of building the page, so it is taken first and on its own; the page then finds the answer.
        var look = Stopwatch.StartNew();
        RelayHosts.Failed();
        RelayHosts.Pick(RelayHosts.Primary);
        s.Add("screens/settingsForm/relayLookup/ms", look.Elapsed.TotalMilliseconds);
        foreach (var page in new[] { "ActivityPage", "PhonesPage", "ProtectionPage", "ChildrenPage" })
        {
            var sw = Stopwatch.StartNew();
            Call(f, page);
            Application.DoEvents();
            s.Add($"screens/settingsForm/{page}/ms", sw.Elapsed.TotalMilliseconds);
            Pump(700);
        }
        Resize(s, "settingsForm", f);
        InUse(f);
        Idle(s, "settingsForm");
        f.Close(); f.Dispose();
        Application.DoEvents();
    }

    private static void ChildWindows(Samples s)
    {
        var status = Open(s, "statusForm", () =>
        {
            var f = new StatusForm(new ServiceLink(), () => { });
            f.Update(Preview.ChildStatus("Allowed"));
            return f;
        });
        // asks the "service" every 2 seconds, like the real window
        using (var poll = new System.Windows.Forms.Timer { Interval = 2000 })
        {
            poll.Tick += (_, _) => status.Update(Preview.ChildStatus("Allowed"));
            poll.Start();
            Resize(s, "statusForm", status);
            Idle(s, "childWindow");
        }
        status.Dispose();

        var note = Open(s, "warningToast", () => WarningToast.TimeLeft(5));
        Pump(300);
        note.Close(); note.Dispose();

        var sw = Stopwatch.StartNew();
        var notice = new BlockScreen(new ServiceLink(), () => { }, preview: true);
        notice.Show(Preview.ChildStatus("OutOfTime"));
        Application.DoEvents();
        s.Add("windows/notice/shownMs", sw.Elapsed.TotalMilliseconds);
        Idle(s, "notice");
        notice.Hide();
        Application.DoEvents();
    }

    // Twenty sizes, each drawn at once: ms per step.
    private static void Resize(Samples s, string key, Form f)
    {
        // from the smallest size the window allows up to the size it opens with (never larger than the screen allows)
        var from = f.Size;
        var low = f.MinimumSize.IsEmpty ? new Size(from.Width * 3 / 4, from.Height * 3 / 4) : f.MinimumSize;
        for (var i = 0; i < ResizeSteps; i++)
        {
            var sw = Stopwatch.StartNew();
            f.Size = new Size(low.Width + (from.Width - low.Width) * i / ResizeSteps, low.Height + (from.Height - low.Height) * i / ResizeSteps);
            f.Update();
            Application.DoEvents();
            s.Add($"resize/{key}/stepMs", sw.Elapsed.TotalMilliseconds);
        }
        f.Size = from;
        Application.DoEvents();
    }

    // ---------- the web windows ----------

    // Counts what the page itself starts: timer and frame callbacks ("__ggCalls").
    private const string CallCounter =
        "(()=>{let n=0;const wrap=f=>typeof f==='function'?function(...a){n++;return f.apply(this,a)}:f;"
        + "for(const k of['setTimeout','setInterval','requestAnimationFrame']){const o=window[k].bind(window);window[k]=(f,...a)=>o(wrap(f),...a)}"
        + "Object.defineProperty(window,'__ggCalls',{get:()=>n})})();";

    private static double PageCalls(WebWindow? web) =>
        web != null && double.TryParse(web.Eval("window.__ggCalls"), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0;

    // A value a script left in window.__gg as JSON text, waited for; null when it does not come.
    private static JsonNode? Result(WebWindow w, int ms = 8000)
    {
        string? text = null;
        WebWindow.Wait(() =>
        {
            try { text = JsonNode.Parse(w.Eval("window.__gg") ?? "null")?.GetValue<string>(); } catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
            return text != null;
        }, ms);
        try { return text == null ? null : JsonNode.Parse(text); } catch (JsonException) { return null; }
    }

    // Opens a web window and takes its times: shown, page loaded, first numbers on the page. A page that shows no
    // numbers (the phone app before it is paired) is taken without the last two.
    private static WebWindow OpenWeb(Samples s, string key, string page = "", Size? size = null, bool numbers = true)
    {
        var sw = Stopwatch.StartNew();
        var w = size is Size z
            ? new WebWindow("GuardianGate", page) { Quiet = true, FirstScript = CallCounter, MinimumSize = Size.Empty, ClientSize = z }
            : new WebWindow("GuardianGate", page) { Quiet = true, FirstScript = CallCounter };
        var navigated = 0.0;
        w.Loaded.Task.ContinueWith(_ => navigated = sw.Elapsed.TotalMilliseconds, TaskContinuationOptions.ExecuteSynchronously);
        w.Show();
        Application.DoEvents();
        s.Add($"windows/{key}/shownMs", sw.Elapsed.TotalMilliseconds);
        WebWindow.Wait(() => w.Loaded.Task.IsCompleted, 30000);
        if (!w.Loaded.Task.IsCompleted) { w.Dispose(); throw new InvalidOperationException("the page did not load"); }
        s.Add($"windows/{key}/navigatedMs", navigated);
        if (!numbers) return w;
        var marked = false;
        WebWindow.Wait(() => marked = w.Eval("performance.getEntriesByName('gg-first-state').length") is string n && n != "0" && n != "null", 20000);
        if (!marked) { w.Dispose(); throw new InvalidOperationException("the page showed no numbers"); }
        s.Add($"windows/{key}/firstStateMs", sw.Elapsed.TotalMilliseconds);
        // the page's own clock: from the start of the navigation to the first numbers
        if (double.TryParse(w.Eval("performance.getEntriesByName('gg-first-state')[0].startTime"), NumberStyles.Float, CultureInfo.InvariantCulture, out var inPage))
            s.Add($"windows/{key}/pageFirstStateMs", inPage);
        return w;
    }

    // A click on the menu entry: ms until two frames later, and until no entrance is still running.
    private static JsonNode? Tab(WebWindow w, int index)
    {
        w.Eval("(()=>{window.__gg=null;const b=document.querySelectorAll('.ph-tabs button')[" + index + "];if(!b){window.__gg='{}';return}"
            + "const t0=performance.now();b.click();requestAnimationFrame(()=>requestAnimationFrame(()=>{const tab=performance.now()-t0;let n=0;"
            + "const settle=()=>{const run=document.getAnimations().filter(a=>a.playState==='running');"
            + "const once=run.filter(a=>a.effect?.getComputedTiming?.().iterations!==Infinity);"
            + "if(once.length===0||++n>900)window.__gg=JSON.stringify({tabMs:tab,settledMs:performance.now()-t0,loops:run.length-once.length});"
            + "else requestAnimationFrame(settle)};settle()}))})()");
        return Result(w);
    }

    private static void Tabs(Samples s, WebWindow w, string layout, string[] tabs)
    {
        // every page is opened from another one; the first page last
        foreach (var i in Enumerable.Range(1, tabs.Length - 1).Append(0))
        {
            if (Tab(w, i) is not JsonObject r || r["tabMs"] == null) throw new InvalidOperationException($"the page {tabs[i]} did not answer");
            s.Add($"screens/{layout}/{tabs[i]}/tabMs", r["tabMs"]!.GetValue<double>());
            s.Add($"screens/{layout}/{tabs[i]}/settledMs", r["settledMs"]!.GetValue<double>());
            s.Add($"screens/{layout}/{tabs[i]}/loopingAnimations", r["loops"]!.GetValue<double>());
            Pump(150);
        }
    }

    private static void Web(Samples s, bool first)
    {
        if (!WebUi.Available) throw new InvalidOperationException("WebView2 or the page files are missing");
        if (first)
        {
            var cold = OpenWeb(s, "webFirst");
            cold.Close(); cold.Dispose();
            Application.DoEvents();
        }
        var w = OpenWeb(s, "webSecond");
        try
        {
            Pump(1200);
            Tabs(s, w, "pc", PcTabs);
            Idle(s, "webSettings", w);
            // The Phones page while it is open, first while its sphere moves and then after it stood still; then as someone who asked for less motion sees it. The
            // page reads that wish when it is opened, so it is left and opened again. The first page comes last, so
            // what follows is measured on the same page as before.
            var phones = Array.IndexOf(PcTabs, "phones");
            Tab(w, phones);
            Idle(s, "webPhones", w);
            // The sphere moves for about 13 s after the page is shown (two messages), then stands still: the next
            // 20 s are what an open Phones page costs from then on.
            Idle(s, "webPhonesLater", w);
            w.DevTools("Emulation.setEmulatedMedia", StillMedia);
            Tab(w, 0);
            Tab(w, phones);
            Idle(s, "webPhonesStill", w);
            w.DevTools("Emulation.setEmulatedMedia", "{\"features\":[]}");
            Tab(w, 0);
            Pump(400);
            // The same window minimised. A quiet window is never really minimised (it would show on the desktop), so
            // it is told what a minimised window tells itself (WebWindow.SeeView): the view is hidden. pageHidden
            // and pageSeenAgain are 1 when the page then knew it; its calls a minute should be none.
            w.SeeView(false);
            Pump(400);
            s.Add("idle/webSettingsMinimised/pageHidden", w.Eval("document.hidden") == "true" ? 1 : 0);
            Idle(s, "webSettingsMinimised", w);
            var asked = w.Asked;
            w.SeeView(true);
            Pump(400);
            s.Add("idle/webSettingsMinimised/pageSeenAgain", w.Eval("document.hidden") == "false" ? 1 : 0);
            s.Add("idle/webSettingsMinimised/asksWhenSeenAgain", w.Asked - asked);
            // twenty widths from 720 to 1400: ms from the page's resize event until two frames later
            w.Eval("window.__r=[];addEventListener('resize',()=>{const t0=performance.now();requestAnimationFrame(()=>requestAnimationFrame(()=>__r.push(performance.now()-t0)))})");
            for (var i = 0; i < ResizeSteps; i++)
            {
                w.ClientSize = new Size(720 + i * (1400 - 720) / (ResizeSteps - 1), 760);
                Pump(140);
            }
            Pump(300);
            try
            {
                foreach (var ms in JsonNode.Parse(JsonNode.Parse(w.Eval("JSON.stringify(window.__r)") ?? "\"[]\"")!.GetValue<string>())!.AsArray())
                    s.Add("resize/web/stepMs", ms!.GetValue<double>());
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
        }
        finally { w.Close(); w.Dispose(); Application.DoEvents(); }
    }

    private static void Phone(Samples s)
    {
        var w = OpenWeb(s, "webPhone", "#phone", new Size(390, 844));
        try
        {
            Pump(1200);
            Tabs(s, w, "phone", PhoneTabs);
        }
        finally { w.Close(); w.Dispose(); Application.DoEvents(); }
        // the phone app before it is paired, while it is open
        var pair = OpenWeb(s, "webPhonePair", "#phone-pair", new Size(390, 844), numbers: false);
        try
        {
            Pump(1200);
            Idle(s, "phonePair", pair);
            Idle(s, "phonePairLater", pair); // after the sphere has stood still
        }
        finally { pair.Close(); pair.Dispose(); Application.DoEvents(); }
    }

    // The browser told that its user asked for less motion (the developer protocol's emulation; the PC's own
    // setting is not touched).
    internal const string StillMedia = "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"reduce\"}]}";

    // How each page fits each size. The size is set through the browser's developer protocol, so the real
    // window (and the screen of this PC) does not matter.
    private static void Sizes(Samples s)
    {
        const string measure =
            "(()=>{const phone=PHONE,vw=innerWidth;const els=[...document.querySelectorAll('body *')].filter(e=>{const r=e.getBoundingClientRect();"
            + "if(r.width===0||r.height===0)return false;const c=getComputedStyle(e);return c.visibility!=='hidden'&&c.display!=='none'});"
            + "const past=els.filter(e=>e.getBoundingClientRect().right>vw+0.5).length;let font=Infinity;"
            + "for(const e of els)if([...e.childNodes].some(n=>n.nodeType===3&&n.textContent.trim())){const f=parseFloat(getComputedStyle(e).fontSize);if(f<font)font=f}"
            + "const small=phone?els.filter(e=>e.matches('button,a.btn,[role=button],select,input')&&e.getBoundingClientRect().height<44).length:null;"
            + "const sc=document.querySelector('.ph-body');const over=Math.max(document.documentElement.scrollWidth-vw,sc?sc.scrollWidth-sc.clientWidth:0,0);"
            + "const t=[];for(let i=0;i<5;i++){document.body.style.display='none';void document.body.offsetHeight;document.body.style.display='';"
            + "const t0=performance.now();void document.body.offsetHeight;t.push(performance.now()-t0)}t.sort((a,b)=>a-b);"
            + "return JSON.stringify({width:vw,height:innerHeight,overflowPx:over,pastRightEdge:past,minFontPx:font===Infinity?null:font,smallButtons:small,layoutMs:Math.round(t[2]*100)/100})})()";
        void Layout(string layout, string page, Size window, Size[] sizes, string[] tabs)
        {
            var quiet = new Samples(); // the window's own start times are not part of this section
            var w = OpenWeb(quiet, layout, page, window);
            try
            {
                Pump(1000);
                foreach (var size in sizes)
                {
                    w.DevTools("Emulation.setDeviceMetricsOverride", $"{{\"width\":{size.Width},\"height\":{size.Height},\"deviceScaleFactor\":0,\"mobile\":false}}");
                    Pump(300);
                    for (var i = 0; i < tabs.Length; i++)
                    {
                        Tab(w, i);
                        var text = w.Eval(measure.Replace("PHONE", layout == "phone" ? "true" : "false"));
                        JsonNode? r = null;
                        try { r = text == null ? null : JsonNode.Parse(JsonNode.Parse(text)!.GetValue<string>()); } catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
                        if (r is not JsonObject o) throw new InvalidOperationException($"{layout} {size.Width}x{size.Height} {tabs[i]}: the page did not answer");
                        if (o["width"]?.GetValue<double>() != size.Width) throw new InvalidOperationException($"{layout}: the page is {o["width"]} wide, not {size.Width}");
                        o.Remove("width"); o.Remove("height");
                        if (layout != "phone") o.Remove("smallButtons");
                        s.Fact($"sizes/{layout}/{size.Width}x{size.Height}/{tabs[i]}", o);
                    }
                }
                w.DevTools("Emulation.clearDeviceMetricsOverride", "{}");
            }
            finally { w.Close(); w.Dispose(); Application.DoEvents(); }
        }
        if (!WebUi.Available) throw new InvalidOperationException("WebView2 or the page files are missing");
        Layout("phone", "#phone", new Size(390, 844), PhoneSizes, PhoneTabs);
        Layout("pc", "", new Size(1080, 760), PcSizes, PcTabs);
    }
}
