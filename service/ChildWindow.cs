using System.Drawing;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The small GuardianGate program in the child's session: time left in the tray, warnings before the end,
// and the full-screen "time is up" screen where a parent can unlock or give more time with their password.
// It only shows what the service tells it; the service makes every decision and checks every password.
public static class ChildWindow
{
    public static int Run()
    {
        using var single = new Mutex(true, @"Local\GuardianGate.ChildWindow", out var first);
        if (!first) return 0; // already running in this session
        var ui = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ChildApp());
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        return 0;
    }
}

internal static class Txt
{
    private static readonly bool German = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
    public static string S(string en, string de) => German ? de : en;
    public static string Minutes(int m) => m >= 60 ? (m % 60 == 0 ? $"{m / 60} h" : $"{m / 60} h {m % 60} min") : $"{m} min";
    public static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";
}

internal static class Look
{
    // The phone app's dark theme, so every GuardianGate screen looks like one product.
    public static readonly Color Back = Color.FromArgb(16, 24, 21);
    public static readonly Color Panel = Color.FromArgb(28, 38, 34);
    public static readonly Color Text = Color.FromArgb(237, 233, 224);
    public static readonly Color Muted = Color.FromArgb(169, 179, 170);
    public static readonly Color Accent = Color.FromArgb(232, 131, 58);
    public static readonly Color Error = Color.FromArgb(224, 122, 112);
    public static Font Font(float size, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);

    public static Label Label(string text, float size, Color color, FontStyle style = FontStyle.Regular) => new()
    {
        Text = text, AutoSize = true, ForeColor = color, Font = Font(size, style), MaximumSize = new Size(900, 0),
        Margin = new Padding(0, 0, 0, 12), TextAlign = ContentAlignment.MiddleCenter,
    };

    public static Button Button(string text, bool primary = false)
    {
        var b = new RoundButton
        {
            Text = text, AutoSize = true, Font = Font(13), Padding = new Padding(20, 8, 20, 8), Filled = primary, Radius = 12,
            ForeColor = primary ? Color.White : Text, BackColor = primary ? Accent : Panel, Margin = new Padding(6), MinimumSize = new Size(0, 46),
        };
        b.FlatAppearance.BorderColor = primary ? Accent : Color.FromArgb(60, 76, 69);
        return b;
    }
}

// One connection to the service. Refuses to talk to a pipe that is not served by a Windows service.
internal sealed class ServiceLink : IDisposable
{
    private NamedPipeClientStream? _pipe;
    private readonly SemaphoreSlim _one = new(1, 1);

    public async Task<JsonObject?> Send(JsonObject message)
    {
        if (Preview.On) return Preview.FakeService(message);
        await _one.WaitAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        try
        {
            if (_pipe == null || !_pipe.IsConnected)
            {
                Drop();
                var p = new NamedPipeClientStream(".", ChildPipe.Name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
                await p.ConnectAsync(1500, timeout.Token);
                if (!ChildPipe.ServerIsService(p)) { p.Dispose(); return null; }
                _pipe = p;
            }
            await ChildPipe.WriteLineAsync(_pipe, message.ToJsonString(), timeout.Token);
            var line = await ChildPipe.ReadLineAsync(_pipe, timeout.Token);
            if (line == null) { Drop(); return null; }
            return JsonNode.Parse(line) as JsonObject;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or JsonException
                                       or InvalidDataException or ObjectDisposedException or UnauthorizedAccessException)
        {
            Drop();
            return null;
        }
        finally { _one.Release(); }
    }

    private void Drop() { _pipe?.Dispose(); _pipe = null; }
    public void Dispose() => Drop();
}

internal sealed class ChildApp : ApplicationContext
{
    private static readonly int[] WarnAt = { 10, 5, 1 };
    private readonly ServiceLink _service = new();
    private readonly NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 2000 };
    private readonly BlockScreen _block;
    private StatusForm? _statusForm;
    private JsonObject? _last;
    private int _warned = int.MaxValue;
    private bool _busy;
    private DateTime _lastAnswer = DateTime.Now;

    public ChildApp()
    {
        _block = new BlockScreen(_service, () => Refresh());
        _tray = new NotifyIcon { Icon = SystemIcons.Shield, Text = "GuardianGate", Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowStatus(); };
        _tray.ContextMenuStrip = new ContextMenuStrip();
        _tray.ContextMenuStrip.Items.Add(Txt.S("Time left", "Restzeit"), null, (_, _) => ShowStatus());
        _poll.Tick += (_, _) => Refresh();
        _poll.Start(); // first status after 2 seconds, once the message loop runs
    }

    private async void Refresh()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var reply = await _service.Send(new JsonObject
            {
                ["type"] = "status", ["overlay"] = _block.Visible, ["inFront"] = _block.InFront(),
                ["app"] = _block.Visible ? null : ForegroundApp.Name(),
            });
            if (reply == null || reply["type"]?.GetValue<string>() != "status")
            {
                // The service is gone (uninstalled or stopped for an update). Leave after a minute of silence.
                if (DateTime.Now - _lastAnswer > TimeSpan.FromMinutes(1)) Quit();
                return;
            }
            _lastAnswer = DateTime.Now;
            if (reply["linked"]?.GetValue<bool>() != true) { Quit(); return; }
            _last = reply;
            Show(reply);
        }
        finally { _busy = false; }
    }

    private void Show(JsonObject s)
    {
        var verdict = s["verdict"]?.GetValue<string>() ?? "Allowed";
        var left = s["minutesLeft"]?.GetValue<int>() ?? 0;
        var tip = verdict == "Allowed" ? Txt.S($"GuardianGate: {Txt.Minutes(left)} left", $"GuardianGate: noch {Txt.Minutes(left)}") : "GuardianGate";
        _tray.Text = tip.Length > 63 ? tip[..63] : tip;
        _statusForm?.Update(s);

        if (verdict == "Allowed")
        {
            _block.Hide();
            if (left > WarnAt[0]) _warned = int.MaxValue;
            foreach (var at in WarnAt)
            {
                if (left <= at && _warned > at && left > 0)
                {
                    _warned = at;
                    new WarningToast(Txt.S($"{Txt.Minutes(left)} left. Save your work now.", $"Noch {Txt.Minutes(left)}. Speichere jetzt deine Sachen.")).Show();
                    break;
                }
            }
            return;
        }
        _block.Show(s);
    }

    private void ShowStatus()
    {
        if (_statusForm == null || _statusForm.IsDisposed)
        {
            _statusForm = new StatusForm(_service, () => Refresh());
            if (_last != null) _statusForm.Update(_last);
        }
        _statusForm.Show();
        _statusForm.Activate();
    }

    private void Quit()
    {
        _poll.Stop();
        _tray.Visible = false;
        _block.Hide();
        _service.Dispose();
        ExitThread();
    }
}

// Sign-in for a parent, then the choices. Used on the "time is up" screen and in the small status window.
internal sealed class ParentPanel : FlowLayoutPanel
{
    private readonly ServiceLink _service;
    private readonly Action _changed;
    // Dark fields to match the screen (white boxes looked out of place on it).
    private readonly ComboBox _who = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = Look.Font(13), Width = 340, FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(40, 52, 47), ForeColor = Look.Text, Margin = new Padding(0, 0, 0, 14) };
    private readonly TextBox _password = new() { UseSystemPasswordChar = true, Font = Look.Font(13), Width = 340, BorderStyle = BorderStyle.FixedSingle,
        BackColor = Color.FromArgb(40, 52, 47), ForeColor = Look.Text, Margin = new Padding(0, 0, 0, 8) };
    private readonly Label _message = Look.Label("", 11, Look.Error);
    private readonly FlowLayoutPanel _login = Column();
    private readonly FlowLayoutPanel _choices = Column();
    private readonly FlowLayoutPanel _choiceButtons = new() { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, MaximumSize = new Size(700, 0) };
    private string? _token;
    private DateTime _tokenUntil;
    public event Action? Closed;

    private static FlowLayoutPanel Column() => new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Anchor = AnchorStyles.None };

    public ParentPanel(ServiceLink service, Action changed)
    {
        _service = service; _changed = changed;
        AutoSize = true; FlowDirection = FlowDirection.TopDown; WrapContents = false; BackColor = Look.Panel; Padding = new Padding(28, 24, 28, 20);
        Margin = new Padding(0, 8, 0, 0);
        // Rounded corners like the app's cards.
        Resize += (_, _) => { using var path = Anim.Rounded(new RectangleF(0, 0, Width, Height), 16); Region = new Region(path); };
        // Windows draws a dropdown's selection white; draw it in the screen's colours instead.
        _who.DrawMode = DrawMode.OwnerDrawFixed;
        _who.ItemHeight = 26;
        _who.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using var bg = new SolidBrush(selected ? Look.Accent : _who.BackColor);
            e.Graphics.FillRectangle(bg, e.Bounds);
            TextRenderer.DrawText(e.Graphics, _who.Items[e.Index]?.ToString(), _who.Font, new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                selected ? Color.White : Look.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        };

        var ok = Look.Button(Txt.S("Continue", "Weiter"), primary: true);
        var cancel = Look.Button(Txt.S("Cancel", "Abbrechen"));
        ok.Click += async (_, _) => await SignIn();
        cancel.Click += (_, _) => Close();
        _password.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SignIn(); } };
        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 6, 0, 0), BackColor = Color.Transparent };
        ok.Margin = new Padding(0, 0, 10, 0); cancel.Margin = Padding.Empty;
        buttons.Controls.AddRange(new Control[] { ok, cancel });
        _login.Controls.AddRange(new Control[]
        {
            Look.Label(Txt.S("Parent account", "Eltern-Konto"), 11, Look.Muted), _who,
            Look.Label(Txt.S("Password", "Passwort"), 11, Look.Muted), _password, _message, buttons,
        });

        var done = Look.Button(Txt.S("Close", "Schließen"));
        done.Click += (_, _) => Close();
        _choices.Controls.AddRange(new Control[] { Look.Label(Txt.S("What should happen?", "Was soll passieren?"), 14, Look.Text, FontStyle.Bold), _choiceButtons, done });
        Controls.Add(_login);
    }

    public bool SignedIn => _token != null && DateTime.Now < _tokenUntil;

    public void Prepare(JsonObject status)
    {
        var parents = (status["parents"] as JsonArray)?.Select(p => p?.GetValue<string>() ?? "").Where(p => p != "").ToList() ?? new();
        if (!parents.SequenceEqual(_who.Items.Cast<string>()))
        {
            _who.Items.Clear();
            _who.Items.AddRange(parents.Cast<object>().ToArray());
            if (_who.Items.Count > 0) _who.SelectedIndex = 0;
        }
        if (SignedIn) ShowChoices(status);
        else if (Controls.Contains(_choices)) Reset(); // the parent sign-in ran out
    }

    public void Reset()
    {
        _password.Text = ""; _message.Text = ""; _token = null;
        Controls.Clear(); Controls.Add(_login);
    }

    public void FocusPassword() => _password.Focus();

    private void Close() { Reset(); Closed?.Invoke(); }

    private async Task SignIn()
    {
        if (_who.SelectedItem is not string user || _password.Text.Length == 0) return;
        _message.Text = "";
        var reply = await _service.Send(new JsonObject { ["type"] = "parent-login", ["user"] = user, ["password"] = _password.Text });
        _password.Text = "";
        if (reply == null) { _message.Text = Txt.S("GuardianGate is not answering. Try again.", "GuardianGate antwortet nicht. Bitte nochmal."); return; }
        if (reply["ok"]?.GetValue<bool>() == true)
        {
            _token = reply["token"]!.GetValue<string>();
            _tokenUntil = DateTime.Now + ChildRequests.TokenLife - TimeSpan.FromSeconds(10);
            _changed(); // the next status shows the choices
            return;
        }
        _message.Text = reply["error"]?.GetValue<string>() == "wait"
            ? Txt.S($"Too many wrong tries. Try again in {Txt.Clock(reply["waitSeconds"]?.GetValue<int>() ?? 60)}.",
                    $"Zu viele falsche Versuche. Nochmal in {Txt.Clock(reply["waitSeconds"]?.GetValue<int>() ?? 60)}.")
            : Txt.S("Wrong password, or not a parent account.", "Falsches Passwort oder kein Eltern-Konto.");
        FocusPassword();
    }

    private string _shownFor = "";

    private void ShowChoices(JsonObject status)
    {
        var verdict = status["verdict"]?.GetValue<string>() ?? "Allowed";
        var bedtimeLater = status["bedtimeAt"] != null;
        var key = verdict + bedtimeLater;
        if (Controls.Contains(_choices) && key == _shownFor) return;
        _shownFor = key;

        var options = new List<(string Label, string Action, int Minutes)>();
        if (verdict == "Locked") options.Add((Txt.S("Unlock", "Entsperren"), "unlock", 0));
        if (verdict is "OutOfTime" or "Allowed")
            foreach (var m in new[] { 15, 30, 60 }) options.Add(($"+{m} min", "extra", m));
        if (verdict == "Bedtime" || (verdict == "Allowed" && bedtimeLater))
            options.Add((Txt.S("No bedtime tonight", "Heute keine Schlafenszeit"), "skip-bedtime", 0));

        _choiceButtons.Controls.Clear();
        foreach (var (label, action, minutes) in options)
        {
            var b = Look.Button(label, primary: true);
            b.Click += async (_, _) => await Do(action, minutes);
            _choiceButtons.Controls.Add(b);
        }
        Controls.Clear(); Controls.Add(_choices);
    }

    private async Task Do(string action, int minutes)
    {
        if (!SignedIn) { Reset(); return; }
        var reply = await _service.Send(new JsonObject { ["type"] = "parent-action", ["token"] = _token, ["action"] = action, ["minutes"] = minutes });
        if (reply?["ok"]?.GetValue<bool>() == true) { _tokenUntil = DateTime.Now + ChildRequests.TokenLife - TimeSpan.FromSeconds(10); _shownFor = ""; }
        else Reset();
        _changed();
    }
}

// Full screen on every monitor while the PC is blocked. The primary screen has the message and the parent sign-in.
internal sealed class BlockScreen
{
    private readonly ServiceLink _service;
    private readonly Action _changed;
    private readonly List<Form> _forms = new();
    private readonly System.Windows.Forms.Timer _keepFront = new() { Interval = 500 };
    private Label? _title, _info, _countdown;
    private Button? _parentButton;
    private ParentPanel? _parent;
    private bool _closing;
    private readonly bool _preview;

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr unused);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint attachTo, bool on);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    private const int GwlExStyle = -20, WsExTopmost = 0x8;

    // Windows does not let a program in the background take the keyboard. Joining the input of the window
    // that has it is the usual way for a full-screen notice like this one to come to the front.
    private static void ForceFront(Form form)
    {
        var fg = GetForegroundWindow();
        var fgThread = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, IntPtr.Zero);
        var me = GetCurrentThreadId();
        var joined = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
        try
        {
            form.TopMost = true;
            BringWindowToTop(form.Handle);
            SetForegroundWindow(form.Handle);
            form.Activate();
        }
        finally { if (joined) AttachThreadInput(me, fgThread, false); }
    }

    public BlockScreen(ServiceLink service, Action changed, bool preview = false)
    {
        _service = service; _changed = changed; _preview = preview;
        _keepFront.Tick += (_, _) =>
        {
            if (!Visible || InFront()) return;
            ForceFront(_forms[0]);
        };
    }

    public bool Visible => _forms.Count > 0;

    // True when nothing can be used past the blocking screen: either it has the keyboard, or the window that does
    // is a normal one lying underneath it. Another always-on-top window (a full-screen game, the Start menu) is not.
    public bool InFront()
    {
        if (!Visible) return false;
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == Environment.ProcessId) return true;
        return (GetWindowLong(hwnd, GwlExStyle) & WsExTopmost) == 0;
    }

    public void Show(JsonObject s)
    {
        if (!Visible) Build();
        var verdict = s["verdict"]?.GetValue<string>();
        var name = s["name"]?.GetValue<string>() ?? "";
        (string title, string info) = verdict switch
        {
            "Bedtime" => (Txt.S("It is bedtime", "Es ist Schlafenszeit"),
                          s["freeAt"]?.GetValue<string>() is string f ? Txt.S($"Good night, {name}. The PC is free again at {f}.", $"Gute Nacht, {name}. Der PC ist ab {f} wieder frei.") : ""),
            "Locked" => (Txt.S("A parent locked this PC", "Ein Elternteil hat den PC gesperrt"), Txt.S("Ask your parents.", "Frag deine Eltern.")),
            _ => (Txt.S("Your time is up for today", "Deine Zeit für heute ist um"),
                  Txt.S($"Well done, {name}. Save your things, see you tomorrow.", $"Gut gemacht, {name}. Speichere deine Sachen, bis morgen.")),
        };
        _title!.Text = title;
        _info!.Text = info;
        var seconds = s["secondsUntilSignOut"]?.GetValue<int>();
        _countdown!.Text = seconds is int sec
            ? Txt.S($"This PC signs out in {Txt.Clock(sec)} unless a parent unlocks it.", $"Der PC meldet sich in {Txt.Clock(sec)} ab, wenn kein Elternteil entsperrt.")
            : "";
        _parent!.Prepare(s);
    }

    private void Build()
    {
        _closing = false;
        var screens = Screen.AllScreens.OrderByDescending(x => x.Primary).ToList();
        foreach (var screen in screens)
        {
            var form = new Form
            {
                FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = screen.Bounds,
                TopMost = true, ShowInTaskbar = false, BackColor = Look.Back, ForeColor = Look.Text, KeyPreview = true, Text = "GuardianGate",
            };
            form.FormClosing += (_, e) => { if (!_closing && !_preview) e.Cancel = true; }; // Alt+F4 does nothing (except in the preview)
            if (_preview) form.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Hide(); };
            _forms.Add(form);
        }

        var main = _forms[0];
        var center = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, BackColor = Look.Back };
        var column = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Anchor = AnchorStyles.None };
        _title = Look.Label("", 34, Look.Text, FontStyle.Bold);
        _info = Look.Label("", 16, Look.Muted);
        _countdown = Look.Label("", 12, Look.Muted);
        _parentButton = Look.Button(Txt.S("Parent: unlock or more time", "Eltern: entsperren oder mehr Zeit"), primary: true);
        _parent = new ParentPanel(_service, _changed) { Visible = false };
        _parentButton.Click += (_, _) => { _parent.Visible = true; _parentButton.Visible = false; _parent.FocusPassword(); };
        _parent.Closed += () => { _parent.Visible = false; _parentButton.Visible = true; };
        _parentButton.Margin = new Padding(0, 12, 0, 0);
        column.Controls.AddRange(new Control[] { _title, _info, _countdown, _parentButton, _parent });
        if (_preview)
        {
            var close = Look.Button(Txt.S("Close preview (Esc)", "Vorschau schließen (Esc)"));
            close.Click += (_, _) => Hide();
            close.Margin = new Padding(0, 28, 0, 0);
            column.Controls.Add(close);
        }
        // Everything centred under the title.
        foreach (Control c in column.Controls) c.Anchor = AnchorStyles.Top;
        center.Controls.Add(column, 0, 0);
        main.Controls.Add(center);

        foreach (var other in _forms.Skip(1))
            other.Controls.Add(new Label { Text = "GuardianGate", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Look.Muted, Font = Look.Font(20) });

        foreach (var f in _forms.Skip(1)) f.Show();
        main.Show();
        ForceFront(main);
        if (!_preview) _keepFront.Start();
    }

    public void Hide()
    {
        if (!Visible) return;
        _keepFront.Stop();
        _closing = true;
        foreach (var f in _forms) { f.Close(); f.Dispose(); }
        _forms.Clear();
        _parent = null;
    }
}

// The small window from the tray icon: time left today and a way for a parent to give more.
internal sealed class StatusForm : Form
{
    private readonly Label _hello = Look.Label("", 16, Look.Text, FontStyle.Bold);
    private readonly Label _left = Look.Label("", 13, Look.Text);
    private readonly Label _bed = Look.Label("", 11, Look.Muted);
    private readonly ParentPanel _parent;
    private readonly Button _ask;

    public StatusForm(ServiceLink service, Action changed)
    {
        Text = "GuardianGate"; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Look.Back; ForeColor = Look.Text; Padding = new Padding(24); TopMost = true;
        _parent = new ParentPanel(service, changed) { Visible = false };
        _ask = Look.Button(Txt.S("Parent: more time", "Eltern: mehr Zeit"));
        _ask.Click += (_, _) => { _parent.Visible = true; _ask.Visible = false; _parent.FocusPassword(); };
        _parent.Closed += () => { _parent.Visible = false; _ask.Visible = true; };
        var column = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill };
        column.Controls.AddRange(new Control[]
        {
            _hello, _left, _bed,
            Look.Label(Txt.S("Your parents set these rules. They can see your time and which apps you used, not your screen.",
                             "Deine Eltern haben diese Regeln eingestellt. Sie sehen deine Zeit und welche Apps du genutzt hast, nicht deinen Bildschirm."), 10, Look.Muted),
            _ask, _parent,
        });
        Controls.Add(column);
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; _parent.Reset(); Hide(); } };
    }

    public void Update(JsonObject s)
    {
        var name = s["name"]?.GetValue<string>() ?? "";
        _hello.Text = Txt.S($"Hi {name}", $"Hallo {name}");
        var left = s["minutesLeft"]?.GetValue<int>() ?? 0;
        var used = s["usedMinutes"]?.GetValue<int>() ?? 0;
        _left.Text = Txt.S($"{Txt.Minutes(left)} left today ({Txt.Minutes(used)} used)", $"Heute noch {Txt.Minutes(left)} ({Txt.Minutes(used)} genutzt)");
        _bed.Text = s["bedtimeAt"]?.GetValue<string>() is string b ? Txt.S($"Bedtime at {b}", $"Schlafenszeit um {b}") : "";
        _parent.Prepare(s);
    }
}

// The name of the app in front ("Minecraft", "Microsoft Edge"), for the time-per-app report. Only the name:
// never the window title, so no page names, chat names or documents.
internal static class ForegroundApp
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    private static readonly Dictionary<uint, string> Names = new();

    public static string? Name()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == Environment.ProcessId) return null;
        if (Names.TryGetValue(pid, out var known)) return known;
        string name;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            name = p.ProcessName;
            try
            {
                var description = p.MainModule?.FileVersionInfo.FileDescription;
                if (!string.IsNullOrWhiteSpace(description)) name = description.Trim();
            }
            catch (Exception) { } // some programs do not allow reading their file details
        }
        catch (Exception) { return null; } // it just closed
        if (Names.Count > 300) Names.Clear(); // process ids are reused; keep the list short
        Names[pid] = name;
        return name;
    }
}

// A small note in the corner that does not take the keyboard away from what the child is doing:
// a rounded dark card with an orange accent, the title in bold and the message under it. It slides in.
internal sealed class WarningToast : Form
{
    private readonly string _message;
    protected override bool ShowWithoutActivation => true;

    // Always on top without taking the keyboard (setting TopMost would activate the window).
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00000008 /* topmost */ | 0x08000000 /* no activate */ | 0x00000080 /* not in Alt+Tab */;
            return cp;
        }
    }

    public WarningToast(string message)
    {
        _message = message;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        BackColor = Look.Back; Size = new Size(380, 96); DoubleBuffered = true;
        using (var path = Anim.Rounded(new RectangleF(0, 0, Width, Height), 14)) Region = new Region(path);
        var close = new System.Windows.Forms.Timer { Interval = 10000 };
        close.Tick += (_, _) => { close.Stop(); Close(); };
        Shown += (_, _) =>
        {
            var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
            var x = area.Right - Width - 18;
            var y = area.Bottom - Height - 18;
            Location = new Point(x + 40, y);
            Anim.Run(this, 260, t => Location = new Point((int)(x + 40 * (1 - t)), y));
            close.Start();
        };
        Click += (_, _) => Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Look.Panel);
        using (var accent = new SolidBrush(Look.Accent)) g.FillRectangle(accent, 0, 0, 6, Height);
        using (var pen = new Pen(Color.FromArgb(60, 76, 69)))
        using (var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 14)) g.DrawPath(pen, path);
        // clock icon
        using (var ring = new Pen(Look.Accent, 2.2f))
        {
            g.DrawEllipse(ring, 22, 30, 30, 30);
            g.DrawLines(ring, new[] { new PointF(37, 37), new PointF(37, 45), new PointF(43, 49) });
        }
        using var title = new Font("Segoe UI", 11f, FontStyle.Bold);
        using var body = new Font("Segoe UI", 10.5f);
        TextRenderer.DrawText(g, "GuardianGate", title, new Rectangle(66, 18, Width - 84, 22), Look.Text, TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _message, body, new Rectangle(66, 42, Width - 84, 44), Look.Muted, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }
}