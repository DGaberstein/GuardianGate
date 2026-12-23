namespace GuardianGate.Service;

// The service loop. Every 30 seconds it counts active time for linked child accounts and
// disconnects the session when the rules say time is up. Settings are re-read each tick,
// so a change saved by the parent takes effect within half a minute.
public class RulesWorker : BackgroundService
{
    private const int TickSeconds = 30;
    private readonly ILogger<RulesWorker> _log;
    private readonly AccountService _accounts;
    private readonly SettingsStore _settings;
    private readonly UsageStore _usage = new();
    private readonly Dictionary<string, string> _appliedWeb = new();
    private readonly HashSet<string> _adminWarned = new();
    private string? _timeZone;

    public RulesWorker(ILogger<RulesWorker> log, AccountService accounts, SettingsStore settings)
    {
        _log = log; _accounts = accounts; _settings = settings;
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        _log.LogInformation("GuardianGate service started");
        try
        {
            SystemHardening.Apply();
            _log.LogInformation("Safe Mode protection and time zone lock are in place");
        }
        catch (Exception ex) { _log.LogError(ex, "Could not apply Safe Mode protection or the time zone lock"); }

        while (!stop.IsCancellationRequested)
        {
            try { Tick(DateTime.Now); }
            catch (Exception ex) { _log.LogError(ex, "Tick failed, will try again"); }
            await Task.Delay(TimeSpan.FromSeconds(TickSeconds), stop);
        }
    }

    private void Tick(DateTime now)
    {
        // The time zone should not change now that standard users lack the right. If it does, log it.
        TimeZoneInfo.ClearCachedData();
        var zone = TimeZoneInfo.Local.Id;
        if (_timeZone != null && _timeZone != zone)
            _log.LogWarning("TAMPER CHECK: time zone changed from {Old} to {New}", _timeZone, zone);
        _timeZone = zone;
        now = DateTime.Now;

        var settings = _settings.Load();
        var day = DateOnly.FromDateTime(now);
        var accounts = _accounts.ListAccounts();
        var sessions = SessionApi.List();

        // An unlinked child gets their browser rules removed.
        foreach (var sid in _appliedWeb.Keys.Where(k => settings.Links.All(l => l.Sid != k)).ToList())
        { WebFilterApplier.Apply(sid, null); _appliedWeb.Remove(sid); }

        foreach (var link in settings.Links)
        {
            var acct = accounts.FirstOrDefault(a => a.Sid == link.Sid);
            if (acct == null) { _log.LogWarning("Linked account for {Child} no longer exists", link.ChildName); continue; }
            // Warn once per service run, not every tick.
            if (acct.IsAdministrator && _adminWarned.Add(link.Sid))
                _log.LogWarning("TAMPER RISK: {Child} is an administrator, protection is not reliable", link.ChildName);
            if (!acct.IsAdministrator) _adminWarned.Remove(link.Sid);

            // Browser rules are written into the child's own registry hive, which exists while they are signed in.
            // Only rewritten when the settings changed, so the browser never sees a gap in the block list.
            if (sessions.Any(s => s.Sid == link.Sid))
            {
                var key = System.Text.Json.JsonSerializer.Serialize(link.Web);
                if (!_appliedWeb.TryGetValue(link.Sid, out var last) || last != key)
                    if (WebFilterApplier.Apply(link.Sid, link.Web)) _appliedWeb[link.Sid] = key;
            }

            foreach (var session in sessions.Where(s => s.Sid == link.Sid))
            {
                var used = _usage.Get(link.Sid, day);
                if (RuleEngine.CountsAsUse(session)) used = _usage.Add(link.Sid, day, TickSeconds);

                var verdict = RuleEngine.Evaluate(link, used, now);
                if (verdict == Verdict.Allowed) continue;

                _log.LogInformation("Ending session {Id} for {Child}: {Verdict}", session.Id, link.ChildName, verdict);
                SessionApi.Disconnect(session.Id);
            }
        }
    }
}
