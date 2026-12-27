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
    public List<int> LoggedOff { get; } = new();
    public List<int> Started { get; } = new();

    public List<WinAccount> Accounts() => AccountList;
    public List<UserSession> Sessions() => SessionList;
    public HashSet<string> WebFails { get; } = new(); // children whose browser rules throw
    public void Disconnect(int sessionId) => Disconnected.Add(sessionId);
    public void Logoff(int sessionId) => LoggedOff.Add(sessionId);
    public void StartChildWindow(int sessionId) => Started.Add(sessionId);
    public List<(string Sid, WebFilterSettings? Web)> WebCalls { get; } = new();
    public bool ApplyWeb(string sid, WebFilterSettings? settings)
    {
        if (WebFails.Contains(sid)) throw new InvalidOperationException("the registry cannot be written");
        WebCalls.Add((sid, settings));
        return true;
    }
    public List<string?> DnsLevels { get; } = new(); // each time the whole-PC filter was put in force, and with which level
    public bool DnsFails { get; set; }
    public List<string> ApplyDns(string? level)
    {
        if (DnsFails) throw new InvalidOperationException("netsh cannot be started");
        DnsLevels.Add(level);
        return new();
    }
    public int Hardened { get; private set; }
    public void Harden() => Hardened++;
    public List<string> Reports { get; } = new();
    public void ProblemReport(Exception ex, string where) => Reports.Add(where);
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
    private readonly Alerts _alerts = new();
    private readonly RulesWorker _worker;

    public RulesWorkerLoopTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 60, BedtimeOn: false) }));
        _usage = new UsageStore();
        _activity = new ActivityStore();
        _host.AccountList.Add(new WinAccount("Kai", Kai, false));
        _host.SessionList.Add(new UserSession(Session, "Kai", "PC", Kai, Active: true));
        _worker = new RulesWorker(NullLogger<RulesWorker>.Instance, _host, _store, _usage, _children, _activity, _alerts);
    }

    private List<Alert> AlertsSent()
    {
        var list = new List<Alert>();
        while (_alerts.Reader.TryRead(out var a)) list.Add(a);
        return list;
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
    public void TwoSessionsOfOneChildCountTheTimeOnce()
    {
        _host.SessionList.Add(new UserSession(Session + 1, "Kai", "PC", Kai, Active: true));
        RunUntil(10, windowInFront: false);
        Assert.Equal(15, _usage.Get(Kai, Day));
        Assert.Equal(15, _activity.Get(Kai, Day)!.AppSeconds.Values.Sum());
    }

    [Fact]
    public void TimeUpAgainAfterMoreTimeIsToldAgain()
    {
        OutOfTime();
        TickAt(TimeSpan.FromSeconds(5));
        Assert.Single(AlertsSent(), a => a.Kind == AlertKinds.TimeUp);
        _store.Update(s => s with { Links = s.Links.Select(l => RuleEngine.AddExtra(l, Day, 15, out _)).ToList() });
        TickAt(TimeSpan.FromSeconds(10)); // allowed again for 15 minutes
        _usage.Add(Kai, Day, 15 * 60);
        TickAt(TimeSpan.FromSeconds(15));
        Assert.Single(AlertsSent(), a => a.Kind == AlertKinds.TimeUp);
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

    // The child is behind the sign-in screen (disconnected) and still out of time.
    private void SentAway() => _host.SessionList[0] = _host.SessionList[0] with { Active = false };
    private void TickAt(TimeSpan at) { _host.Now = T0 + at; _worker.RunTick(5); }

    [Fact]
    public void BehindTheSignInScreenTheChildIsSignedOutAfterTenMinutes()
    {
        OutOfTime();
        SentAway();
        TickAt(TimeSpan.Zero);
        TickAt(TimeSpan.FromMinutes(9.9));
        Assert.Empty(_host.LoggedOff);
        TickAt(TimeSpan.FromMinutes(10));
        Assert.Equal(new[] { Session }, _host.LoggedOff);
        Assert.Equal(1, Event(ActivityEvents.SignedOut));
    }

    [Fact]
    public void ZeroMinutesNeverSignsOut()
    {
        _store.Update(s => s with { SignOutAfterMinutes = 0 });
        OutOfTime();
        SentAway();
        TickAt(TimeSpan.Zero);
        TickAt(TimeSpan.FromHours(3));
        Assert.Empty(_host.LoggedOff);
    }

    [Fact]
    public void TimeGivenAgainStartsTheMinutesAfresh()
    {
        OutOfTime();
        SentAway();
        TickAt(TimeSpan.Zero);
        _store.Update(s => s with { Links = s.Links.Select(l => l with { ExtraMinutes = 30, ExtraDate = Day }).ToList() });
        TickAt(TimeSpan.FromMinutes(5)); // allowed again: the wait is forgotten
        _store.Update(s => s with { Links = s.Links.Select(l => l with { ExtraMinutes = 0 }).ToList() });
        TickAt(TimeSpan.FromMinutes(6));
        TickAt(TimeSpan.FromMinutes(12));
        Assert.Empty(_host.LoggedOff);
        TickAt(TimeSpan.FromMinutes(16));
        Assert.Equal(new[] { Session }, _host.LoggedOff);
    }

    [Fact]
    public void UnreadableSettingsAfterARestartTellTheParentOnceAnHour()
    {
        foreach (var f in new[] { "settings.json", "settings.json.bak" }) File.WriteAllText(Path.Combine(_dir, f), "garbage");
        var restarted = new RulesWorker(NullLogger<RulesWorker>.Instance, _host, new SettingsStore(), _usage, _children, _activity, _alerts);
        for (var s = 0; s < 30 * 60; s += 5) { _host.Now = T0.AddSeconds(s); restarted.RunTick(5); } // no crash
        var sent = AlertsSent();
        Assert.Equal(new[] { AlertKinds.Problem }, sent.Select(a => a.Kind));
        Assert.Single(_host.Reports);
        _host.Now = T0.AddMinutes(61);
        restarted.RunTick(5);
        Assert.Single(AlertsSent());
        Assert.DoesNotContain(AlertKinds.Problem, AlertKinds.All); // always sent, not a phone choice
    }

    [Fact]
    public void OneChildsProblemDoesNotStopTheRulesForTheOthers()
    {
        const string Ben = "S-1-5-21-6";
        _store.Update(s => s with { Links = s.Links.Prepend(new ChildLink("ben", "Ben", Ben, 60, BedtimeOn: false)).ToList() });
        _host.AccountList.Add(new WinAccount("Ben", Ben, false));
        _host.SessionList.Add(new UserSession(Session + 1, "Ben", "PC", Ben, Active: true));
        _host.WebFails.Add(Ben); // Ben comes first in the list and his browser rules throw every round
        OutOfTime();
        RunUntil(20, windowInFront: false);
        Assert.Equal(new[] { Session }, _host.Disconnected); // Kai is still sent away
        Assert.Single(_host.Reports); // one report for Ben today, not one per round
    }

    [Theory]
    [InlineData(10, 9, false)]
    [InlineData(10, 10, true)]
    [InlineData(5, 30, true)]
    [InlineData(0, 600, false)]
    public void ShouldLogOffAfterTheSetMinutes(int minutes, int waited, bool expected) =>
        Assert.Equal(expected, ChildSessions.ShouldLogOff(T0, T0.AddMinutes(waited), minutes));

    [Fact]
    public void OnlyTheChildAndTaskManagerAreRefusedAClose()
    {
        Assert.True(ChildForms.RefuseClose(System.Windows.Forms.CloseReason.UserClosing));
        Assert.True(ChildForms.RefuseClose(System.Windows.Forms.CloseReason.TaskManagerClosing));
        Assert.False(ChildForms.RefuseClose(System.Windows.Forms.CloseReason.WindowsShutDown));
    }

    [Fact]
    public void BrowserRulesAreCheckedAgainEveryFiveMinutes()
    {
        TickAt(TimeSpan.Zero);
        Assert.Single(_host.WebCalls);
        TickAt(TimeSpan.FromMinutes(4.9));
        Assert.Single(_host.WebCalls);
        TickAt(TimeSpan.FromMinutes(5));
        Assert.Equal(2, _host.WebCalls.Count);
        Assert.All(_host.WebCalls, c => Assert.Equal(Kai, c.Sid));
    }

    [Fact]
    public void AChildUnlinkedWhileTheServiceWasDownLosesTheBrowserRules()
    {
        TickAt(TimeSpan.Zero);
        Assert.True(File.Exists(Path.Combine(_dir, "applied-web.json")));
        _store.Update(s => s with { Links = new() });
        var restarted = new RulesWorker(NullLogger<RulesWorker>.Instance, _host, _store, _usage, _children, _activity, _alerts);
        _host.WebCalls.Clear();
        restarted.RunTick(5);
        Assert.Contains((Kai, (WebFilterSettings?)null), _host.WebCalls);
        _host.WebCalls.Clear();
        restarted.RunTick(5);
        Assert.Empty(_host.WebCalls); // done once
    }

    [Fact]
    public void AnAdministratorChildIsReportedToTheParentOnceADay()
    {
        _host.AccountList[0] = new WinAccount("Kai", Kai, true);
        TickAt(TimeSpan.Zero);
        TickAt(TimeSpan.FromMinutes(1));
        var problems = AlertsSent().Where(a => a.Kind == AlertKinds.Problem).ToList();
        Assert.Single(problems);
        Assert.Equal((Kai, ProblemDetails.AdminChild), (problems[0].ChildSid, problems[0].Detail));
    }

    [Fact]
    public void AClockSetBackDoesNotStartANewDayAndTheParentHears()
    {
        OutOfTime();
        TickAt(TimeSpan.Zero);
        AlertsSent();
        _host.Now = T0.AddDays(-1); // set back to yesterday
        _worker.RunTick(5);
        _worker.RunTick(5);
        Assert.Equal(0, _usage.Get(Kai, Day.AddDays(-1))); // no fresh day of time
        var problems = AlertsSent().Where(a => a.Kind == AlertKinds.Problem).ToList();
        Assert.Single(problems);
        Assert.Equal(ProblemDetails.Clock, problems[0].Detail);
        Assert.True(File.Exists(Path.Combine(_dir, "clock.json")));

        // After a restart the saved time still holds.
        var restarted = new RulesWorker(NullLogger<RulesWorker>.Instance, _host, _store, _usage, _children, _activity, _alerts);
        restarted.RunTick(5);
        Assert.Equal(0, _usage.Get(Kai, Day.AddDays(-1)));
    }

    [Fact]
    public void AnotherBrowserIsReportedOncePerChildAndDayWhileWebRulesAreOn()
    {
        _store.Update(s => s with { Links = s.Links.Select(l => l with { Web = new WebFilterSettings() }).ToList() });
        for (var i = 0; i < 3; i++)
        {
            _children.Report(Session, Kai, overlayShown: false, overlayInFront: false, _host.Now, app: "Firefox");
            TickAt(TimeSpan.FromSeconds(i * 5));
        }
        var sent = AlertsSent().Where(a => a.Kind == AlertKinds.OtherBrowser).ToList();
        Assert.Single(sent);
        Assert.Equal((Kai, "Firefox"), (sent[0].ChildSid, sent[0].Detail));
    }

    [Fact]
    public void WithoutWebRulesAnotherBrowserIsNotReported()
    {
        _store.Update(s => s with { Links = s.Links.Select(l => l with { Web = new WebFilterSettings(On: false) }).ToList() });
        _children.Report(Session, Kai, overlayShown: false, overlayInFront: false, _host.Now, app: "Firefox");
        TickAt(TimeSpan.Zero);
        Assert.DoesNotContain(AlertsSent(), a => a.Kind == AlertKinds.OtherBrowser);
    }

    [Fact]
    public void TheWholePcFilterIsPutInForceByTheRulesButNotOnEveryPass()
    {
        _store.Update(s => s with { DnsFilter = "family" });
        TickAt(TimeSpan.Zero);
        Assert.Equal(new string?[] { "family" }, _host.DnsLevels); // the first pass after the service started
        TickAt(TimeSpan.FromSeconds(5));
        TickAt(TimeSpan.FromSeconds(10));
        Assert.Single(_host.DnsLevels); // then once a minute by the PC's own clock, not every 5 seconds
    }

    [Fact]
    public void AProblemWithTheWholePcFilterDoesNotStopTheRules()
    {
        _host.DnsFails = true;
        RunUntil(10, windowInFront: false);
        Assert.Equal(15, _usage.Get(Kai, Day)); // the time is counted all the same
        Assert.Equal(new[] { Session }, _host.Started);
    }

    [Fact]
    public void SystemProtectionIsPutBackEveryTenMinutes()
    {
        TickAt(TimeSpan.Zero);
        Assert.Equal(1, _host.Hardened);
        TickAt(TimeSpan.FromMinutes(9.9));
        Assert.Equal(1, _host.Hardened);
        TickAt(TimeSpan.FromMinutes(10));
        Assert.Equal(2, _host.Hardened);
    }

    // The rules pass every 5 seconds for the given time. GuardianGate's window in Kai's session answers before each
    // pass, or is silent: ended again and again, held still, or kept from starting.
    private void Pass(int seconds, bool window)
    {
        for (var s = 0; s < seconds; s += 5)
        {
            _host.Now = _host.Now.AddSeconds(5);
            if (window) _children.Report(Session, Kai, overlayShown: false, overlayInFront: false, _host.Now);
            _worker.RunTick(5);
        }
    }

    private List<Alert> WindowAlerts() => AlertsSent().Where(a => a.Kind == AlertKinds.Problem && a.Detail == ProblemDetails.Window).ToList();
    private int WindowEvents(string sid, DateOnly day) => _activity.Get(sid, day)?.Events.GetValueOrDefault(ActivityEvents.WindowMissing) ?? 0;

    [Fact]
    public void AWindowKeptFromRunningForTwoMinutesIsToldToTheParentOnceADay()
    {
        _worker.RunTick(5); // Kai is at the PC; the window is started and never answers
        Pass(115, window: false);
        Assert.Empty(WindowAlerts()); // 1 minute 55 seconds: not yet
        Assert.Equal(0, WindowEvents(Kai, Day));
        Pass(5, window: false);
        var told = Assert.Single(WindowAlerts());
        Assert.Equal(Kai, told.ChildSid);
        Assert.Equal(1, WindowEvents(Kai, Day));
        Assert.Equal(7, _host.Started.Count); // it was started again every 20 seconds all the while

        Pass(600, window: false); // it stays away for ten more minutes: nothing more today
        Assert.Empty(WindowAlerts());
        Assert.Equal(1, WindowEvents(Kai, Day));
        Assert.Empty(_host.Disconnected); // the PC is allowed: nobody is sent away for it
        Assert.Equal(TimeSpan.FromMinutes(2), ChildSessions.WindowMissingAfter);
        Assert.Equal("window-missing", ActivityEvents.WindowMissing);
        Assert.Equal("window", ProblemDetails.Window);
    }

    [Fact]
    public void WhileTheWindowAnswersNothingIsTold()
    {
        _worker.RunTick(5);
        Pass(300, window: true);
        Assert.Empty(WindowAlerts());
        Assert.Equal(0, WindowEvents(Kai, Day));
        Assert.False(_children.SilentSeconds.ContainsKey(Session));
        Assert.Equal(new[] { Session }, _host.Started); // started once, when Kai signed in
    }

    [Fact]
    public void AWordFromTheWindowStartsTheTwoMinutesAfresh()
    {
        _worker.RunTick(5);
        Pass(100, window: false);
        Pass(5, window: true);     // it answers once; the service takes it for running for 12 more seconds
        Pass(130, window: false);  // silent again, 1 minute 55 seconds counted
        Assert.Empty(WindowAlerts());
        Pass(5, window: false);
        Assert.Single(WindowAlerts());
    }

    [Fact]
    public void TheNextDayTheParentHearsAgain()
    {
        _worker.RunTick(5);
        Pass(120, window: false);
        Assert.Single(WindowAlerts());
        _host.Now = T0.AddDays(1); // the next afternoon, the window still kept from running
        Pass(5, window: false);
        Assert.Single(WindowAlerts());
        Pass(300, window: false);
        Assert.Empty(WindowAlerts());
        Assert.Equal((1, 1), (WindowEvents(Kai, Day), WindowEvents(Kai, Day.AddDays(1))));
    }

    [Fact]
    public void BehindTheLockScreenOrTheSignInScreenNothingIsCountedOrTold()
    {
        _host.SessionList[0] = _host.SessionList[0] with { Locked = true }; // Win+L
        _worker.RunTick(5);
        Pass(600, window: false);
        _host.SessionList[0] = _host.SessionList[0] with { Locked = false, Active = false }; // another account is on screen
        Pass(600, window: false);
        Assert.Empty(WindowAlerts());
        Assert.Equal(0, WindowEvents(Kai, Day));
        Assert.False(_children.SilentSeconds.ContainsKey(Session));
    }

    [Fact]
    public void LockingThePcNowAndThenDoesNotStartTheTwoMinutesAfresh()
    {
        _worker.RunTick(5);
        Pass(100, window: false); // 1 minute 40 seconds at the PC without the window
        _host.SessionList[0] = _host.SessionList[0] with { Locked = true };
        Pass(60, window: false);  // Win+L for a minute: not counted, not forgotten
        _host.SessionList[0] = _host.SessionList[0] with { Locked = false };
        Pass(15, window: false);
        Assert.Empty(WindowAlerts()); // 1 minute 55 seconds at the PC
        Pass(5, window: false);
        Assert.Single(WindowAlerts());
    }

    [Fact]
    public void EachChildIsToldOfOnTheirOwnAndAnAdministratorChildsAlertDoesNotHideThisOne()
    {
        const string Ben = "S-1-5-21-6";
        _store.Update(s => s with { Links = s.Links.Append(new ChildLink("ben", "Ben", Ben, 60, BedtimeOn: false)).ToList() });
        _host.AccountList.Add(new WinAccount("Ben", Ben, true)); // an administrator: the parent hears of that once a day too
        _host.SessionList.Add(new UserSession(Session + 1, "Ben", "PC", Ben, Active: true));
        _worker.RunTick(5);
        Pass(120, window: true); // Kai's window answers, Ben's does not
        var problems = AlertsSent().Where(a => a.Kind == AlertKinds.Problem).ToList();
        Assert.Equal(new[] { (Ben, (string?)ProblemDetails.AdminChild), (Ben, (string?)ProblemDetails.Window) }, problems.Select(a => (a.ChildSid, a.Detail)));
        Assert.Equal((0, 1), (WindowEvents(Kai, Day), WindowEvents(Ben, Day)));
    }

    [Fact]
    public void AfterTheServiceStartedAgainTheSameDayIsNotToldTwice()
    {
        _worker.RunTick(5);
        Pass(120, window: false);
        Assert.Single(WindowAlerts());
        _activity.Flush(); // the service ends: what the day's report holds is on disk
        var alerts = new Alerts();
        var restarted = new RulesWorker(NullLogger<RulesWorker>.Instance, _host, _store, _usage, new ChildSessions(), new ActivityStore(), alerts);
        for (var s = 0; s <= 300; s += 5) { _host.Now = _host.Now.AddSeconds(5); restarted.RunTick(5); }
        Assert.False(alerts.Reader.TryRead(out _)); // the day's report says it already
    }

    [Fact]
    public void AReportFileThatCannotBeWrittenDoesNotKeepTheAlertBack()
    {
        // The report's file cannot be written: a folder stands where its temporary file goes. Kai has two sessions;
        // the pass for the first ends where the time is counted, the pass for the second goes on to the window.
        Directory.CreateDirectory(Path.Combine(_dir, "activity.json.tmp"));
        _host.SessionList.Add(new UserSession(Session + 1, "Kai", "PC", Kai, Active: true));
        _worker.RunTick(5);
        Pass(300, window: false);
        Assert.Single(WindowAlerts()); // told, and only once: the row is kept in memory
        Assert.Equal(1, WindowEvents(Kai, Day));
    }

    [Fact]
    public void TheOlderSettingsWindowNamesAWindowKeptFromRunningToo()
    {
        var window = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "SettingsUi.cs"));
        Assert.Contains("if (E(ActivityEvents.WindowMissing) > 0) notes.Add(", window);
    }

    [Fact]
    public void ThePhoneCannotChangeTheSignOutMinutesButThePcWindowCan()
    {
        var phone = new CommandHandler(_store, () => _host.AccountList, _usage.Get, () => T0);
        Assert.Equal("pc-only", phone.Handle("""{"type":"set-options","signOutAfterMinutes":0}""")["error"]!.GetValue<string>());
        Assert.Null(_store.Load().SignOutAfterMinutes);
        Assert.Equal(10, phone.Handle("""{"type":"get-state"}""")["signOutAfterMinutes"]!.GetValue<int>());

        var pc = new CommandHandler(_store, () => _host.AccountList, _usage.Get, () => T0, pcWindow: true);
        Assert.Equal(30, pc.Handle("""{"type":"set-options","signOutAfterMinutes":30}""")["signOutAfterMinutes"]!.GetValue<int>());
        Assert.Equal("error", pc.Handle("""{"type":"set-options","signOutAfterMinutes":-1}""")["type"]!.GetValue<string>());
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
