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

// The child's screens use the same design as everything else (design/style.css): paper, ink and forest green,
// with the deep green for the window bar and the lock screen.
internal static class Look
{
    public static readonly Color Back = Ui.Paper;
    public static readonly Color Panel = Ui.Paper2;
    public static readonly Color Text = Ui.Ink;
    public static readonly Color Muted = Ui.Soft;
    public static readonly Color Accent = Ui.Forest;
    public static readonly Color Error = Ui.Berry;
    public static readonly Color Deep = Ui.Deep;
    public static readonly Color OnDeep = Ui.Paper;
    public static readonly Color OnDeepSoft = Anim.Blend(Ui.Paper, Ui.Deep, 0.3f);
    public static readonly Color DeepButton = Anim.Blend(Ui.Deep, Ui.Paper, 0.14f);

    public static Font Font(float size, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);

    public static Label Label(string text, float size, Color color, FontStyle style = FontStyle.Regular, int width = 576) => new()
    {
        Text = text, AutoSize = true, ForeColor = color, Font = Font(size, style), MaximumSize = new Size(width, 0),
        Margin = new Padding(0, 0, 0, 10), BackColor = Color.Transparent,
    };

    public static Label Heading(string text, float size, Color? color = null, int width = 576) => new()
    {
        Text = text, AutoSize = true, ForeColor = color ?? Ui.Ink, Font = Ui.Display(size), MaximumSize = new Size(width, 0),
        Margin = new Padding(0, 0, 0, 8), BackColor = Color.Transparent,
    };

    // The design's .btn (forest green) and .btn.alt (beige).
    public static RoundButton Button(string text, bool primary = false)
    {
        var b = (RoundButton)Ui.Button(text, primary);
        b.Font = Font(10.5f, FontStyle.Bold);
        b.MinimumSize = new Size(0, 44);
        return b;
    }

    // A quiet text link, for "A parent is here".
    public static RoundButton Link(string text, Color color)
    {
        var b = new RoundButton
        {
            Text = text, AutoSize = true, Filled = true, Radius = 8, Font = Font(10f, FontStyle.Underline), ForeColor = color,
            Padding = new Padding(6, 4, 6, 4), MinimumSize = new Size(0, 44), Margin = new Padding(6, 0, 0, 0), UseVisualStyleBackColor = false,
        };
        b.ParentChanged += (_, _) => { if (b.Parent != null) b.BackColor = Anim.Behind(b); };
        return b;
    }

    public static FlowLayoutPanel Row(int bottom = 0) => new()
    {
        AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, BackColor = Color.Transparent,
        Margin = new Padding(0, 0, 0, bottom), Padding = Padding.Empty,
    };
}

// A block as in the design: no box, a firm ink line on top.
internal class Section : FlowLayoutPanel
{
    public bool Line { get; set; } = true;

    public Section(int width)
    {
        AutoSize = true; FlowDirection = FlowDirection.TopDown; WrapContents = false; DoubleBuffered = true;
        MinimumSize = new Size(width, 0); MaximumSize = new Size(width, 0);
        Padding = new Padding(0, 16, 0, 0); Margin = new Padding(0, 18, 0, 0); BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!Line) return;
        using var ink = new SolidBrush(Ui.Ink);
        e.Graphics.FillRectangle(ink, 0, 0, Width, 2);
    }
}

// A row of choices where one is picked (15 / 30 / 60 min): the picked one is green, the others beige.
internal sealed class Pills : FlowLayoutPanel
{
    private readonly List<(RoundButton Button, string Value)> _items = new();
    public string Value { get; private set; }

    public Pills(IEnumerable<(string Label, string Value)> items, string selected, int width = 576)
    {
        AutoSize = true; WrapContents = true; MaximumSize = new Size(width, 0); BackColor = Color.Transparent; Margin = new Padding(0, 0, 0, 10);
        Value = selected;
        foreach (var (label, value) in items)
        {
            var b = Look.Button(label);
            b.Margin = new Padding(0, 0, 8, 8);
            b.AccessibleRole = AccessibleRole.RadioButton;
            b.Click += (_, _) => { Value = value; Mark(); };
            _items.Add((b, value));
            Controls.Add(b);
        }
        Mark();
    }

    private void Mark()
    {
        foreach (var (b, v) in _items)
        {
            var on = v == Value;
            b.BackColor = on ? Ui.Forest : Ui.Paper2;
            b.ForeColor = on ? Ui.Paper : Ui.Ink;
            b.AccessibleDescription = on ? Txt.S("selected", "ausgewählt") : null;
            b.Invalidate();
        }
    }
}

// Time left as a bar (the design's .bar): green while there is time, orange in the last 10 minutes.
internal sealed class TimeBar : Control
{
    private float _part = -1;
    private bool _low;

    public TimeBar(int width)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(width, 10); Margin = new Padding(0, 12, 0, 8);
    }

    public void Set(int left, int limit)
    {
        var part = limit <= 0 ? 1f : Math.Clamp(left / (float)limit, 0f, 1f);
        _low = left <= 10;
        if (_part < 0) { _part = part; Invalidate(); return; }
        if (Math.Abs(part - _part) < 0.002f) { Invalidate(); return; }
        var from = _part;
        Anim.Run(this, 600, t => { _part = from + (part - from) * t; Invalidate(); });
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Anim.Behind(this));
        using (var track = Anim.Rounded(new RectangleF(0, 0, Width - 1, Height - 1), Height / 2f))
        using (var b = new SolidBrush(Ui.Paper2)) g.FillPath(b, track);
        var w = (Width - 1) * Math.Max(0, _part);
        if (w < Height) return;
        using var fill = Anim.Rounded(new RectangleF(0, 0, w, Height - 1), Height / 2f);
        using var brush = new SolidBrush(_low ? Ui.Tang : Ui.Forest);
        g.FillPath(brush, fill);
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
    private string? _askWas;

    public ChildApp()
    {
        _block = new BlockScreen(_service, () => Refresh());
        _tray = new NotifyIcon { Icon = SystemIcons.Shield, Text = "GuardianGate", Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowStatus(); };
        _tray.ContextMenuStrip = new ContextMenuStrip();
        _tray.ContextMenuStrip.Items.Add(Txt.S("Time left", "Restzeit"), null, (_, _) => ShowStatus());
        _tray.ContextMenuStrip.Items.Add(Txt.S("Ask for more time", "Mehr Zeit anfragen"), null, (_, _) => { ShowStatus(); _statusForm?.OpenAsk(); });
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
        TellAnswer(s);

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

    // When a parent answers "Ask for more time" from their phone, say so in the corner too.
    private void TellAnswer(JsonObject s)
    {
        var ask = s["ask"] as JsonObject;
        var now = ask?["status"]?.GetValue<string>();
        if (_askWas == "pending" && now == "approved")
            new WarningToast(Txt.S($"Yes! {ask!["given"]?.GetValue<int>() ?? 0} more minutes added.", $"Ja! {ask!["given"]?.GetValue<int>() ?? 0} Minuten mehr."), good: true).Show();
        else if (_askWas == "pending" && now == "denied")
            new WarningToast(Txt.S("Not this time. Let's talk about it.", "Diesmal nicht. Lass uns darüber reden.")).Show();
        _askWas = now;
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

// "Ask for more time": the form (how much, why, a note) and then the answer. The host shows the button that opens it.
internal sealed class AskArea : Section
{
    private readonly ServiceLink _service;
    private readonly Action _changed;
    private readonly int _width;
    private JsonObject? _ask;
    private bool _formOpen;
    private string _shown = "";
    public int AsksLeft { get; private set; }
    public bool CanAsk => _ask == null && AsksLeft > 0;
    public bool FormOpen => _formOpen;
    public bool HasContent => _shown != "";
    public event Action? Changed;

    public AskArea(ServiceLink service, Action changed, int width) : base(width)
    {
        _service = service; _changed = changed; _width = width;
        Visible = false;
    }

    public string LeftText => AsksLeft <= 0
        ? Txt.S("You have used all your requests for today.", "Du hast heute alle Anfragen verbraucht.")
        : AsksLeft == 1 ? Txt.S("You can ask 1 more time today.", "Du kannst heute noch 1 Mal fragen.")
        : Txt.S($"You can ask {AsksLeft} more times today.", $"Du kannst heute noch {AsksLeft} Mal fragen.");

    public void Update(JsonObject s)
    {
        _ask = s["ask"] as JsonObject;
        AsksLeft = s["asksLeft"]?.GetValue<int>() ?? 0;
        if (_ask != null) _formOpen = false;
        Render();
    }

    public void Open() { if (!CanAsk) return; _formOpen = true; Render(); }
    public void Close() { _formOpen = false; Render(); }

    private void Render()
    {
        var status = _ask?["status"]?.GetValue<string>();
        var key = _formOpen ? "form" : status == null ? "" : $"{status}|{_ask!["minutes"]}|{_ask["given"]}";
        if (key == _shown) return;
        _shown = key;
        foreach (var c in Controls.Cast<Control>().ToList()) c.Dispose();
        Controls.Clear();
        if (_formOpen) BuildForm();
        else if (status != null) BuildAnswer(status);
        Visible = key != "";
        Changed?.Invoke();
    }

    private void BuildForm()
    {
        var minutes = new Pills(new[] { 15, 30, 60 }.Select(m => (Txt.S($"{m} min", $"{m} Min"), m.ToString())), "30", _width);
        var reason = new Pills(new[]
        {
            (Txt.S("Homework", "Hausaufgaben"), "homework"), (Txt.S("Finishing my game", "Spiel beenden"), "game"),
            (Txt.S("Call with family", "Anruf mit der Familie"), "call"), (Txt.S("Something else", "Etwas anderes"), "other"),
        }, "homework", _width);
        var note = new Field(Math.Min(420, _width)) { Margin = new Padding(0, 0, 0, 14) };
        note.Box.MaxLength = 80;
        note.Box.PlaceholderText = Txt.S("Add a note (optional)", "Notiz hinzufügen (optional)");
        var message = Look.Label("", 10, Ui.Berry, width: _width);
        message.Visible = false;
        message.TextChanged += (_, _) => message.Visible = message.Text != "";
        var cancel = Look.Button(Txt.S("Cancel", "Abbrechen"));
        var send = Look.Button(Txt.S("Send to my parent", "An meine Eltern senden"), primary: true);
        cancel.Click += (_, _) => { _formOpen = false; Render(); };
        send.Click += async (_, _) =>
        {
            send.Enabled = false;
            var m = int.Parse(minutes.Value, CultureInfo.InvariantCulture);
            var reply = await _service.Send(new JsonObject { ["type"] = "ask", ["minutes"] = m, ["reason"] = reason.Value, ["note"] = note.Box.Text.Trim() });
            send.Enabled = true;
            if (reply?["type"]?.GetValue<string>() == "ok")
            {
                _ask = new JsonObject { ["minutes"] = m, ["status"] = "pending", ["given"] = 0 };
                AsksLeft = Math.Max(0, AsksLeft - 1);
                _formOpen = false;
                Render();
                _changed();
                return;
            }
            message.Text = reply?["error"]?.GetValue<string>() switch
            {
                "limit" => Txt.S("You have used all your requests for today.", "Du hast heute alle Anfragen verbraucht."),
                "pending" => Txt.S("You already asked. Wait for the answer.", "Du hast schon gefragt. Warte auf die Antwort."),
                null when reply == null => Txt.S("GuardianGate is not answering. Try again.", "GuardianGate antwortet nicht. Bitte nochmal."),
                _ => Txt.S("That did not work. Try again.", "Das hat nicht geklappt. Bitte nochmal."),
            };
        };
        var buttons = Look.Row();
        cancel.Margin = new Padding(0, 0, 10, 0); send.Margin = Padding.Empty;
        buttons.Controls.AddRange(new Control[] { cancel, send });
        Controls.AddRange(new Control[]
        {
            Look.Heading(Txt.S("How much more time?", "Wie viel mehr Zeit?"), 13f, width: _width), minutes,
            Look.Heading(Txt.S("Why?", "Warum?"), 13f, width: _width), reason,
            note, message, buttons,
        });
    }

    private void BuildAnswer(string status)
    {
        var asked = _ask?["minutes"]?.GetValue<int>() ?? 0;
        var given = _ask?["given"]?.GetValue<int>() ?? 0;
        var (title, sub, button, type) = status switch
        {
            "approved" => (Txt.S($"Yes! {given} more minutes added.", $"Ja! {given} Minuten mehr."), "", Txt.S("OK", "OK"), "ask-dismiss"),
            "denied" => (Txt.S("Not this time.", "Diesmal nicht."), Txt.S("Not now. Let's talk about it.", "Jetzt nicht. Lass uns darüber reden."), Txt.S("OK", "OK"), "ask-dismiss"),
            _ => (Txt.S("Waiting for your parent to answer.", "Warte auf die Antwort deiner Eltern."),
                  Txt.S($"You asked for {asked} more minutes.", $"Du hast {asked} Minuten mehr erbeten."), Txt.S("Take it back", "Zurückziehen"), "ask-withdraw"),
        };
        var tag = new Label
        {
            AutoSize = true, Font = Look.Font(9f, FontStyle.Bold), Padding = new Padding(9, 3, 9, 3), Margin = new Padding(0, 0, 0, 10),
            Text = status switch { "approved" => Txt.S("Approved", "Erlaubt"), "denied" => Txt.S("Not now", "Jetzt nicht"), _ => Txt.S("Sent", "Gesendet") },
            BackColor = status switch { "approved" => Ui.Moss, "denied" => Color.FromArgb(246, 226, 224), _ => Ui.TangSoft },
            ForeColor = status switch { "approved" => Ui.Deep, "denied" => Ui.Berry, _ => Color.FromArgb(128, 64, 18) },
        };
        var b = Look.Button(button);
        b.Click += async (_, _) =>
        {
            await _service.Send(new JsonObject { ["type"] = type });
            _ask = null;
            Render();
            _changed();
        };
        Controls.Add(tag);
        Controls.Add(Look.Heading(title, 14f, width: _width));
        if (sub != "") Controls.Add(Look.Label(sub, 10.5f, Ui.Soft, width: _width));
        Controls.Add(b);
    }
}

// Sign-in for a parent, then the choices. Used on the "time is up" screen and in the small window.
internal sealed class ParentPanel : Section
{
    private readonly ServiceLink _service;
    private readonly Action _changed;
    private readonly ChoiceBox _who = new(340) { Height = 38, Margin = new Padding(0, 0, 0, 12) };
    private readonly Field _password = new(340) { Margin = new Padding(0, 0, 0, 6) };
    private List<string> _parents = new();
    private readonly Label _message = Look.Label("", 10, Look.Error);
    private readonly FlowLayoutPanel _login = Column();
    private readonly FlowLayoutPanel _choices = Column();
    private readonly FlowLayoutPanel _choiceButtons = new() { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, MaximumSize = new Size(560, 0), BackColor = Color.Transparent };
    private string? _token;
    private DateTime _tokenUntil;
    public event Action? Closed;

    private static FlowLayoutPanel Column() => new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent };

    public ParentPanel(ServiceLink service, Action changed, int width = 576) : base(width)
    {
        _service = service; _changed = changed;
        _password.Box.UseSystemPasswordChar = true;
        _password.Height = 38;
        _who.Width = _password.Width = Math.Min(400, width - 16);
        _who.Margin = new Padding(0, 0, 0, 12);
        _message.Visible = false;
        _message.TextChanged += (_, _) => _message.Visible = _message.Text != "";

        var cancel = Look.Button(Txt.S("Cancel", "Abbrechen"));
        var ok = Look.Button(Txt.S("Continue", "Weiter"), primary: true);
        ok.Click += async (_, _) => await SignIn();
        cancel.Click += (_, _) => Close();
        _password.Box.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SignIn(); } };
        var buttons = Look.Row();
        buttons.Margin = new Padding(0, 4, 0, 0);
        cancel.Margin = new Padding(0, 0, 10, 0); ok.Margin = Padding.Empty;
        buttons.Controls.AddRange(new Control[] { cancel, ok });
        _login.Controls.AddRange(new Control[]
        {
            Look.Heading(Txt.S("A parent is here", "Ein Elternteil ist da"), 14f),
            Look.Label(Txt.S("Sign in with a parent account to unlock or give more time.", "Mit einem Eltern-Konto anmelden, um zu entsperren oder mehr Zeit zu geben."), 10f, Look.Muted),
            Look.Label(Txt.S("Parent account", "Eltern-Konto"), 9.5f, Look.Muted, FontStyle.Bold), _who,
            Look.Label(Txt.S("Password", "Passwort"), 9.5f, Look.Muted, FontStyle.Bold), _password, _message, buttons,
        });
        foreach (Control c in _login.Controls) if (c is Label l && l.Font.Bold) l.Margin = new Padding(0, 0, 0, 4);

        var done = Look.Button(Txt.S("Close", "Schließen"));
        done.Margin = new Padding(0, 6, 0, 0);
        _choices.Controls.AddRange(new Control[] { Look.Heading(Txt.S("What should happen?", "Was soll passieren?"), 14f), _choiceButtons, done });
        Controls.Add(_login);
    }

    public bool SignedIn => _token != null && DateTime.Now < _tokenUntil;

    public void Prepare(JsonObject status)
    {
        var parents = (status["parents"] as JsonArray)?.Select(p => p?.GetValue<string>() ?? "").Where(p => p != "").ToList() ?? new();
        if (!parents.SequenceEqual(_parents))
        {
            _parents = parents;
            _who.SetItems(parents.Select((p, i) => (p, i)));
            if (parents.Count > 0) _who.SelectedIndex = 0;
        }
        if (SignedIn) ShowChoices(status);
        else if (Controls.Contains(_choices)) Reset(); // the parent sign-in ran out
    }

    public void Reset()
    {
        _password.Box.Text = ""; _message.Text = ""; _token = null;
        Controls.Clear(); Controls.Add(_login);
    }

    public void FocusPassword() => _password.Box.Focus();

    private void Close() { Reset(); Closed?.Invoke(); }

    private async Task SignIn()
    {
        var user = _who.SelectedText;
        if (user.Length == 0 || _password.Box.Text.Length == 0) return;
        _message.Text = "";
        var reply = await _service.Send(new JsonObject { ["type"] = "parent-login", ["user"] = user, ["password"] = _password.Box.Text });
        _password.Box.Text = "";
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

        var options = new List<(string Label, string Action, int Minutes, bool Main)>();
        if (verdict == "Locked") options.Add((Txt.S("Unlock", "Entsperren"), "unlock", 0, true));
        if (verdict is "OutOfTime" or "Allowed")
            foreach (var m in new[] { 15, 30, 60 }) options.Add(($"+{m} min", "extra", m, false));
        if (verdict == "Bedtime" || (verdict == "Allowed" && bedtimeLater))
            options.Add((Txt.S("No bedtime tonight", "Heute keine Schlafenszeit"), "skip-bedtime", 0, verdict == "Bedtime"));

        _choiceButtons.Controls.Clear();
        foreach (var (label, action, minutes, main) in options)
        {
            var b = Look.Button(label, primary: main);
            b.Margin = new Padding(0, 0, 8, 8);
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

// Full screen on every monitor while the PC is blocked: the design's deep green lock screen. The primary screen
// has the message, "Ask for more time" (when the day's time ran out) and the parent sign-in on a paper card.
internal sealed class BlockScreen
{
    private readonly ServiceLink _service;
    private readonly Action _changed;
    private readonly List<Form> _forms = new();
    private readonly System.Windows.Forms.Timer _keepFront = new() { Interval = 500 };
    private Label? _title, _info, _countdown;
    private Button? _parentButton, _askButton;
    private Label? _asksLeft;
    private FlowLayoutPanel? _actions, _card;
    private ParentPanel? _parent;
    private AskArea? _ask;
    private string _verdict = "";
    private bool _parentOpen;
    private bool _closing;
    private readonly bool _preview;
    private const int CardWidth = 420;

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
        var verdict = s["verdict"]?.GetValue<string>() ?? "";
        var name = s["name"]?.GetValue<string>() ?? "";
        (string title, string info) = verdict switch
        {
            "Bedtime" => (Txt.S("It is bedtime", "Es ist Schlafenszeit"),
                          s["freeAt"]?.GetValue<string>() is string f ? Txt.S($"Good night, {name}. The PC is free again at {f}.", $"Gute Nacht, {name}. Der PC ist ab {f} wieder frei.") : Txt.S($"Good night, {name}.", $"Gute Nacht, {name}.")),
            "Locked" => (Txt.S("This PC is locked", "Dieser PC ist gesperrt"), Txt.S("A parent locked it. Ask your parents.", "Ein Elternteil hat ihn gesperrt. Frag deine Eltern.")),
            _ => (Txt.S("Your time is up for today", "Deine Zeit für heute ist um"),
                  Txt.S($"Well done, {name}. Save your things, see you tomorrow.", $"Gut gemacht, {name}. Speichere deine Sachen, bis morgen.")),
        };
        _title!.Text = title;
        _info!.Text = info;
        var seconds = s["secondsUntilSignOut"]?.GetValue<int>();
        _countdown!.Text = seconds is int sec
            ? Txt.S($"This PC signs out in {Txt.Clock(sec)} unless a parent unlocks it.", $"Der PC meldet sich in {Txt.Clock(sec)} ab, wenn kein Elternteil entsperrt.")
            : "";
        _verdict = verdict;
        _ask!.Update(s);
        _parent!.Prepare(s);
        Relayout();
    }

    // More time only helps when the day's time ran out (not at bedtime or when a parent locked the PC).
    private void Relayout()
    {
        if (_ask == null || _parent == null) return;
        var askHere = _verdict == "OutOfTime";
        if (!askHere && _ask.FormOpen) _ask.Close();
        // Flags, not Visible: a control inside a hidden panel always says it is hidden.
        var askShown = askHere && !_parentOpen && _ask.HasContent;
        var askButton = askHere && _ask.CanAsk && !askShown && !_parentOpen;
        _ask.Visible = askShown;
        _parent.Visible = _parentOpen;
        _askButton!.Visible = askButton;
        _asksLeft!.Text = askButton ? _ask.LeftText : "";
        _asksLeft.Visible = askButton;
        _parentButton!.Visible = !_parentOpen;
        _card!.Visible = askShown || _parentOpen;
        _actions!.Visible = askButton || !_parentOpen;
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
                TopMost = true, ShowInTaskbar = false, BackColor = Look.Deep, ForeColor = Look.OnDeep, KeyPreview = true, Text = "GuardianGate",
            };
            form.FormClosing += (_, e) => { if (!_closing && !_preview) e.Cancel = true; }; // Alt+F4 does nothing (except in the preview)
            if (_preview) form.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Hide(); };
            _forms.Add(form);
        }

        var main = _forms[0];
        var center = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, BackColor = Look.Deep };
        var column = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Anchor = AnchorStyles.None, BackColor = Look.Deep };
        var brand = Look.Label(Txt.S("GuardianGate  ·  Protected by your family", "GuardianGate  ·  Geschützt von deiner Familie"), 10f, Look.OnDeepSoft, width: 900);
        brand.Margin = new Padding(0, 0, 0, 22);
        _title = Look.Heading("", 34f, Look.OnDeep, 900);
        _info = Look.Label("", 15f, Look.OnDeepSoft, width: 900);
        _countdown = Look.Label("", 11f, Look.OnDeepSoft, width: 900);

        _askButton = Look.Button(Txt.S("Ask for more time", "Mehr Zeit anfragen"));
        _askButton.BackColor = Ui.Paper; _askButton.ForeColor = Ui.Ink;
        _parentButton = Look.Button(Txt.S("A parent is here", "Ein Elternteil ist da"));
        _parentButton.BackColor = Look.DeepButton; _parentButton.ForeColor = Look.OnDeep;
        _askButton.Margin = new Padding(0, 0, 10, 0); _parentButton.Margin = Padding.Empty;
        _actions = Look.Row();
        _actions.Margin = new Padding(0, 14, 0, 8);
        _actions.Controls.AddRange(new Control[] { _askButton, _parentButton });
        _asksLeft = Look.Label("", 10f, Look.OnDeepSoft, width: 900);

        _ask = new AskArea(_service, _changed, CardWidth) { Line = false, Margin = Padding.Empty, Padding = Padding.Empty };
        _parent = new ParentPanel(_service, _changed, CardWidth) { Visible = false, Line = false, Margin = Padding.Empty, Padding = Padding.Empty };
        _card = new FlowLayoutPanel
        {
            AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Ui.Paper,
            Padding = new Padding(32, 26, 32, 24), Margin = new Padding(0, 14, 0, 0), Visible = false,
        };
        _card.Resize += (_, _) => { using var path = Anim.Rounded(new RectangleF(0, 0, _card.Width, _card.Height), 14); _card.Region = new Region(path); };
        _card.Controls.AddRange(new Control[] { _ask, _parent });

        _askButton.Click += (_, _) => { _ask.Open(); Relayout(); };
        _parentButton.Click += (_, _) => { _parentOpen = true; Relayout(); _parent.FocusPassword(); };
        _parent.Closed += () => { _parentOpen = false; Relayout(); };
        _ask.Changed += Relayout;

        column.Controls.AddRange(new Control[] { brand, _title, _info, _countdown, _actions, _asksLeft, _card });
        if (_preview)
        {
            var close = Look.Button(Txt.S("Close preview (Esc)", "Vorschau schließen (Esc)"));
            close.BackColor = Look.DeepButton; close.ForeColor = Look.OnDeep;
            close.Click += (_, _) => Hide();
            close.Margin = new Padding(0, 28, 0, 0);
            column.Controls.Add(close);
        }
        // Everything centred under the title.
        foreach (Control c in column.Controls) c.Anchor = AnchorStyles.Top;
        center.Controls.Add(column, 0, 0);
        main.Controls.Add(center);

        foreach (var other in _forms.Skip(1))
            other.Controls.Add(new Label { Text = "GuardianGate", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Look.OnDeepSoft, Font = Ui.Display(20) });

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
        _ask = null;
        _parentOpen = false;
    }
}

// The window from the tray icon, as the design's "child PC window": a deep green bar, time left as a sentence and
// a bar, "Ask for more time", and the rules in two columns so the child can read all of them.
internal sealed class StatusForm : Form
{
    private const int Inner = 576;
    private readonly Label _hello = Look.Heading("", 21f);
    private readonly TimeBar _bar = new(Inner);
    private readonly Label _detail = Look.Label("", 9.5f, Look.Muted);
    private readonly FlowLayoutPanel _actions = Look.Row();
    private readonly RoundButton _askButton = Look.Button(Txt.S("Ask for more time", "Mehr Zeit anfragen"), primary: true);
    private readonly RoundButton _parentLink = Look.Link(Txt.S("A parent is here", "Ein Elternteil ist da"), Ui.Forest);
    private readonly Label _asksLeft = Look.Label("", 9.5f, Look.Muted);
    private readonly AskArea _ask;
    private readonly ParentPanel _parent;
    private readonly FlowLayoutPanel _rules = Ui.Column(270);
    private readonly FlowLayoutPanel _can = Ui.Column(270);
    private bool _parentOpen;

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    public StatusForm(ServiceLink service, Action changed)
    {
        Text = "GuardianGate"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; BackColor = Ui.Paper; ForeColor = Ui.Ink; TopMost = true;
        Font = Look.Font(10f); ShowInTaskbar = true;

        _ask = new AskArea(service, changed, Inner);
        _parent = new ParentPanel(service, changed, Inner) { Visible = false };
        _askButton.Margin = new Padding(0, 0, 6, 0);
        _askButton.Click += (_, _) => OpenAsk();
        _parentLink.Click += (_, _) => { _parentOpen = true; Relayout(); _parent.FocusPassword(); };
        _parent.Closed += () => { _parentOpen = false; Relayout(); };
        _ask.Changed += Relayout;
        _actions.Margin = new Padding(0, 10, 0, 4);
        _actions.Controls.AddRange(new Control[] { _askButton, _parentLink });

        var bar = WinBar();
        var body = new FlowLayoutPanel
        {
            AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Ui.Paper,
            Padding = new Padding(32, 26, 32, 28), Margin = Padding.Empty,
        };
        var grid = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0, 24, 0, 0) };
        _rules.Margin = new Padding(0, 0, 36, 0); _can.Margin = Padding.Empty;
        grid.Controls.AddRange(new Control[] { _rules, _can });
        body.Controls.AddRange(new Control[]
        {
            _hello,
            Look.Label(Txt.S("Your family set these rules to keep you safe. You can read all of them here.",
                             "Deine Familie hat diese Regeln eingestellt, damit du sicher bist. Hier kannst du alle lesen."), 10.5f, Look.Muted),
            _bar, _detail, _actions, _asksLeft, _ask, _parent, grid,
        });
        var root = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Ui.Paper };
        root.Controls.AddRange(new Control[] { bar, body });
        Controls.Add(root);
        FillLists(null);
        Relayout();
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; _parent.Reset(); _parentOpen = false; _ask.Close(); Hide(); } };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
    }

    // The design's .winbar, which is also the title bar: drag it to move the window, x to close.
    private Panel WinBar()
    {
        var bar = new Panel { Size = new Size(Inner + 64, 40), BackColor = Look.Deep, Margin = Padding.Empty };
        var name = new Label { Text = "GuardianGate", AutoSize = true, Font = Look.Font(9.5f, FontStyle.Bold), ForeColor = Look.OnDeep, Location = new Point(16, 11), BackColor = Color.Transparent };
        var tag = new Label { Text = Txt.S("Protected by your family", "Geschützt von deiner Familie"), AutoSize = true, Font = Look.Font(9.5f), ForeColor = Look.OnDeepSoft, BackColor = Color.Transparent };
        var close = new RoundButton
        {
            Text = "✕", Filled = true, Radius = 6, Size = new Size(32, 28), BackColor = Look.Deep, ForeColor = Look.OnDeep,
            Font = Look.Font(10f), UseVisualStyleBackColor = false, AccessibleName = Txt.S("Close", "Schließen"), TabStop = false,
        };
        close.Click += (_, _) => Close();
        bar.Controls.AddRange(new Control[] { name, tag, close });
        void Place()
        {
            close.Location = new Point(bar.Width - close.Width - 6, (bar.Height - close.Height) / 2);
            tag.Location = new Point(close.Left - tag.Width - 8, 11);
        }
        bar.Layout += (_, _) => Place();
        foreach (Control c in new Control[] { bar, name, tag })
            c.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1 /* NCLBUTTONDOWN */, (IntPtr)2 /* caption */, IntPtr.Zero); } };
        return bar;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Ui.Line);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    public void OpenAsk() { _parentOpen = false; _parent.Reset(); _ask.Open(); Relayout(); }

    private void Relayout()
    {
        // Flags, not Visible: before the window is shown every control says it is hidden.
        var askShown = !_parentOpen && _ask.HasContent;
        _ask.Visible = askShown;
        _parent.Visible = _parentOpen;
        _askButton.Visible = _ask.CanAsk;
        _parentLink.Margin = new Padding(_ask.CanAsk ? 6 : 0, 0, 0, 0);
        _actions.Visible = !_parentOpen && !_ask.FormOpen;
        _asksLeft.Text = askShown ? "" : _ask.LeftText;
        _asksLeft.Visible = !_parentOpen && !askShown;
        Invalidate();
    }

    public void Update(JsonObject s)
    {
        var name = s["name"]?.GetValue<string>() ?? "";
        var left = s["minutesLeft"]?.GetValue<int>() ?? 0;
        var used = s["usedMinutes"]?.GetValue<int>() ?? 0;
        var limit = s["limitMinutes"]?.GetValue<int>() ?? 0;
        _hello.Text = Txt.S($"Hi {name}, {Txt.Minutes(left)} left today.", $"Hallo {name}, heute noch {Txt.Minutes(left)}.");
        _bar.Set(left, limit);
        var bed = s["bedtimeAt"]?.GetValue<string>();
        _detail.Text = Txt.S($"{Txt.Minutes(used)} used of {Txt.Minutes(limit)}", $"{Txt.Minutes(used)} von {Txt.Minutes(limit)} genutzt")
                       + (bed != null ? Txt.S($"  ·  bedtime at {bed}", $"  ·  Schlafenszeit um {bed}") : "");
        _ask.Update(s);
        _parent.Prepare(s);
        FillLists(s);
        Relayout();
    }

    private string _listsFor = "";

    private void FillLists(JsonObject? s)
    {
        var limit = s?["dailyMinutes"]?.GetValue<int>() ?? s?["limitMinutes"]?.GetValue<int>() ?? 0;
        var bed = s?["bedtimeAt"]?.GetValue<string>();
        var web = s?["web"]?.GetValue<bool>() ?? false;
        var key = $"{limit}|{bed}|{web}";
        if (key == _listsFor) return;
        _listsFor = key;

        var rules = new List<string>();
        if (limit > 0) rules.Add(Txt.S($"{Txt.Minutes(limit)} on the PC today", $"Heute {Txt.Minutes(limit)} am PC"));
        if (bed != null) rules.Add(Txt.S($"Bedtime lock at {bed}", $"Schlafenszeit ab {bed}"));
        if (web) rules.Add(Txt.S("Adult websites are blocked", "Seiten für Erwachsene sind gesperrt"));
        rules.Add(Txt.S("A note 10, 5 and 1 minute before the end", "Ein Hinweis 10, 5 und 1 Minute vor dem Ende"));
        var can = new[]
        {
            Txt.S("See your time and which apps you used", "Deine Zeit und genutzte Apps sehen"),
            Txt.S("Lock the PC or give more time", "Den PC sperren oder mehr Zeit geben"),
            Txt.S("Answer when you ask for more time", "Antworten, wenn du mehr Zeit anfragst"),
            Txt.S("They cannot see your screen or messages", "Deinen Bildschirm und deine Nachrichten sehen sie nicht"),
        };
        Fill(_rules, Txt.S("Your rules", "Deine Regeln"), rules);
        Fill(_can, Txt.S("What your parents can do", "Was deine Eltern können"), can);
    }

    private static void Fill(FlowLayoutPanel list, string title, IEnumerable<string> items)
    {
        foreach (var c in list.Controls.Cast<Control>().ToList()) c.Dispose();
        list.Controls.Clear();
        list.Controls.Add(Look.Heading(title, 12.5f, width: 270));
        foreach (var item in items)
        {
            var l = Look.Label("•  " + item, 10f, Look.Muted, width: 270);
            l.Margin = new Padding(0, 0, 0, 4);
            list.Controls.Add(l);
        }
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
// a paper card with an orange (or green, for good news) edge and clock. It slides in and goes after 10 seconds.
internal sealed class WarningToast : Form
{
    private readonly string _message;
    private readonly Color _accent;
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

    public WarningToast(string message, bool good = false)
    {
        _message = message;
        _accent = good ? Ui.Forest : Ui.Tang;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        BackColor = Ui.Paper; Size = new Size(380, 92); DoubleBuffered = true;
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

    // The rounded outline is set after Windows has scaled the window (on a 125% screen the size changes).
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        using var path = Anim.Rounded(new RectangleF(0, 0, Width, Height), 14);
        Region = new Region(path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Ui.Paper);
        using (var accent = new SolidBrush(_accent)) g.FillRectangle(accent, 0, 0, 5, Height);
        using (var pen = new Pen(Ui.Line))
        using (var path = Anim.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 14)) g.DrawPath(pen, path);
        using (var ring = new Pen(_accent, 2.2f))
        {
            g.DrawEllipse(ring, 22, 30, 30, 30);
            g.DrawLines(ring, new[] { new PointF(37, 37), new PointF(37, 45), new PointF(43, 49) });
        }
        using var small = new Font("Segoe UI", 9f, FontStyle.Bold);
        using var body = Ui.Display(11.5f);
        TextRenderer.DrawText(g, "GuardianGate", small, new Rectangle(66, 16, Width - 84, 20), Ui.Soft, TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _message, body, new Rectangle(66, 38, Width - 84, 46), Ui.Ink, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }
}
