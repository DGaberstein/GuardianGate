using System.Diagnostics;

namespace GuardianGate.Service;

// The service loop. Every 5 seconds it counts active time for linked child accounts, keeps the small
// GuardianGate window running in each child's session, and enforces the rules. When time is up the window
// shows the "time is up" screen, where a parent can unlock with their password. If no parent comes within
// a few minutes, or the screen is closed or pushed aside, the child is signed out to the sign-in screen.
public class RulesWorker : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan AccountRefresh = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RelaunchPause = TimeSpan.FromSeconds(20);
    public const string ChildWindowArgument = "--child-window";

    private readonly ILogger<RulesWorker> _log;
    private readonly IPcHost _host;
    private readonly SettingsStore _settings;
    private readonly UsageStore _usage;
    private readonly ChildSessions _children;
    private readonly ActivityStore _activity;
    private readonly Alerts _alerts;
    private readonly LiveNow _live;
    // Browser rules last written per child (settings as JSON), kept in applied-web.json so a child unlinked while
    // the service was not running still gets the rules removed. Checked again every 5 minutes.
    private Dictionary<string, string>? _appliedWeb;
    private readonly Dictionary<string, DateTime> _webChecked = new();
    public static readonly TimeSpan WebEvery = TimeSpan.FromMinutes(5);
    // Safe Mode protection and the time zone lock are put back every 10 minutes, in case something removed them.
    public static readonly TimeSpan HardenEvery = TimeSpan.FromMinutes(10);
    private DateTime _hardened = DateTime.MinValue;
    private bool _hardenedOnce;
    // The last known local time (clock.json), against a clock set back (ClockGuard).
    private DateTime? _lastKnown;
    private bool _clockLoaded, _clockWarned;
    private bool _clockNoteDue; // the clock went back and the report does not say so yet
    private int _clockTicks;
    private readonly HashSet<string> _adminWarned = new();
    private readonly HashSet<int> _launchFailedLogged = new();
    private List<WinAccount> _accountCache = new();
    private DateTime _accountsLoaded = DateTime.MinValue;
    private string? _timeZone;
    private DateTime _dnsChecked = DateTime.MinValue;
    private DateTime _heartbeat = DateTime.MinValue;
    private DateTime _folderNoteChecked = DateTime.MinValue; // folder-note.json is read every 10 minutes
    private static readonly TimeSpan ProblemEvery = TimeSpan.FromHours(1);
    private DateTime _problemTold = DateTime.MinValue;
    private readonly HashSet<string> _childProblems = new();
    private DateOnly _childProblemDay;
    private readonly Stopwatch _sinceLastTick = new();

    public RulesWorker(ILogger<RulesWorker> log, IPcHost host, SettingsStore settings, UsageStore usage, ChildSessions children, ActivityStore activity, Alerts alerts,
        LiveNow? live = null)
    {
        _live = live ?? new LiveNow();
        _alerts = alerts;
        _log = log; _host = host; _settings = settings; _usage = usage; _children = children; _activity = activity;
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        _log.LogInformation("GuardianGate service started");
        _sinceLastTick.Start();
        try
        {
            while (!stop.IsCancellationRequested)
            {
                // Real time since the last tick, so a slow tick does not lose time. A long gap (sleep, hibernate) is not counted.
                var elapsed = (int)Math.Round(_sinceLastTick.Elapsed.TotalSeconds);
                _sinceLastTick.Restart();
                try { RunTick(Math.Clamp(elapsed, 0, 15)); }
                catch (Exception ex) { _log.LogError(ex, "Tick failed, will try again"); }
                // Shows an update that this version runs (Updater.SelfUpdate rolls back without it).
                if (DateTime.UtcNow - _heartbeat >= UpdateHealth.Every)
                {
                    _heartbeat = DateTime.UtcNow;
                    try { UpdateHealth.Write(SetupActions.Version); }
                    catch (Exception ex) { _log.LogWarning("Could not write the heartbeat: {Msg}", ex.Message); }
                }
                await Task.Delay(Tick, stop);
            }
        }
        finally { try { _usage.Flush(); } catch { } try { _activity.Flush(); } catch { } }
    }

    // One pass of the rules. elapsed: seconds since the last pass (0 to 15).
    internal void RunTick(int elapsed)
    {
        // The time zone should not change now that standard users lack the right. If it does, log it.
        TimeZoneInfo.ClearCachedData();
        var zone = TimeZoneInfo.Local.Id;
        if (_timeZone != null && _timeZone != zone)
            _log.LogWarning("TAMPER CHECK: time zone changed from {Old} to {New}", _timeZone, zone);
        _timeZone = zone;
        var now = _host.Now;

        if (now - _hardened >= HardenEvery || now < _hardened)
        {
            _hardened = now;
            try
            {
                _host.Harden();
                if (!_hardenedOnce) _log.LogInformation("Safe Mode protection and time zone lock are in place");
                _hardenedOnce = true;
            }
            catch (Exception ex) { _log.LogError(ex, "Could not apply Safe Mode protection or the time zone lock"); }
        }

        if (!_clockLoaded) { _lastKnown = LoadClock(); _clockLoaded = true; }
        var wentBack = ClockGuard.WentBack(now, _lastKnown);
        if (wentBack && !_clockWarned)
        {
            _log.LogWarning("TAMPER CHECK: clock went back from {Known} to {Now}; the rules keep the day of {Known}", _lastKnown, now, _lastKnown);
            _alerts.Raise(AlertKinds.Problem, "", ProblemDetails.Clock, oncePerDay: false);
            _clockNoteDue = true;
        }
        _clockWarned = wentBack;
        var day = ClockGuard.Day(now, _lastKnown);
        _lastKnown = ClockGuard.Next(now, _lastKnown, elapsed);
        if (_clockTicks++ % 12 == 0) SaveClock(_lastKnown.Value); // about once a minute

        // The data folder was taken back from another owner (FolderNote): whoever owned it could have changed the
        // paired phones or the parent PIN, so the parent is told once a day for a week.
        if (DateTime.UtcNow - _folderNoteChecked >= TimeSpan.FromMinutes(10))
        {
            _folderNoteChecked = DateTime.UtcNow;
            FolderNote.UnpairIfStillDue();
            if (FolderNote.Read() is { How: "taken-back" } note && note.Fresh(DateTime.UtcNow))
                _alerts.Raise(AlertKinds.Problem, "", ProblemDetails.Folder, onceKey: ProblemDetails.Folder);
        }

        FamilySettings settings;
        try { settings = _settings.Load(); }
        catch (InvalidDataException ex)
        {
            // Nothing readable and nothing from before (SettingsStore.Load): tell the parent, at most once an hour.
            if (now - _problemTold >= ProblemEvery)
            {
                _problemTold = now;
                _log.LogError(ex, "The settings cannot be read, no rules apply");
                _host.ProblemReport(ex, "rules: settings unreadable");
                _alerts.Raise(AlertKinds.Problem, "", "settings", oncePerDay: false);
            }
            return;
        }
        if (DateTime.UtcNow - _accountsLoaded > AccountRefresh || settings.Links.Any(l => _accountCache.All(a => a.Sid != l.Sid)))
        {
            _accountCache = _host.Accounts();
            _accountsLoaded = DateTime.UtcNow;
        }
        var sessions = _host.Sessions();

        // A clock set back is in the report too, on the day the rules keep: for the children signed in at that
        // moment, and for every child when none is (it can be done from another account, or before anyone signs in).
        if (_clockNoteDue)
        {
            _clockNoteDue = false;
            var there = settings.Links.Where(l => sessions.Any(s => s.Sid == l.Sid)).ToList();
            foreach (var child in there.Count > 0 ? there : settings.Links) _activity.AddEvent(child.Sid, day, ActivityEvents.ClockBack);
        }

        if (DateTime.UtcNow - _dnsChecked > TimeSpan.FromMinutes(1))
        {
            _dnsChecked = DateTime.UtcNow;
            try { foreach (var c in _host.ApplyDns(settings.DnsFilter)) _log.LogInformation("Web filter for the whole PC: {Change}", c); }
            catch (Exception ex) { _log.LogWarning("Could not apply the whole-PC web filter: {Msg}", ex.Message); }
        }

        // Forget sessions that no longer exist.
        foreach (var gone in _children.BlockedSince.Keys.Where(id => sessions.All(s => s.Id != id)).ToList()) _children.Unblocked(gone);
        foreach (var gone in _children.WaitingSince.Keys.Where(id => sessions.All(s => s.Id != id)).ToList()) _children.WaitingSince.TryRemove(gone, out _);
        foreach (var gone in _children.SilentSeconds.Keys.Where(id => sessions.All(s => s.Id != id)).ToList()) _children.SilentSeconds.TryRemove(gone, out _);

        // For the parent's Today page: who is signed in, who is at the PC (not behind the lock screen or the sign-in
        // screen), and the name of the app in front, unless the parent turned that off.
        var live = new Dictionary<string, LiveChild>();
        foreach (var link in settings.Links)
        {
            var own = sessions.Where(s => s.Sid == link.Sid).ToList();
            var atPc = own.FirstOrDefault(RuleEngine.CountsAsUse);
            var app = atPc != null && settings.ShowAppNow != false ? _children.CurrentApp(atPc.Id, link.Sid, now) : null;
            live[link.Sid] = new LiveChild(own.Count > 0, atPc != null, app);
        }
        _live.Set(live, now.ToUniversalTime());

        // An unlinked child gets their browser rules removed (when their registry is loaded, so maybe later).
        var applied = _appliedWeb ??= LoadAppliedWeb();
        foreach (var sid in applied.Keys.Where(k => settings.Links.All(l => l.Sid != k)).ToList())
        {
            try { if (_host.ApplyWeb(sid, null)) { applied.Remove(sid); _webChecked.Remove(sid); SaveAppliedWeb(); } }
            catch (Exception ex) { _log.LogWarning("Could not remove the browser rules of an unlinked child: {Msg}", ex.Message); }
        }

        foreach (var link in settings.Links)
        {
            var acct = _accountCache.FirstOrDefault(a => a.Sid == link.Sid);
            if (acct == null) { _log.LogWarning("Linked account for {Child} no longer exists", link.ChildName); continue; }
            // Warn once per service run, not every tick. The parent hears it once a day (Alerts.Raise).
            if (acct.IsAdministrator && _adminWarned.Add(link.Sid))
                _log.LogWarning("TAMPER RISK: {Child} is an administrator, protection is not reliable", link.ChildName);
            if (acct.IsAdministrator) _alerts.Raise(AlertKinds.Problem, link.Sid, ProblemDetails.AdminChild);
            if (!acct.IsAdministrator) _adminWarned.Remove(link.Sid);

            // Browser rules are written into the child's own registry hive, which exists while they are signed in.
            // Applied when the settings changed and checked again every 5 minutes; the registry is only rewritten
            // when it differs (WebFilterPolicy.Same), so the browser never sees a gap in the block list.
            // A problem with one child is reported and the others are still checked in this round.
            if (sessions.Any(s => s.Sid == link.Sid))
            {
                try
                {
                    var key = System.Text.Json.JsonSerializer.Serialize(link.Web);
                    var changed = !applied.TryGetValue(link.Sid, out var last) || last != key;
                    var due = !_webChecked.TryGetValue(link.Sid, out var checkedAt) || now - checkedAt >= WebEvery || now < checkedAt;
                    if ((changed || due) && _host.ApplyWeb(link.Sid, link.Web))
                    {
                        _webChecked[link.Sid] = now;
                        if (changed) { applied[link.Sid] = key; SaveAppliedWeb(); }
                    }
                }
                catch (Exception ex) { ChildProblem(link, day, ex, "web rules"); }
            }

            // Time counts once per child and tick, also when the child has two sessions open at once.
            var counted = false;
            foreach (var session in sessions.Where(s => s.Sid == link.Sid))
            {
                try { Enforce(link, session, day, now, elapsed, ChildSessions.SignOutAfterMinutes(settings), ref counted); }
                catch (Exception ex) { ChildProblem(link, day, ex, "rules"); }
            }
        }
    }

    private record ClockNote(DateTime LastKnown);
    private static string ClockPath => Path.Combine(ProtectedFolder.Dir, "clock.json");

    private static DateTime? LoadClock()
    {
        try { return AtomicFile.ReadJson<ClockNote>(ClockPath)?.LastKnown; }
        catch (Exception) { return null; }
    }

    private void SaveClock(DateTime lastKnown)
    {
        try { ProtectedFolder.Ensure(); AtomicFile.Write(ClockPath, System.Text.Json.JsonSerializer.Serialize(new ClockNote(lastKnown))); }
        catch (Exception ex) { _log.LogWarning("Could not save the last known time: {Msg}", ex.Message); }
    }

    private static string AppliedWebPath => Path.Combine(ProtectedFolder.Dir, "applied-web.json");

    private static Dictionary<string, string> LoadAppliedWeb()
    {
        try { return AtomicFile.ReadJson<Dictionary<string, string>>(AppliedWebPath) ?? new(); }
        catch (Exception) { return new(); }
    }

    private void SaveAppliedWeb()
    {
        try
        {
            ProtectedFolder.Ensure();
            AtomicFile.Write(AppliedWebPath, System.Text.Json.JsonSerializer.Serialize(_appliedWeb));
        }
        catch (Exception ex) { _log.LogWarning("Could not save the applied browser rules: {Msg}", ex.Message); }
    }

    // Logged and reported once per child and day, so a lasting problem does not fill the log every 5 seconds.
    private void ChildProblem(ChildLink link, DateOnly day, Exception ex, string where)
    {
        if (_childProblemDay != day) { _childProblems.Clear(); _childProblemDay = day; }
        if (!_childProblems.Add(link.Sid)) return;
        _log.LogError(ex, "Could not apply the {Where} for {Child}, the other children are still checked", where, link.ChildName);
        _host.ProblemReport(ex, where + " for one child");
    }

    private void Enforce(ChildLink link, UserSession session, DateOnly day, DateTime now, int elapsed, int signOutAfter, ref bool counted)
    {
        var used = _usage.Get(link.Sid, day);
        var app = _children.CurrentApp(session.Id, link.Sid, now);
        // Time only counts while the PC is allowed: the minutes on the "time is up" screen are not use.
        if (!counted && RuleEngine.CountsAsUse(session) && RuleEngine.Evaluate(link, used, now) == Verdict.Allowed)
        {
            counted = true;
            used = _usage.Add(link.Sid, day, elapsed);
            _activity.AddApp(link.Sid, day, app ?? "Unknown", elapsed);
        }
        // The website rules only work in Edge and Chrome: the parent hears once a day when another browser is used.
        if (link.Web?.On == true && WebFilterPolicy.IsOtherBrowser(app)) _alerts.Raise(AlertKinds.OtherBrowser, link.Sid, app);

        if (!session.Active)
        {
            _children.Unblocked(session.Id); // signed out to the sign-in screen: a fresh wait when they come back
            // Still blocked behind the sign-in screen: after the set minutes the session is really signed out.
            if (RuleEngine.Evaluate(link, used, now) == Verdict.Allowed) { _children.WaitingSince.TryRemove(session.Id, out _); return; }
            var since = _children.WaitingSince.GetOrAdd(session.Id, now);
            if (!ChildSessions.ShouldLogOff(since, now, signOutAfter)) return;
            _log.LogInformation("Signing out session {Id} for {Child} after {Minutes} minutes", session.Id, link.ChildName, signOutAfter);
            _host.Logoff(session.Id);
            _activity.AddEvent(link.Sid, day, ActivityEvents.SignedOut);
            _children.WaitingSince.TryRemove(session.Id, out _);
            return;
        }
        _children.WaitingSince.TryRemove(session.Id, out _);
        if (!session.Locked) EnsureChildWindow(session, link);
        if (_children.WindowMissing(session.Id, link.Sid, now, elapsed, atPc: !session.Locked)) WindowKeptFromRunning(link, session, day);

        var verdict = RuleEngine.Evaluate(link, used, now);
        if (verdict == Verdict.Allowed) { _children.Unblocked(session.Id); return; }
        if (!_children.BlockedSince.ContainsKey(session.Id) && verdict != Verdict.Locked)
            _alerts.Raise(verdict == Verdict.Bedtime ? AlertKinds.Bedtime : AlertKinds.TimeUp, link.Sid, onceKey: AlertKey(link, day));
        // After two rounds on the notice today the parent wait is short (ChildSessions.ParentWaitFor).
        if (_children.KeepWhileBlocked(session.Id, link.Sid, now, RoundsToday(link.Sid, day))) return;

        var reason = _children.SignOutReason(session.Id, link.Sid, now);
        _activity.AddEvent(link.Sid, day, reason);
        if (reason == ActivityEvents.ScreenClosed) _alerts.Raise(AlertKinds.GotAround, link.Sid);
        _log.LogInformation("Ending session {Id} for {Child}: {Verdict} ({Reason})", session.Id, link.ChildName, verdict, reason);
        _host.Disconnect(session.Id);
        _children.Unblocked(session.Id);
    }

    // The once-a-day key of the time-up and bedtime alerts: the day's limit with extra time. More time given after the
    // first alert gives a new key, so the parent hears again when that time is up too.
    internal static string AlertKey(ChildLink link, DateOnly day) => RuleEngine.LimitMinutes(link, day).ToString();

    // Times the child was sent to the sign-in screen today, whether the wait ran out or the notice was got around.
    private int RoundsToday(string sid, DateOnly day)
    {
        var events = _activity.Get(sid, day)?.Events;
        return events == null ? 0 : events.GetValueOrDefault(ActivityEvents.TimeUp) + events.GetValueOrDefault(ActivityEvents.ScreenClosed);
    }

    // GuardianGate's window on the child's screen has not answered for two minutes, although it is started again and
    // again: it is ended each time, held still, or another program has taken its place. The rules hold without it
    // (the time is counted here, and a blocked child without the notice goes to the sign-in screen), but the child
    // gets no notes before the end and the report gets no app names. The parent hears it and the day's report says
    // it, once per child and day. The report is what remembers that, also when the service has started again.
    // The alert goes out first: the report keeps the row in memory even when its file cannot be written just then.
    private void WindowKeptFromRunning(ChildLink link, UserSession session, DateOnly day)
    {
        if (_activity.Get(link.Sid, day)?.Events.ContainsKey(ActivityEvents.WindowMissing) == true) return;
        _log.LogWarning("TAMPER CHECK: the child's window is not running in session {Id}", session.Id);
        _alerts.Raise(AlertKinds.Problem, link.Sid, ProblemDetails.Window, oncePerDay: false);
        _activity.AddEvent(link.Sid, day, ActivityEvents.WindowMissing);
    }

    // Starts the window in the child's session when it is not running (first sign-in, or it was closed).
    private void EnsureChildWindow(UserSession session, ChildLink link)
    {
        var now = _host.Now;
        if (_children.HelperAlive(session.Id, link.Sid, now)) return;
        if (_children.LastLaunch.TryGetValue(session.Id, out var last) && now - last < RelaunchPause) return;
        _children.LastLaunch[session.Id] = now;
        try
        {
            _host.StartChildWindow(session.Id);
            _launchFailedLogged.Remove(session.Id);
        }
        catch (Exception ex)
        {
            // Not running as a service (for example a test run): there is no user token to start with.
            if (_launchFailedLogged.Add(session.Id))
                _log.LogWarning("Could not start the child window for {Child}: {Msg}", link.ChildName, ex.Message);
        }
    }
}
