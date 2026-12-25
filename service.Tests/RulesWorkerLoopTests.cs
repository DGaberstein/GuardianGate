using System.Text.Json.Nodes;
using GuardianGate.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GuardianGate.Service.Tests;

// A PC without Windows calls: the test sets the clock and the sessions and sees what the loop does.
public sealed class FakePcHost : IPcHost
{
    public DateTime Now { get; set; }
    public List<WinAccount> AccountList { get; } = new();
    public List<UserSession> SessionList { get; } = new();
    public List<int> Disconnected { get; } = new();
    public List<int> Started { get; } = new();

    public List<WinAccount> Accounts() => AccountList;
    public List<UserSession> Sessions() => SessionList;
    public void Disconnect(int sessionId) => Disconnected.Add(sessionId);
    public void StartChildWindow(int sessionId) => Started.Add(sessionId);
    public bool ApplyWeb(string sid, WebFilterSettings? settings) => true;
    public List<string> ApplyDns(string? level) => new();
    public void Harden() { }
}

[Collection("data-dir")]
public class RulesWorkerLoopTests : IDisposable
{
    private const string Kai = "S-1-5-21-5";
    private const int Session = 3;
    private static readonly DateTime T0 = new(2026, 11, 9, 16, 0, 0); // Monday afternoon
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-loop-" + Guid.NewGuid().ToString("N"));
    private readonly FakePcHost _host = new() { Now = T0 };
    private readonly SettingsStore _store = new();
    private readonly UsageStore _usage;
    private readonly ActivityStore _activity;
    private readonly ChildSessions _children = new();
    private readonly RulesWorker _worker;

    public RulesWorkerLoopTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 60, BedtimeOn: false) }));
        _usage = new UsageStore();
        _activity = new ActivityStore();
        _host.AccountList.Add(new WinAccount("Kai", Kai, false));
        _host.SessionList.Add(new UserSession(Session, "Kai", "PC", Kai, Active: true));
        _worker = new RulesWorker(NullLogger<RulesWorker>.Instance, _host, _store, _usage, _children, _activity, new Alerts());
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static DateOnly Day => DateOnly.FromDateTime(T0);
    private void OutOfTime() => _usage.Add(Kai, Day, 60 * 60);

    // Runs the loop every 5 seconds up to the given second; the child window reports the notice in front when asked.
    private void RunUntil(int seconds, bool windowInFront)
    {
        for (var s = (int)(_host.Now - T0).TotalSeconds; s <= seconds; s += 5)
        {
            _host.Now = T0.AddSeconds(s);
            if (windowInFront) _children.Report(Session, Kai, overlayShown: true, overlayInFront: true, _host.Now);
            _worker.RunTick(5);
            if (_host.Disconnected.Count > 0) return;
        }
    }

    private int Event(string kind) => _activity.Get(Kai, Day)?.Events.GetValueOrDefault(kind) ?? 0;

    [Fact]
    public void AnAllowedChildCountsTimeAndGetsTheWindow()
    {
        RunUntil(10, windowInFront: false);
        Assert.Equal(15, _usage.Get(Kai, Day));
        Assert.Empty(_host.Disconnected);
        Assert.Equal(new[] { Session }, _host.Started); // started once, not again within the relaunch pause
    }

    [Fact]
    public void WithoutTheNoticeTheChildIsSentAwayAfterTheGrace()
    {
        OutOfTime();
        RunUntil(15, windowInFront: false);
        Assert.Empty(_host.Disconnected);
        RunUntil(20, windowInFront: false);
        Assert.Equal(new[] { Session }, _host.Disconnected);
        Assert.Equal(1, Event(ActivityEvents.ScreenClosed));
        Assert.Equal(60 * 60, _usage.Get(Kai, Day)); // the minutes on the notice are not counted again
    }

    [Fact]
    public void WithTheNoticeInFrontTheChildStaysForThreeMinutes()
    {
        OutOfTime();
        RunUntil(180, windowInFront: true);
        Assert.Empty(_host.Disconnected);
        RunUntil(185, windowInFront: true);
        Assert.Equal(new[] { Session }, _host.Disconnected);
        Assert.Equal(1, Event(ActivityEvents.TimeUp));
    }

    [Fact]
    public void TheThirdRoundTodayEndsAfterThirtySeconds()
    {
        OutOfTime();
        _activity.AddEvent(Kai, Day, ActivityEvents.TimeUp);
        _activity.AddEvent(Kai, Day, ActivityEvents.ScreenClosed);
        RunUntil(30, windowInFront: true);
        Assert.Empty(_host.Disconnected);
        RunUntil(35, windowInFront: true);
        Assert.Equal(new[] { Session }, _host.Disconnected);
    }

    [Theory]
    [InlineData(0, 180)]
    [InlineData(1, 180)]
    [InlineData(2, 30)]
    [InlineData(5, 30)]
    public void TheParentWaitShrinksAfterTwoRounds(int rounds, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), ChildSessions.ParentWaitFor(rounds));
}

[Collection("data-dir")]
public class TrustedClientTests : IDisposable
{
    private const string Kai = "S-1-5-21-5";
    private const string Exe = @"C:\Program Files\GuardianGate\GuardianGate.exe";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-trust-" + Guid.NewGuid().ToString("N"));

    public TrustedClientTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void OnlyTheServicesOwnProgramIsTrusted()
    {
        Assert.True(ChildBridge.TrustedClient(Exe, Exe));
        Assert.True(ChildBridge.TrustedClient(@"c:\program files\guardiangate\GUARDIANGATE.EXE", Exe));
        Assert.False(ChildBridge.TrustedClient(@"C:\Users\Kai\Downloads\GuardianGate.exe", Exe));
        Assert.False(ChildBridge.TrustedClient(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", Exe));
        Assert.False(ChildBridge.TrustedClient(null, Exe));
        Assert.False(ChildBridge.TrustedClient(Exe, null));
    }

    [Fact]
    public void AReportFromAnotherProgramChangesNothing()
    {
        var store = new SettingsStore();
        store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 60) }));
        var sessions = new ChildSessions();
        var r = new ChildRequests(store, (_, _) => 0, () => new List<WinAccount>(), new NoPasswords(), sessions);
        var msg = JsonNode.Parse("""{"type":"status","overlay":true,"inFront":true}""")!.AsObject();

        var reply = r.Handle(Kai, 2, msg, trustedProgram: false);
        Assert.Equal("status", reply["type"]!.GetValue<string>());
        Assert.False(sessions.Helpers.ContainsKey(2));

        r.Handle(Kai, 2, msg.DeepClone().AsObject(), trustedProgram: true);
        Assert.True(sessions.Helpers.ContainsKey(2));
    }

    private sealed class NoPasswords : IPasswordCheck { public string? Check(string user, string password) => null; }
}
