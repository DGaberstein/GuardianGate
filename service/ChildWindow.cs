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
            Application.SetHighDpiMode(HighDpiMode.DpiUnawareGdiScaled); // Windows scales the whole window, text stays sharp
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
    // The countdown with its unit, for the notice and screen readers: "2:45 min".
    public static string Countdown(int seconds) => Countdown(seconds, German);
    internal static string Countdown(int seconds, bool german) => Clock(seconds) + (german ? " Min." : " min");
    // What the time bar says to a screen reader: "25 minutes left".
    public static string MinutesLeft(int minutes) => MinutesLeft(minutes, German);
    internal static string MinutesLeft(int minutes, bool german) => minutes <= 0 ? (german ? "Keine Zeit mehr" : "No time left")
        : minutes == 1 ? (german ? "Noch 1 Minute" : "1 minute left") : german ? $"Noch {minutes} Minuten" : $"{minutes} minutes left";

    // "1 day", "2 days" (German in the dative, as in "an 2 Tagen").
    public static string Days(int n) => Days(n, German);
    internal static string Days(int n, bool german) => german ? (n == 1 ? "1 Tag" : $"{n} Tagen") : (n == 1 ? "1 day" : $"{n} days");

    // A date as the Windows region writes it, with the short day name: "Fri 12/25/2026", "Fr. 25.12.2026".
    public static string Date(DateOnly d) => Date(d, CultureInfo.CurrentCulture);
    internal static string Date(DateOnly d, CultureInfo c) => d.ToString("ddd", c) + " " + d.ToString("d", c);
    public static string DateRange(DateOnly from, DateOnly to) => DateRange(from, to, CultureInfo.CurrentCulture);
    internal static string DateRange(DateOnly from, DateOnly to, CultureInfo c) => from == to ? Date(from, c) : $"{Date(from, c)} \u2013 {Date(to, c)}";
}

// The child's screens use the same look as everything else (see Ui and UiKit.cs).
internal static class Look
{
    public static readonly Color Back = Ui.Bg;
    public static readonly Color Panel = Ui.Raised;
    public static readonly Color Text = Ui.Fg;
    public static readonly Color Muted = Ui.Muted;
    public static readonly Color Accent = Ui.Accent;
    public static readonly Color Error = Ui.Danger;
    public static readonly Color Deep = Ui.Screen;
    public static readonly Color OnDeep = Ui.Fg;
    public static readonly Color OnDeepSoft = Ui.Muted;
    public static readonly Color DeepButton = Ui.Raised;

    public static Font Font(float size, FontStyle style = FontStyle.Regular) => Ui.Body(size, style);

    public static Label Label(string text, float size, Color color, FontStyle style = FontStyle.Regular, int width = 576) => new()
    {
        Text = text, AutoSize = true, ForeColor = color, Font = Font(size, style), MaximumSize = new Size(width, 0),
        Margin = new Padding(0, 0, 0, 10), BackColor = Color.Transparent, UseMnemonic = false,
    };

    // Big titles in dots, small ones in plain bold letters (as everywhere else).
    public static Label Heading(string text, float size, Color? color = null, int width = 576) => size >= 17f
        ? new DotLabel { Text = text, Dot = size * 0.15f, ForeColor = color ?? Ui.Dot, MaximumSize = new Size(width, 0), Margin = new Padding(0, 0, 0, 10) }
        : new Label
        {
            Text = text, AutoSize = true, ForeColor = color ?? Ui.Fg, Font = Ui.Body(Math.Max(9.75f, size * 0.8f), FontStyle.Bold), MaximumSize = new Size(width, 0),
            Margin = new Padding(0, 0, 0, 8), BackColor = Color.Transparent, UseMnemonic = false,
        };

    // The kit's button: the light panel for the main action, the dark dot panel for the others.
    public static RoundButton Button(string text, bool primary = false) => (RoundButton)Ui.Button(text, primary);

    // "A parent is here": the same dark panel in the child's window and on the notice, so it reads as something to press.
    public static RoundButton ParentButton() => Button(Txt.S("A parent is here", "Ein Elternteil ist da"));

    public static FlowLayoutPanel Row(int bottom = 0) => new()
    {
        AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, BackColor = Color.Transparent,
        Margin = new Padding(0, 0, 0, bottom), Padding = Padding.Empty,
    };
}

// A block of the child's window: a glass card (or, with Card = false, just the contents).
internal class Section : FlowLayoutPanel
{
    private bool _card = true;
    public bool Card { get => _card; set { _card = value; Padding = value ? new Padding(22, 20, 22, 18) : Padding.Empty; Invalidate(); } }
    public GlowTone? Tone { get; set; }

    public Section(int width)
    {
        AutoSize = true; FlowDirection = FlowDirection.TopDown; WrapContents = false; DoubleBuffered = true;
        MinimumSize = new Size(width, 0); MaximumSize = new Size(width, 0);
        Padding = new Padding(22, 20, 22, 18); Margin = new Padding(0, 16, 0, 0); BackColor = Color.Transparent;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        if (!_card) return;
        var bounds = new RectangleF(0, 0, Width, Height);
        if (Tone != null) Anim.Glow(e.Graphics, bounds, DesignTokens.RadiusLarge, Tone); else Anim.Glass(e.Graphics, bounds, DesignTokens.RadiusLarge);
    }
}

// A row of choices where one is picked (15 / 30 / 60 min), as the website's chips (.chip): lower than a button and
// round at the ends; the picked one is the light panel, the others are dark.
internal sealed class Pills : FlowLayoutPanel
{
    private const int ChipHeight = 36; // six rows of dots
    private readonly List<(RoundButton Button, string Value)> _items = new();
    public string Value { get; private set; }

    public Pills(IEnumerable<(string Label, string Value)> items, string selected, int width = 576)
    {
        AutoSize = true; WrapContents = true; MaximumSize = new Size(width, 0); BackColor = Color.Transparent; Margin = new Padding(0, 0, 0, 6);
        Value = selected;
        foreach (var (label, value) in items)
        {
            var b = Look.Button(label);
            b.Font = Ui.Body(9.75f, FontStyle.Bold);
            b.Padding = new Padding(14, 2, 14, 2);
            b.AutoSizeMode = AutoSizeMode.GrowAndShrink; // a button only grows by itself, and it was made 48 high
            b.MinimumSize = new Size(0, ChipHeight);
            b.Radius = ChipHeight / 2;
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
            b.BackColor = on ? Ui.Fg : Ui.Panel;
            b.ForeColor = on ? Ui.Panel : Ui.Fg;
            b.AccessibleDescription = on ? Txt.S("selected", "ausgewählt") : null;
            b.Invalidate();
        }
    }
}

// Time left as the website's bar of dots (.bar): white dots for the time that is left, purple ones in the last
// 10 minutes. It is drawn again only when what it shows changes; no clock runs for it.
internal sealed class TimeBar : Control
{
    private float _part = -1;
    private bool _low;

    public TimeBar(int width)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(width, 10); Margin = new Padding(0, 0, 0, 10); BackColor = Color.Transparent;
        AccessibleRole = AccessibleRole.ProgressBar; AccessibleName = Txt.S("Time left today", "Heute noch übrig");
    }

    public void Set(int left, int limit)
    {
        var part = limit <= 0 ? 1f : Math.Clamp(left / (float)limit, 0f, 1f);
        var low = left <= 10;
        AccessibleDescription = Txt.MinutesLeft(left);
        if (part == _part && low == _low) return;
        _part = part; _low = low;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Anim.PaintParent(this, g, InvokePaintBackground, InvokePaint);
        Anim.DotBar(g, new RectangleF(0, 0, Width, Height), _part, _low ? Ui.Accent : Ui.Dot);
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

// What the tray and the status window say while the service does not answer, instead of old numbers.
internal static class ChildState
{
    public static readonly TimeSpan Silence = TimeSpan.FromSeconds(10);

    public static string? Line(bool hadAnswer, TimeSpan silence) =>
        silence >= Silence ? Txt.S("GuardianGate is not answering", "GuardianGate antwortet nicht")
        : !hadAnswer ? Txt.S("GuardianGate is starting…", "GuardianGate startet …")
        : null;
}

// The lines in "Your rules" about websites, from the status (ChildSessions.WebStatus). Only what is really set.
internal static class ChildRules
{
    public static List<string> WebLines(JsonNode? web)
    {
        var lines = new List<string>();
        if (web is not JsonObject w || w["on"]?.GetValue<bool>() != true) return lines; // older status (true/false): nothing exact to say
        var mode = w["mode"]?.GetValue<string>();
        if (mode == "only") lines.Add(Txt.S("Only chosen websites work", "Nur ausgewählte Webseiten gehen"));
        else if (mode == "block") lines.Add(Txt.S("Some websites are blocked", "Einige Webseiten sind gesperrt"));
        if (w["noPrivate"]?.GetValue<bool>() == true) lines.Add(Txt.S("Private windows are off", "Private Fenster sind aus"));
        if (w["safeSearch"]?.GetValue<bool>() == true) lines.Add(Txt.S("Safe search is on", "Sichere Suche ist an"));
        return lines;
    }
}

// The time of one day as the child's window was told it.
internal readonly record struct DayLimit(DateOnly Day, int Minutes);

// A parent took time away for today: the day's time is lower than it was a moment ago.
internal static class LimitChange
{
    // The minutes it dropped by. 0 when it did not drop, on a new day, when the day had no limit before, or when
    // nothing was known before.
    public static int Taken(DayLimit? before, DayLimit now) =>
        before is { } b && b.Day == now.Day && b.Minutes < 24 * 60 && now.Minutes < b.Minutes ? b.Minutes - now.Minutes : 0;
}

internal sealed class ChildApp : ApplicationContext
{
    private readonly ServiceLink _service = new();
    private readonly NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 2000 };
    private readonly BlockScreen _block;
    private StatusForm? _statusForm;
    private JsonObject? _last;
    private int? _lastWarning; // the last note step (Warnings)
    private DayLimit? _dayLimit; // today's time as the last status said it (LimitChange)
    private bool _busy;
    private DateTime _lastAnswer = DateTime.Now;
    private bool _hadAnswer;
    private string? _askWas;

    public ChildApp()
    {
        _block = new BlockScreen(_service, () => Refresh());
        _tray = new NotifyIcon { Icon = Logo.Icon, Text = ChildState.Line(false, TimeSpan.Zero), Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowStatus(); };
        _tray.ContextMenuStrip = new ContextMenuStrip { ShowImageMargin = false }; // no line of it has a sign or a tick
        MenuLook.Apply(_tray.ContextMenuStrip);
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
            var asked = DateOnly.FromDateTime(DateTime.Now);
            var reply = await _service.Send(new JsonObject
            {
                ["type"] = "status", ["overlay"] = _block.Visible, ["inFront"] = _block.InFront(),
                ["app"] = _block.Visible ? null : ForegroundApp.Name(),
            });
            if (reply == null || reply["type"]?.GetValue<string>() != "status")
            {
                // The service is gone (uninstalled or stopped for an update). Leave after a minute of silence.
                if (DateTime.Now - _lastAnswer > TimeSpan.FromMinutes(1)) { Quit(); return; }
                if (ChildState.Line(_hadAnswer, DateTime.Now - _lastAnswer) is string line)
                {
                    _tray.Text = line;
                    _statusForm?.ShowState(line);
                }
                return;
            }
            _lastAnswer = DateTime.Now;
            _hadAnswer = true;
            if (reply["linked"]?.GetValue<bool>() != true) { Quit(); return; }
            _last = reply;
            Show(reply, asked);
        }
        finally { _busy = false; }
    }

    // asked: the day the status was asked on.
    private void Show(JsonObject s, DateOnly asked)
    {
        var verdict = s["verdict"]?.GetValue<string>() ?? "Allowed";
        var left = s["minutesLeft"]?.GetValue<int>() ?? 0;
        var tip = verdict == "Allowed" ? Txt.S($"GuardianGate: {Txt.Minutes(left)} left", $"GuardianGate: noch {Txt.Minutes(left)}") : "GuardianGate";
        _tray.Text = tip.Length > 63 ? tip[..63] : tip;
        _statusForm?.Update(s);
        TellAnswer(s);

        // Today's time as it was a moment ago and as it is now: when it dropped, a parent took time away.
        var taken = 0;
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (asked == today && s["limitMinutes"]?.GetValue<int>() is int limit)
        {
            var now = new DayLimit(today, limit);
            taken = LimitChange.Taken(_dayLimit, now);
            _dayLimit = now;
        }
        else _dayLimit = null; // asked a moment before midnight: this answer may be about yesterday

        if (verdict == "Allowed")
        {
            _block.Hide();
            // One note per step (10 and 5 minutes, 1 minute, 30 seconds), with a sound, on the screen in use.
            var seconds = s["secondsLeft"]?.GetValue<int>() ?? left * 60;
            var note = Warnings.Next(seconds, _lastWarning);
            _lastWarning = note.Last;
            // Time was taken away: the child is told at once, in place of the step's note. The step is remembered
            // all the same, so the notes that follow come as they always do.
            var toast = taken > 0 ? WarningToast.LessTime(taken, left) : note.Show is int step ? WarningToast.ForStep(step, seconds) : null;
            if (toast != null)
            {
                toast.Show();
                if (!Preview.On) System.Media.SystemSounds.Exclamation.Play();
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
            WarningToast.Answer(true, ask!["given"]?.GetValue<int>() ?? 0).Show();
        else if (_askWas == "pending" && now == "denied")
            WarningToast.Answer(false, 0).Show();
        _askWas = now;
    }

    private void ShowStatus()
    {
        if (_statusForm == null || _statusForm.IsDisposed)
        {
            _statusForm = new StatusForm(_service, () => Refresh());
            if (_last != null) _statusForm.Update(_last);
            else _statusForm.ShowState(ChildState.Line(false, DateTime.Now - _lastAnswer) ?? "");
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
    private readonly OneAtATime _sending = new();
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
        note.Box.AccessibleName = Txt.S("Note to your parent (optional)", "Notiz an deine Eltern (optional)");
        note.Box.PlaceholderText = Txt.S("Add a note (optional)", "Notiz hinzufügen (optional)");
        var message = Look.Label("", 10, Ui.Danger, width: _width);
        message.Visible = false; message.AccessibleRole = AccessibleRole.Alert;
        message.TextChanged += (_, _) => message.Visible = message.Text != "";
        var cancel = Look.Button(Txt.S("Cancel", "Abbrechen"));
        var send = Look.Button(Txt.S("Send to my parent", "An meine Eltern senden"), primary: true);
        cancel.Click += (_, _) => { _formOpen = false; Render(); };
        send.Click += async (_, _) =>
        {
            if (!_sending.TryBegin()) return;
            send.Enabled = false;
            var m = int.Parse(minutes.Value, CultureInfo.InvariantCulture);
            JsonObject? reply;
            try
            {
                reply = await _service.Send(new JsonObject { ["type"] = "ask", ["minutes"] = m, ["reason"] = reason.Value, ["note"] = note.Box.Text.Trim() });
            }
            finally
            {
                send.Enabled = true;
                _sending.End();
            }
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
        var tag = Ui.Tag(status switch { "approved" => Txt.S("Approved", "Erlaubt"), "denied" => Txt.S("Not now", "Jetzt nicht"), _ => Txt.S("Sent", "Gesendet") },
            status switch { "approved" => "ok", "denied" => "bad", _ => "warn" });
        tag.Margin = new Padding(0, 0, 0, 10);
        var b = Look.Button(button);
        b.Click += async (_, _) =>
        {
            if (!_sending.TryBegin()) return;
            b.Enabled = false;
            try { await _service.Send(new JsonObject { ["type"] = type }); }
            finally { b.Enabled = true; _sending.End(); }
            _ask = null;
            Render();
            _changed();
        };
        Controls.Add(tag);
        Controls.Add(Look.Heading(title, 14f, width: _width));
        if (sub != "") Controls.Add(Look.Label(sub, 10.5f, Ui.Muted, width: _width));
        Controls.Add(b);
    }
}

// Sign-in for a parent, then the choices. Used on the "time is up" screen and in the small window.
internal sealed class ParentPanel : Section
{
    private readonly ServiceLink _service;
    private readonly Action _changed;
    private readonly ChoiceBox _who = new(340) { Margin = new Padding(0, 0, 0, 12) };
    private readonly Field _password = new(340) { Margin = new Padding(0, 0, 0, 6) };
    private List<string> _parents = new();
    // PIN mode: the parent PIN set in GuardianGate, no account list. Otherwise a Windows administrator account.
    private bool _pinMode;
    private readonly Label _intro = Look.Label("", 10f, Look.Muted);
    private readonly Label _whoLabel = Look.Label(Txt.S("Parent account", "Eltern-Konto"), 9.5f, Look.Muted, FontStyle.Bold);
    private readonly Label _passwordLabel = Look.Label("", 9.5f, Look.Muted, FontStyle.Bold);
    private readonly Label _phoneHint = Look.Label(Txt.S("Or answer from your phone: GuardianGate app, Today.", "Oder vom Handy aus antworten: GuardianGate-App, Heute."), 9.5f, Look.Muted);
    private readonly Label _message = Look.Label("", 10, Look.Error);
    private readonly Label _choiceNote = Look.Label("", 10, Look.Muted, width: 540);
    private readonly FlowLayoutPanel _login = Column();
    private readonly FlowLayoutPanel _choices = Column();
    private readonly FlowLayoutPanel _choiceButtons = new() { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, MaximumSize = new Size(560, 0), BackColor = Color.Transparent };
    private readonly RoundButton _ok = Look.Button(Txt.S("Continue", "Weiter"), primary: true);
    private readonly OneAtATime _signingIn = new();
    private readonly OneAtATime _doing = new();
    private string? _token;
    private DateTime _tokenUntil;
    public event Action? Closed;

    private static FlowLayoutPanel Column() => new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent };

    public ParentPanel(ServiceLink service, Action changed, int width = 576) : base(width)
    {
        _service = service; _changed = changed;
        _password.Box.UseSystemPasswordChar = true;
        _password.Box.KeyPress += (_, e) => { if (_pinMode && !char.IsControl(e.KeyChar) && !char.IsAsciiDigit(e.KeyChar)) e.Handled = true; };
        _who.Width = _password.Width = Math.Min(400, width - 16);
        _who.Margin = new Padding(0, 0, 0, 12);
        _message.Visible = false; _message.AccessibleRole = AccessibleRole.Alert;
        _message.TextChanged += (_, _) => _message.Visible = _message.Text != "";

        var cancel = Look.Button(Txt.S("Cancel", "Abbrechen"));
        var ok = _ok;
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
            _intro, _whoLabel, _who, _passwordLabel, _password, _message, buttons, _phoneHint,
        });
        foreach (Control c in _login.Controls) if (c is Label l && l.Font.Bold) l.Margin = new Padding(0, 0, 0, 4);
        _phoneHint.Margin = new Padding(0, 10, 0, 0);
        SetMode(false);

        var done = Look.Button(Txt.S("Close", "Schließen"));
        done.Margin = new Padding(0, 6, 0, 0);
        _choiceNote.Visible = false;
        _choiceNote.TextChanged += (_, _) => _choiceNote.Visible = _choiceNote.Text != "";
        _choices.Controls.AddRange(new Control[] { Look.Heading(Txt.S("What should happen?", "Was soll passieren?"), 14f), _choiceButtons, _choiceNote, done });
        Controls.Add(_login);
    }

    public bool SignedIn => _token != null && DateTime.Now < _tokenUntil;

    // PIN mode: one masked digits field and the phone hint, no account list.
    private void SetMode(bool pin)
    {
        _pinMode = pin;
        _password.Box.AccessibleName = pin ? Txt.S("Parent PIN", "Eltern-PIN") : Txt.S("Password of the parent account", "Passwort des Eltern-Kontos");
        _intro.Text = pin
            ? Txt.S("Type the parent PIN to unlock or give more time.", "Die Eltern-PIN eingeben, um zu entsperren oder mehr Zeit zu geben.")
            : Txt.S("Sign in with a parent account to unlock or give more time.", "Mit einem Eltern-Konto anmelden, um zu entsperren oder mehr Zeit zu geben.");
        _passwordLabel.Text = pin ? Txt.S("Parent PIN", "Eltern-PIN") : Txt.S("Password", "Passwort");
        _whoLabel.Visible = _who.Visible = !pin;
        _phoneHint.Visible = pin;
        _password.Box.MaxLength = pin ? 12 : 256;
    }

    public void Prepare(JsonObject status)
    {
        var pin = status["auth"]?.GetValue<string>() == "pin";
        if (pin != _pinMode) { SetMode(pin); _password.Box.Text = ""; }
        var parents = (status["parents"] as JsonArray)?.Select(p => p?.GetValue<string>() ?? "").Where(p => p != "").ToList() ?? new();
        if (!parents.SequenceEqual(_parents))
        {
            _parents = parents;
            _who.SetItems(parents.Select((p, i) => (p, i)));
            if (parents.Count > 0) _who.SelectedIndex = 0;
        }
        if (SignedIn) ShowChoices(status);
        else if (Controls.Contains(_choices)) SignInRanOut();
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
        if ((!_pinMode && user.Length == 0) || _password.Box.Text.Length == 0) return;
        if (!_signingIn.TryBegin()) return; // a double Enter must not send the password twice
        _message.Text = "";
        _ok.Enabled = false;
        _ok.Text = Txt.S("Checking…", "Wird geprüft…");
        JsonObject? reply;
        try
        {
            reply = await _service.Send(_pinMode
                ? new JsonObject { ["type"] = "parent-login", ["pin"] = _password.Box.Text }
                : new JsonObject { ["type"] = "parent-login", ["user"] = user, ["password"] = _password.Box.Text });
        }
        finally
        {
            _ok.Text = Txt.S("Continue", "Weiter");
            _ok.Enabled = true;
            _signingIn.End();
        }
        _password.Box.Text = "";
        if (reply == null) { _message.Text = Txt.S("GuardianGate is not answering. Try again.", "GuardianGate antwortet nicht. Bitte nochmal."); return; }
        if (reply["ok"]?.GetValue<bool>() == true)
        {
            _token = reply["token"]!.GetValue<string>();
            _tokenUntil = DateTime.Now + ChildRequests.TokenLife - TimeSpan.FromSeconds(10);
            _changed(); // the next status shows the choices
            return;
        }
        var error = reply["error"]?.GetValue<string>();
        if (error == "pin") SetMode(true); // a PIN was set in the meantime
        _message.Text = error == "wait"
            ? Txt.S($"Too many wrong tries. Try again in {Txt.Clock(reply["waitSeconds"]?.GetValue<int>() ?? 60)}.",
                    $"Zu viele falsche Versuche. Nochmal in {Txt.Clock(reply["waitSeconds"]?.GetValue<int>() ?? 60)}.")
            : error == "pin" ? Txt.S("Please type the parent PIN.", "Bitte die Eltern-PIN eingeben.")
            : _pinMode ? Txt.S("Wrong PIN.", "Falsche PIN.")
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
        if (!SignedIn) { SignInRanOut(); return; }
        if (!_doing.TryBegin()) return; // a double click on "+30 min" must not give 60
        foreach (Control c in _choiceButtons.Controls) c.Enabled = false;
        JsonObject? reply;
        try
        {
            reply = await _service.Send(new JsonObject { ["type"] = "parent-action", ["token"] = _token, ["action"] = action, ["minutes"] = minutes });
        }
        finally
        {
            foreach (Control c in _choiceButtons.Controls) c.Enabled = true;
            _doing.End();
        }
        _choiceNote.Text = "";
        if (reply?["ok"]?.GetValue<bool>() == true) { _tokenUntil = DateTime.Now + ChildRequests.TokenLife - TimeSpan.FromSeconds(10); _shownFor = ""; }
        else if (reply?["error"]?.GetValue<string>() == "signed out") SignInRanOut();
        else if (reply?["error"]?.GetValue<string>() == "extra-cap")
        {
            var cap = Txt.Minutes(reply["capMinutes"]?.GetValue<int>() ?? RuleEngine.DefaultExtraCapMinutes);
            _choiceNote.Text = Txt.S($"No more extra time today: at most {cap} a day. You can change that in GuardianGate (Rules).",
                $"Heute keine weitere Extrazeit: höchstens {cap} am Tag. Das kannst du in GuardianGate ändern (Regeln).");
            return;
        }
        else Reset();
        _changed();
    }

    // The parent sign-in ran out: back to the sign-in form, with a note instead of a silent reset.
    private void SignInRanOut()
    {
        Reset();
        _message.Text = Txt.S("Your sign-in ran out. Please sign in again.", "Deine Anmeldung ist abgelaufen. Bitte melde dich erneut an.");
    }
}

// Which closes the child's windows refuse: the child's own (Alt+F4, the X) and Task Manager. Windows shutting down
// or signing out may close them, so they never hold up a shutdown.
internal static class ChildForms
{
    public static bool RefuseClose(CloseReason reason) => reason is CloseReason.UserClosing or CloseReason.TaskManagerClosing;
}

// Full screen on every monitor while the PC is blocked, as the website draws the notice (.pc-notice): the screen
// black with a still grid of purple dots, the shield, the title in dots, the line under it, the sign-out countdown
// in big dots, "Ask for more time" (when the day's time ran out) and "A parent is here", and under them the panel
// with the request or the parent sign-in.
internal sealed class BlockScreen
{
    // The line under the countdown dots; it starts with the unit, so the notice reads "2:45 min until this PC signs out".
    internal static string CountdownLine(bool german) => german
        ? "Min. bis der PC sich abmeldet, wenn kein Elternteil entsperrt."
        : "min until this PC signs out, unless a parent unlocks it.";

    private readonly ServiceLink _service;
    private readonly Action _changed;
    private readonly List<Form> _forms = new();
    private readonly System.Windows.Forms.Timer _keepFront = new() { Interval = 500 };
    // Screens can change while the notice is up (a screen plugged in, Win+P, a new resolution): checked every 2 seconds
    // and on the Windows display-change event, and the notice is made again for the new screens.
    private readonly System.Windows.Forms.Timer _screenCheck = new() { Interval = 2000 };
    private readonly List<Rectangle> _builtFor = new();
    private JsonObject? _shown;
    private Label? _title, _info, _countdown;
    private DotText? _dots;
    private Button? _parentButton, _askButton;
    private Label? _asksLeft;
    private FlowLayoutPanel? _actions;
    private Section? _card;
    private ParentPanel? _parent;
    private AskArea? _ask;
    private string _verdict = "";
    private readonly List<(Label Title, Label Info)> _others = new();

    // Bigger text on big screens (a 4K or ultrawide screen at 100% would show it tiny): 1 up to 1.8.
    private static float Scale(Form f, Rectangle screen)
    {
        var dpi = f.DeviceDpi > 0 ? f.DeviceDpi : 96;
        return Math.Clamp(screen.Height / (1000f * dpi / 96f), 1f, 1.8f);
    }
    private DateTime? _deadline;
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 250 };
    private bool _parentOpen;
    private bool _closing;
    private readonly bool _preview;
    private const int CardWidth = 420;
    // A screen lower than this (1366 x 768, 1280 x 720, or 1920 x 1080 at 150 %) is a low one: the shield is left out
    // and the countdown is a little smaller, so that the request for more time and the parent sign-in fit on it with
    // their buttons.
    internal const int ShieldFromHeight = 800;
    internal static bool RoomForShield(int screenHeight, int dpi) => screenHeight * 96 / Math.Max(96, dpi) >= ShieldFromHeight;

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr unused);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint attachTo, bool on);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    private const int GwlExStyle = -20, WsExTopmost = 0x8;

    // Windows' own list of virtual desktops (Win+Ctrl+D). Only "is this window on the desktop in use" is asked.
    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, out int onCurrentDesktop);
        [PreserveSig] int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);
        [PreserveSig] int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
    }
    private static readonly Guid VirtualDesktopManagerId = new("aa509086-5ca9-4c25-8f95-589d3c07b48a");
    private IVirtualDesktopManager? _desktops;
    private bool _desktopsTried;

    // When Windows cannot say (an older Windows, the COM call fails), the window counts as on the desktop in use.
    private bool OnCurrentDesktop(IntPtr hwnd)
    {
        try
        {
            if (!_desktopsTried)
            {
                _desktopsTried = true;
                var type = Type.GetTypeFromCLSID(VirtualDesktopManagerId);
                _desktops = type == null ? null : Activator.CreateInstance(type) as IVirtualDesktopManager;
            }
            if (_desktops == null) return true;
            return _desktops.IsWindowOnCurrentVirtualDesktop(hwnd, out var on) != 0 || on != 0;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidComObjectException) { return true; }
    }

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
        _clock.Tick += (_, _) => Tick();
        _keepFront.Tick += (_, _) =>
        {
            if (!Visible) return;
            // A notice window closed by Windows (for example a shutdown that was then cancelled): make it again.
            if (_forms.Any(f => f.IsDisposed) && _shown != null) { var again = _shown; TearDown(); Show(again); return; }
            if (InFront()) return;
            // Put back what was minimised, hidden or moved to another screen, then take the front again.
            for (var i = _forms.Count - 1; i >= 0; i--)
            {
                var f = _forms[i];
                if (f.IsDisposed) continue;
                if (f.WindowState != FormWindowState.Normal) f.WindowState = FormWindowState.Normal;
                if (i < _builtFor.Count && f.Bounds != _builtFor[i]) f.Bounds = _builtFor[i];
                if (!f.Visible) f.Show();
            }
            ForceFront(_forms[0]);
        };
        _screenCheck.Tick += (_, _) => CheckScreens();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) =>
        {
            // Raised on another thread; the notice is rebuilt on its own.
            var host = _forms.Count > 0 ? _forms[0] : null;
            if (host != null && !host.IsDisposed && host.IsHandleCreated) host.BeginInvoke(CheckScreens);
        };
    }

    private void CheckScreens()
    {
        if (!Visible || _preview || _shown == null) return;
        if (!NoticeCheck.ScreensChanged(_builtFor, Screen.AllScreens.Select(s => s.Bounds).ToList())) return;
        var status = _shown;
        TearDown();
        Show(status);
    }

    public bool Visible => _forms.Count > 0;

    // True when nothing can be used past the blocking screen (the rules are in NoticeCheck.InFront): every notice
    // window is shown, not minimised, still covers its screen and is on the virtual desktop in use, and the window
    // with the keyboard is ours or a normal one lying underneath.
    public bool InFront()
    {
        if (!Visible) return false;
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out var pid);
        var states = _forms.Select((f, i) => f.IsDisposed || !f.IsHandleCreated
            ? new NoticeWindowState(false, false, false, true)
            : new NoticeWindowState(IsWindowVisible(f.Handle), IsIconic(f.Handle) || f.WindowState == FormWindowState.Minimized,
                i < _builtFor.Count && NoticeCheck.Covers(f.Bounds, _builtFor[i]), OnCurrentDesktop(f.Handle))).ToList();
        return NoticeCheck.InFront(states, pid == Environment.ProcessId, (GetWindowLong(hwnd, GwlExStyle) & WsExTopmost) != 0);
    }

    public void Show(JsonObject s)
    {
        // Built and filled in completely before it is shown, then faded in: no half-drawn screen.
        var fresh = !Visible;
        if (fresh) Build();
        _shown = s;
        var verdict = s["verdict"]?.GetValue<string>() ?? "";
        var name = s["name"]?.GetValue<string>() ?? "";
        (string title, string info) = verdict switch
        {
            "Bedtime" => (Txt.S("It is bedtime", "Es ist Schlafenszeit"),
                          s["freeAt"]?.GetValue<string>() is string f ? Txt.S($"Good night, {name}. The PC is free again at {f}.", $"Gute Nacht, {name}. Der PC ist ab {f} wieder frei.") : Txt.S($"Good night, {name}.", $"Gute Nacht, {name}.")),
            "Locked" => (Txt.S("This PC is locked", "Dieser PC ist gesperrt"), Txt.S("A parent locked it. Ask your parents.", "Ein Elternteil hat ihn gesperrt. Frag deine Eltern.")),
            _ => (Txt.S("Your time is up for today", "Deine Zeit für heute ist um"),
                  Txt.S($"Well done, {name}. See you tomorrow.", $"Gut gemacht, {name}. Bis morgen.")),
        };
        _title!.Text = title;
        _info!.Text = info;
        foreach (var o in _others) { o.Title.Text = title; o.Info.Text = info; }
        var seconds = s["secondsUntilSignOut"]?.GetValue<int>();
        // The service says how long is left every 2 seconds; the clock here counts down each second in between.
        _deadline = seconds is int sec ? Preview.Now.AddSeconds(sec) : null;
        Tick();
        _dots!.Visible = seconds != null;
        _countdown!.Text = seconds != null
            ? CountdownLine(Ui.German) + "\n"
              + ProgramsText(s["signOutAfterMinutes"]?.GetValue<int>() ?? ChildSessions.DefaultSignOutAfterMinutes)
            : "";
        _verdict = verdict;
        _ask!.Update(s);
        _parent!.Prepare(s);
        Relayout();
        if (fresh) Reveal();
    }

    // What happens to the open programs: saving is not possible while the notice covers the screen, so it says so.
    public static string ProgramsText(int minutes) => minutes > 0
        ? Txt.S($"Your programs stay open for {minutes} minutes after this PC signs out, then GuardianGate closes them.",
                $"Deine Programme bleiben nach dem Abmelden noch {minutes} Minuten offen, dann schließt GuardianGate sie.")
        : Txt.S("Your open programs stay as they are after this PC signs out.", "Deine offenen Programme bleiben nach dem Abmelden, wie sie sind.");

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
        // A picture or measuring run: one notice of 1280 x 800 off the desktop, not on top of anything.
        var quiet = Preview.Quiet;
        var screens = quiet
            ? new List<Rectangle> { new(Preview.OffScreen, new Size(1280, 800)) }
            : Screen.AllScreens.OrderByDescending(x => x.Primary).Select(s => s.Bounds).ToList();
        _builtFor.Clear();
        _builtFor.AddRange(screens);
        foreach (var screen in screens)
        {
            var form = new LockForm
            {
                FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = screen,
                TopMost = !quiet, ShowInTaskbar = false, BackColor = Look.Deep, ForeColor = Look.OnDeep, KeyPreview = true, Text = "GuardianGate",
            };
            Anim.ScaleTree(form);
            // Alt+F4 and Task Manager do nothing (except in the preview); Windows shutting down may close it.
            form.FormClosing += (_, e) => { if (!_closing && !_preview && ChildForms.RefuseClose(e.CloseReason)) e.Cancel = true; };
            if (_preview) form.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Hide(); };
            _forms.Add(form);
        }

        var main = _forms[0];
        var k = Scale(main, screens[0]);
        var center = new Backdrop { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, BackColor = Look.Deep };
        var column = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Anchor = AnchorStyles.None, BackColor = Color.Transparent };
        var brand = new PillLabel
        {
            Text = Txt.S("GuardianGate  ·  Protected by your family", "GuardianGate  ·  Geschützt von deiner Familie"), AutoSize = true,
            Font = Look.Font(9.5f * k, FontStyle.Bold), ForeColor = Ui.Fg, Fill = Ui.Raised, Padding = new Padding(14, 7, 14, 7), Margin = new Padding(0, 0, 0, (int)(14 * k)),
        };
        // the shield above the title, as on the website's notice (where the screen is high enough for it)
        var dpi = main.DeviceDpi > 0 ? main.DeviceDpi : 96;
        var roomy = RoomForShield(screens[0].Height, dpi);
        var shield = roomy ? new LogoBox { Plain = true, Size = new Size((int)(48 * k), (int)(56 * k)), Margin = new Padding(0, 0, 0, (int)(14 * k)) } : null;
        _title = Look.Heading("", TitleSize * k, Look.OnDeep, Math.Min((int)(1100 * k), screens[0].Width - 160));
        _title.TextAlign = ContentAlignment.MiddleCenter;
        _title.Margin = new Padding(0, 0, 0, (int)(6 * k)); // a line of dots has its gap under it
        _info = Look.Label("", 14f * k, Ui.BodyFg, width: (int)(1100 * k));
        _info.Margin = new Padding(0, 0, 0, (int)(14 * k));
        _dots = new DotText { Dot = (roomy ? 7f : 6f) * k, Margin = new Padding(0, 2, 0, 4), Text = "00:00" }; // a little smaller on a low screen
        _dots.MinimumSize = _dots.Size; // the same width for every time, so nothing moves while it counts down
        _countdown = Look.Label("", 10f * k, Look.OnDeepSoft, width: (int)(1100 * k));
        _countdown.TextAlign = ContentAlignment.MiddleCenter;
        _countdown.Margin = new Padding(0, 0, 0, 6);

        _askButton = Look.Button(Txt.S("Ask for more time", "Mehr Zeit anfragen"), primary: true);
        _parentButton = Look.ParentButton();
        _askButton.Margin = new Padding(0, 0, 10, 0); _parentButton.Margin = Padding.Empty;
        _actions = Look.Row();
        _actions.Margin = new Padding(0, 10, 0, 4);
        _actions.Controls.AddRange(new Control[] { _askButton, _parentButton });
        _asksLeft = Look.Label("", 10f, Look.OnDeepSoft, width: 900);

        _ask = new AskArea(_service, _changed, CardWidth) { Card = false, Margin = Padding.Empty, Padding = Padding.Empty };
        _parent = new ParentPanel(_service, _changed, CardWidth) { Visible = false, Card = false, Margin = Padding.Empty, Padding = Padding.Empty };
        _card = new Section(CardWidth + 56) { Padding = new Padding(28, 22, 28, 20), Margin = new Padding(0, 10, 0, 0), Visible = false };
        _card.Controls.AddRange(new Control[] { _ask, _parent });

        _askButton.Click += (_, _) => { _ask.Open(); Relayout(); };
        _parentButton.Click += (_, _) => { _parentOpen = true; Relayout(); _parent.FocusPassword(); };
        _parent.Closed += () => { _parentOpen = false; Relayout(); };
        _ask.Changed += Relayout;

        column.Controls.Add(brand);
        if (shield != null) column.Controls.Add(shield);
        column.Controls.AddRange(new Control[] { _title, _info, _dots, _countdown, _actions, _asksLeft, _card });
        if (_preview && !Preview.Shooting) // the pictures show the notice as a child sees it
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

        // The other screens: the same dot grid, the shield, the title and the message (no buttons).
        _others.Clear();
        for (var i = 1; i < _forms.Count; i++) _others.Add(OtherScreen(_forms[i], Scale(_forms[i], screens[i]), screens[i].Width));

        if (!_preview) { _keepFront.Start(); _screenCheck.Start(); }
    }

    // The title of the notice: dots that make a line 39 px high on a screen of 1280 x 800 (.pc-notice .dots: up to 38 px).
    private const float TitleSize = 24f;

    // What another screen shows, the website's notice as it is: the dot grid, the shield, the title and the message
    // (no buttons).
    public static (Label Title, Label Info) OtherScreen(Form f, float k, int screenWidth)
    {
        var back = new Backdrop { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, BackColor = Look.Deep };
        var col = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Anchor = AnchorStyles.None, BackColor = Color.Transparent };
        var width = Math.Min((int)(1100 * k), screenWidth - 80);
        var logo = new LogoBox { Plain = true, Size = new Size((int)(52 * k), (int)(60 * k)), Margin = new Padding(0, 0, 0, (int)(22 * k)) };
        var title = Look.Heading("", TitleSize * k, Look.OnDeep, width);
        title.TextAlign = ContentAlignment.MiddleCenter;
        title.Margin = new Padding(0, 0, 0, (int)(6 * k));
        var info = Look.Label("", 14f * k, Ui.BodyFg, width: width);
        info.TextAlign = ContentAlignment.MiddleCenter;
        col.Controls.AddRange(new Control[] { logo, title, info });
        foreach (Control c in col.Controls) c.Anchor = AnchorStyles.Top;
        back.Controls.Add(col, 0, 0);
        f.Controls.Add(back);
        return (title, info);
    }

    private void Tick()
    {
        if (_dots == null) return;
        var left = _deadline is DateTime d ? Math.Max(0, (int)Math.Ceiling((d - Preview.Now).TotalSeconds)) : (int?)null;
        var text = left is int l ? Txt.Clock(l) : "";
        if (_dots.Text != text) { _dots.Text = text; _dots.AccessibleName = left is int n ? Txt.Countdown(n) : ""; }
    }

    // Shows the finished screens with a short fade.
    private void Reveal()
    {
        if (Preview.Quiet)
        {
            // shown as it is, off the desktop: it does not come to the front and takes no keyboard
            foreach (var f in _forms) { f.Opacity = 1; f.Show(); }
            _clock.Start();
            return;
        }
        foreach (var f in _forms.Skip(1).Append(_forms[0])) { f.Opacity = 0; f.Show(); } // the main screen last, so it is in front
        ForceFront(_forms[0]);
        _clock.Start();
        if (!Anim.Motion) { foreach (var f in _forms) f.Opacity = 1; return; }
        Anim.Run(_forms[0], 260, t => { foreach (var f in _forms) if (!f.IsDisposed) f.Opacity = t; });
    }

    public event Action? Closed;

    public void Hide()
    {
        if (!Visible) return;
        Closed?.Invoke();
        TearDown();
    }

    private void TearDown()
    {
        _keepFront.Stop();
        _screenCheck.Stop();
        _clock.Stop();
        _closing = true;
        foreach (var f in _forms) { f.Close(); f.Dispose(); }
        _forms.Clear();
        _parent = null;
        _ask = null;
        _parentOpen = false;
    }
}

// The window from the tray icon, laid out as the website draws it (.win): a bar with the name and the close sign,
// "Hi Kai" in dots, the time left in big dots on a display panel, "Ask for more time" and "A parent is here", and
// the rules in two panels so the child can read all of them.
internal sealed class StatusForm : Form
{
    private const int Inner = 576, Side = 20, Gap = 14, ListWidth = 280, ListPad = 16;
    private readonly Label _hello = Look.Heading("", 17f);
    private readonly DotText _dots = new() { Dot = 6.5f, Margin = new Padding(0, 8, 0, 14) };
    private readonly TimeBar _bar = new(Inner - 44);
    private readonly Label _detail = Look.Label("", 9.75f, Ui.BodyFg);
    private readonly FlowLayoutPanel _actions = Look.Row();
    private readonly RoundButton _askButton = Look.Button(Txt.S("Ask for more time", "Mehr Zeit anfragen"), primary: true);
    private readonly RoundButton _parentButton = Look.ParentButton();
    private readonly Label _asksLeft = Look.Label("", 9.5f, Look.Muted);
    private readonly AskArea _ask;
    private readonly ParentPanel _parent;
    private readonly Section _rules = new(ListWidth) { Margin = new Padding(0, 0, Inner - 2 * ListWidth, 0), Padding = new Padding(ListPad, 14, ListPad, 12) };
    private readonly Section _can = new(ListWidth) { Margin = Padding.Empty, Padding = new Padding(ListPad, 14, ListPad, 12) };
    private bool _parentOpen;

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    public StatusForm(ServiceLink service, Action changed)
    {
        Text = "GuardianGate"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; BackColor = Ui.Screen; ForeColor = Ui.Fg; TopMost = true;
        Font = Look.Font(10f); ShowInTaskbar = true; DoubleBuffered = true; Icon = Logo.Icon;
        Anim.ScaleTree(this); // sizes follow Windows display scaling

        _ask = new AskArea(service, changed, Inner) { Margin = new Padding(0, Gap, 0, 0) };
        _parent = new ParentPanel(service, changed, Inner) { Visible = false, Margin = new Padding(0, Gap, 0, 0) };
        _askButton.Margin = new Padding(0, 0, 10, 0); _parentButton.Margin = Padding.Empty;
        _askButton.Click += (_, _) => OpenAsk();
        _parentButton.Click += (_, _) => { _parentOpen = true; Relayout(); _parent.FocusPassword(); };
        _parent.Closed += () => { _parentOpen = false; Relayout(); };
        _ask.Changed += Relayout;
        _actions.Margin = new Padding(0, Gap, 0, 0);
        _actions.Controls.AddRange(new Control[] { _askButton, _parentButton });
        _asksLeft.Margin = new Padding(0, 8, 0, 0);

        // The window's own colour and line show through the bar and the body (see OnPaintBackground).
        var bar = WinBar();
        var body = new FlowLayoutPanel
        {
            AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent,
            Padding = new Padding(Side, 20, Side, 22), Margin = Padding.Empty,
        };
        var grid = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0, Gap, 0, 0) };
        grid.Controls.AddRange(new Control[] { _rules, _can });
        // the display with the time left (.panel.screen): the label, the time in big dots, the bar, one line
        var time = new Section(Inner) { Tone = GlowTone.Violet, Margin = Padding.Empty, Padding = new Padding(22, 20, 22, 20) };
        var caption = Ui.Caption(Txt.S("Time left today", "Heute noch übrig"));
        caption.Margin = Padding.Empty;
        _hello.Margin = new Padding(0, 0, 0, 2); // a line of dots has its gap under it
        _detail.Margin = Padding.Empty;
        time.Controls.AddRange(new Control[] { caption, _dots, _bar, _detail });
        var intro = Look.Label(Txt.S("Your family set these rules to keep you safe. You can read all of them here.",
                                     "Deine Familie hat diese Regeln eingestellt, damit du sicher bist. Hier kannst du alle lesen."), 10.5f, Ui.BodyFg);
        intro.Margin = new Padding(0, Gap, 0, 0);
        body.Controls.AddRange(new Control[] { _hello, time, intro, _actions, _asksLeft, _ask, _parent, grid });
        var root = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Color.Transparent };
        root.Controls.AddRange(new Control[] { bar, body });
        Controls.Add(root);
        FillLists(null);
        Relayout();
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; _parent.Reset(); _parentOpen = false; _ask.Close(); Hide(); } };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
    }

    // The website's .win-bar, which is also the title bar: the name, who set it up, and the close sign at the right
    // end, with a thin line under it. Drag it to move the window.
    private Panel WinBar()
    {
        var bar = new Panel { Size = new Size(Inner + 2 * Side, 40), BackColor = Color.Transparent, Margin = Padding.Empty };
        var name = new Label { Text = "GuardianGate", AutoSize = true, Font = Look.Font(9.75f, FontStyle.Bold), ForeColor = Ui.Fg, BackColor = Color.Transparent, UseMnemonic = false };
        var tag = new Label { Text = Txt.S("Protected by your family", "Geschützt von deiner Familie"), AutoSize = true, Font = Look.Font(9.75f), ForeColor = Ui.Muted, BackColor = Color.Transparent, UseMnemonic = false };
        var close = new RoundButton
        {
            Quiet = true, Glyph = Icons.Close, Size = new Size(32, 32), ForeColor = Ui.Muted,
            AccessibleName = Txt.S("Close", "Schließen"), TabStop = false,
        };
        close.Click += (_, _) => Close();
        bar.Controls.AddRange(new Control[] { name, tag, close });
        void Place()
        {
            name.Location = new Point(14, (bar.Height - name.Height) / 2);
            tag.Location = new Point(name.Right + 6, (bar.Height - tag.Height) / 2);
            close.Location = new Point(bar.Width - close.Width - 4, (bar.Height - close.Height) / 2);
        }
        bar.Layout += (_, _) => Place();
        bar.Paint += (_, e) => { using var line = new SolidBrush(Ui.Border); e.Graphics.FillRectangle(line, 1, bar.Height - 1, bar.Width - 2, 1); };
        foreach (Control c in new Control[] { bar, name, tag })
            c.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1 /* NCLBUTTONDOWN */, (IntPtr)2 /* caption */, IntPtr.Zero); } };
        return bar;
    }

    // The window (.win): the screen black, round corners and a thin line. The corners are cut after Windows has
    // sized the window.
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        using var path = Anim.Rounded(new RectangleF(0, 0, Width, Height), DesignTokens.RadiusLarge);
        Region = new Region(path);
        Invalidate(true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        var state = e.Graphics.Save();
        Anim.Crisp(e.Graphics);
        Anim.Plate(e.Graphics, new RectangleF(0, 0, Width, Height), DesignTokens.RadiusLarge, null, Ui.BorderHover);
        e.Graphics.Restore(state);
    }

    public void OpenAsk() { _parentOpen = false; _parent.Reset(); _ask.Open(); Relayout(); }

    private void Relayout()
    {
        // Flags, not Visible: before the window is shown every control says it is hidden.
        var askShown = !_parentOpen && _ask.HasContent;
        _ask.Visible = askShown;
        _parent.Visible = _parentOpen;
        _askButton.Visible = _ask.CanAsk; // when it is hidden, the parent button moves to the left edge by itself
        _actions.Visible = !_parentOpen && !_ask.FormOpen;
        _asksLeft.Text = askShown ? "" : _ask.LeftText;
        _asksLeft.Visible = !_parentOpen && !askShown;
    }

    public void Update(JsonObject s)
    {
        var name = s["name"]?.GetValue<string>() ?? "";
        var left = s["minutesLeft"]?.GetValue<int>() ?? 0;
        var used = s["usedMinutes"]?.GetValue<int>() ?? 0;
        var limit = s["limitMinutes"]?.GetValue<int>() ?? 0;
        _hello.Text = Txt.S($"Hi {name}", $"Hallo {name}");
        _dots.Text = DotText.Duration(left);
        _dots.DotColor = left <= 10 ? Ui.Accent : Ui.Dot;
        _bar.Set(left, limit);
        var bed = s["bedtimeAt"]?.GetValue<string>();
        _detail.Text = Txt.S($"{Txt.Minutes(used)} used of {Txt.Minutes(limit)}", $"{Txt.Minutes(used)} von {Txt.Minutes(limit)} genutzt")
                       + (bed != null ? Txt.S($"  ·  bedtime at {bed}", $"  ·  Schlafenszeit um {bed}") : "");
        _ask.Update(s);
        _parent.Prepare(s);
        FillLists(s);
        Relayout();
    }

    // The service is starting or not answering: say so instead of showing old numbers.
    public void ShowState(string line)
    {
        _dots.Text = "";
        _bar.Set(0, 1);
        _detail.Text = line;
    }

    private string _listsFor = "";

    private void FillLists(JsonObject? s)
    {
        var limit = s?["dailyMinutes"]?.GetValue<int>() ?? s?["limitMinutes"]?.GetValue<int>() ?? 0;
        var bed = s?["bedtimeAt"]?.GetValue<string>();
        var web = ChildRules.WebLines(s?["web"]);
        var key = $"{limit}|{bed}|{string.Join("|", web)}";
        if (key == _listsFor) return;
        _listsFor = key;

        var rules = new List<string>();
        if (limit > 0) rules.Add(Txt.S($"{Txt.Minutes(limit)} on the PC today", $"Heute {Txt.Minutes(limit)} am PC"));
        if (bed != null) rules.Add(Txt.S($"Bedtime lock at {bed}", $"Schlafenszeit ab {bed}"));
        rules.AddRange(web);
        rules.Add(Txt.S("A note 10, 5 and 1 minute and 30 seconds before the end", "Ein Hinweis 10, 5 und 1 Minute und 30 Sekunden vor dem Ende"));
        var can = new[]
        {
            Txt.S("See your time and which apps you use (only their names)", "Deine Zeit sehen und welche Apps du nutzt (nur die Namen)"),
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
        const int width = ListWidth - 2 * ListPad;
        list.Controls.Add(Look.Heading(title, 12f, width: width));
        foreach (var item in items)
        {
            // a line of the list (.win-rules li): running text, with a soft dot in front of its first line
            var l = Look.Label(item, 9.75f, Ui.BodyFg, width: width);
            l.Padding = new Padding(14, 0, 0, 0);
            l.Margin = new Padding(0, 3, 0, 2);
            l.Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var dot = new SolidBrush(Ui.Muted);
                e.Graphics.FillEllipse(dot, 3, l.Font.Height / 2f - 2, 4, 4);
            };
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

// A small note in the corner that does not take the keyboard away from what the child is doing, as the website
// draws it (.pc-note): a raised panel with a thin bright edge, a number in dots, a bold line and one line under it.
// It stands still: nothing on it blinks, moves or counts down. The number is white, orange in the last minute and
// when a parent took time away, red for the last 30 seconds and green when a parent gave more time. One timer takes
// the note away after 10 seconds; it stops while the pointer is on the note. A click closes the note.
internal sealed class WarningToast : Form
{
    private const int Life = 10000;
    private const float NumberDot = 3.6f; // dots of this size make a number 39 px high
    private const int PadX = 22, PadY = 18, Gap = 18, TextWidth = 320, NumberMin = 34;
    private const TextFormatFlags TextFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
    private readonly string _dots, _title, _body;
    private readonly Font _titleFont = Ui.Body(12f, FontStyle.Bold), _bodyFont = Ui.Body(10.5f);
    private readonly Rectangle _titleBox, _bodyBox;
    private readonly PointF _dotsAt;
    private readonly System.Windows.Forms.Timer _end = new() { Interval = Life };
    private int _left = Life;  // how long the note still stays, in milliseconds
    private long _since;       // when its timer was last started
    private bool _hover, _going;
    internal Color Number { get; }
    protected override bool ShowWithoutActivation => true;

    // Always on top without taking the keyboard (setting TopMost would activate the window).
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00000008 /* topmost */ | 0x08000000 /* no activate */ | 0x00000080 /* not in Alt+Tab */;
            if (Preview.Quiet) cp.ExStyle = Preview.QuietStyle(cp.ExStyle); // a picture or measuring run: not on top
            return cp;
        }
    }

    // The note for one step of Warnings: 30 seconds, or the minutes left (rounded) for the other steps.
    public static WarningToast ForStep(int step, int secondsLeft) => step <= 30
        ? new(Math.Max(1, secondsLeft).ToString(CultureInfo.InvariantCulture), Txt.S("30 seconds left", "Noch 30 Sekunden"),
              Txt.S("Save your work now.", "Speichere jetzt deine Sachen."), Ui.Danger)
        : TimeLeft(Math.Max(1, (secondsLeft + 30) / 60));

    // The note 10, 5 and 1 minute before the end.
    public static WarningToast TimeLeft(int minutes) => new(
        minutes.ToString(CultureInfo.InvariantCulture),
        minutes == 1 ? Txt.S("1 minute left", "Noch 1 Minute") : Txt.S($"{minutes} minutes left", $"Noch {minutes} Minuten"),
        minutes <= 1 ? Txt.S("Save your work now.", "Speichere jetzt deine Sachen.") : Txt.S("Time to save your work and finish up.", "Zeit, deine Sachen zu speichern und zum Ende zu kommen."),
        minutes <= 1 ? Ui.Warm : Ui.Dot);

    // A parent took time away for today: how much, and what is left now.
    public static WarningToast LessTime(int minutes, int minutesLeft) => new(
        "-" + minutes.ToString(CultureInfo.InvariantCulture),
        minutes == 1 ? Txt.S("1 minute less today", "Heute 1 Minute weniger") : Txt.S($"{minutes} minutes less today", $"Heute {minutes} Minuten weniger"),
        (minutesLeft < 60 ? Txt.MinutesLeft(minutesLeft) : Txt.S($"{Txt.Minutes(minutesLeft)} left", $"Noch {Txt.Minutes(minutesLeft)}")) + ".",
        Ui.Warm);

    // A parent's answer to "Ask for more time".
    public static WarningToast Answer(bool yes, int minutes) => yes
        ? new("+" + minutes.ToString(CultureInfo.InvariantCulture), Txt.S($"{minutes} more minutes", $"{minutes} Minuten mehr"), Txt.S("Your parent said yes.", "Deine Eltern haben Ja gesagt."), Ui.Good)
        : new("-", Txt.S("Not this time", "Diesmal nicht"), Txt.S("Your parent said no. Let's talk about it.", "Deine Eltern haben Nein gesagt. Redet darüber."), Ui.Muted);

    // `number` is the colour of the dots: how urgent the note is.
    public WarningToast(string dots, string title, string body, Color number)
    {
        _dots = dots; _title = title; _body = body; Number = number;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        BackColor = Ui.Raised; DoubleBuffered = true; Opacity = 0; Cursor = Cursors.Hand;
        AccessibleName = $"{title}. {body}"; AccessibleRole = AccessibleRole.Alert; // read out by screen readers

        // The number on the left, the two lines beside it, both in the middle of the note's height. The website's
        // note (.pc-note: padding 14 and 18, a gap of 16, dots of 24 px) is a little larger here, so it is seen in
        // the corner of a big screen. The note is as wide as its words need, up to a second line.
        var digits = DotText.Measure(dots, Anim.S(NumberDot));
        var widest = new Size(Anim.S(TextWidth), int.MaxValue);
        var titleSize = TextRenderer.MeasureText(title, _titleFont, widest, TextFlags);
        var bodySize = TextRenderer.MeasureText(body, _bodyFont, widest, TextFlags);
        var numberWidth = Math.Max((int)Math.Ceiling(digits.Width), Anim.S(NumberMin));
        var textWidth = Math.Max(titleSize.Width, bodySize.Width);
        var textHeight = titleSize.Height + Anim.S(2) + bodySize.Height;
        var inner = Math.Max((int)Math.Ceiling(digits.Height), textHeight);
        Size = new Size(Anim.S(PadX) + numberWidth + Anim.S(Gap) + textWidth + Anim.S(PadX), inner + 2 * Anim.S(PadY));
        _dotsAt = new PointF(Anim.S(PadX) + (numberWidth - digits.Width) / 2f, (Height - digits.Height) / 2f);
        var textLeft = Anim.S(PadX) + numberWidth + Anim.S(Gap);
        var textTop = (Height - textHeight) / 2;
        _titleBox = new Rectangle(textLeft, textTop, textWidth, titleSize.Height);
        _bodyBox = new Rectangle(textLeft, textTop + titleSize.Height + Anim.S(2), textWidth, bodySize.Height);

        _end.Tick += (_, _) => { _end.Stop(); FadeOut(); };
        Shown += (_, _) =>
        {
            // A picture or measuring run: the note stays where it was put, off the desktop; in a picture it does not go away.
            if (Preview.Quiet) { Opacity = 1; if (!Preview.Shooting) Count(); return; }
            // On the screen with the mouse, so it is seen on the screen in use.
            var area = Screen.FromPoint(Cursor.Position)?.WorkingArea ?? Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
            var x = area.Right - Width - 18;
            var y = area.Bottom - Height - 18;
            Location = new Point(x + 40, y);
            Anim.Run(this, 300, t => { Location = new Point((int)(x + 40 * (1 - t)), y); Opacity = t; });
            Count();
        };
        // The pointer on the note holds it (and shows the close sign); when it leaves, the rest of the 10 seconds runs.
        MouseEnter += (_, _) => { _hover = true; Hold(); Invalidate(); };
        MouseLeave += (_, _) => { if (!ClientRectangle.Contains(PointToClient(MousePosition))) { _hover = false; Count(); Invalidate(); } };
        Click += (_, _) => FadeOut();
        Disposed += (_, _) => { _end.Dispose(); _titleFont.Dispose(); _bodyFont.Dispose(); };
    }

    // Starts the timer for the time the note still has.
    private void Count()
    {
        if (_going || _hover || _end.Enabled || IsDisposed) return;
        _end.Interval = Math.Max(1, _left);
        _since = Environment.TickCount64;
        _end.Start();
    }

    // Stops the timer and keeps what is left of the note's time.
    private void Hold()
    {
        if (!_end.Enabled) return;
        _end.Stop();
        _left = (int)Math.Max(0, _left - (Environment.TickCount64 - _since));
    }

    private void FadeOut()
    {
        if (IsDisposed || _going) return;
        _going = true;
        _end.Stop();
        Anim.Run(this, 220, t => Opacity = 1 - t, Close);
    }

    // The rounded outline is set after Windows has scaled the window (on a 125% screen the size changes).
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        using var path = Anim.Rounded(new RectangleF(0, 0, Width, Height), Anim.S(DesignTokens.RadiusLarge));
        Region = new Region(path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        DotText.Draw(g, _dots, Anim.S(NumberDot), _dotsAt.X, _dotsAt.Y, Number);
        if (_hover) Icons.Close(g, new RectangleF(Width - Anim.S(21), Anim.S(8), Anim.S(13), Anim.S(13)), Ui.Muted); // a click closes it
        Anim.Crisp(g);
        Anim.Plate(g, new RectangleF(0, 0, Width, Height), Anim.S(DesignTokens.RadiusLarge), null, Ui.BorderStrong);
        TextRenderer.DrawText(g, _title, _titleFont, _titleBox, Ui.Fg, TextFlags);
        TextRenderer.DrawText(g, _body, _bodyFont, _bodyBox, Ui.BodyFg, TextFlags);
    }
}
// The full-screen window. Double-buffered; not "composited", because that redraws the whole window at every
// blink of the cursor in a text box (the password and note fields), which flashes.
internal sealed class LockForm : Form
{
    public LockForm() { DoubleBuffered = true; }
}

// Behind the notice, as the website draws it (.pc-notice): the screen black with a grid of purple dots, one every
// 14 px at a fifth of the accent's strength. It stands still. The grid is drawn once for each size into a picture
// that is then only copied, so a notice that is left alone does no work for what is behind it.
internal sealed class Backdrop : TableLayoutPanel
{
    internal const int Grid = 14;
    private const int DotAlpha = 51; // rgba(160, 118, 255, .2)
    private Bitmap? _field;

    public Backdrop()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Disposed += (_, _) => _field?.Dispose();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (_field == null || _field.Width != Math.Max(1, Width) || _field.Height != Math.Max(1, Height))
        {
            _field?.Dispose();
            _field = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(_field);
            g.Clear(BackColor);
            if (!Ui.HighContrast)
            {
                // a dot as the stylesheet draws it: full up to 1 px from the middle of its cell, gone at 1.5 px
                using var cell = Anim.DotCell(Grid, Anim.Alpha(Ui.Accent, DotAlpha), 1f, 1.5f);
                using var dots = new TextureBrush(cell, System.Drawing.Drawing2D.WrapMode.Tile);
                g.FillRectangle(dots, 0, 0, _field.Width, _field.Height);
            }
        }
        e.Graphics.DrawImageUnscaledAndClipped(_field, new Rectangle(0, 0, Width, Height));
    }
}
