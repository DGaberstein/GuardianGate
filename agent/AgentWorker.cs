namespace GuardianGate.Agent;

// The service loop. Every 30 seconds it counts active time for linked child accounts and
// disconnects the session when the rules say time is up. Settings are re-read each tick,
// so a change saved by the parent takes effect within half a minute.
public class AgentWorker : BackgroundService
{
    private const int TickSeconds = 30;
    private readonly ILogger<AgentWorker> _log;
    private readonly AccountService _accounts;
    private readonly SettingsStore _settings;
    private readonly UsageStore _usage = new();

    public AgentWorker(ILogger<AgentWorker> log, AccountService accounts, SettingsStore settings)
    {
        _log = log; _accounts = accounts; _settings = settings;
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        _log.LogInformation("GuardianGate agent started");
        while (!stop.IsCancellationRequested)
        {
            try { Tick(DateTime.Now); }
            catch (Exception ex) { _log.LogError(ex, "Tick failed, will try again"); }
            await Task.Delay(TimeSpan.FromSeconds(TickSeconds), stop);
        }
    }

    private void Tick(DateTime now)
    {
        var settings = _settings.Load();
        if (settings.Links.Count == 0) return;
        var day = DateOnly.FromDateTime(now);
        var accounts = _accounts.ListAccounts();
        var sessions = SessionApi.List();

        foreach (var link in settings.Links)
        {
            var acct = accounts.FirstOrDefault(a => a.Sid == link.Sid);
            if (acct == null) { _log.LogWarning("Linked account for {Child} no longer exists", link.ChildName); continue; }
            if (acct.IsAdministrator)
                _log.LogWarning("TAMPER RISK: {Child} is an administrator, protection is not reliable", link.ChildName);

            foreach (var session in sessions.Where(s => s.Sid == link.Sid))
            {
                var used = _usage.Get(link.Sid, day);
                if (session.Active) used = _usage.Add(link.Sid, day, TickSeconds);

                var verdict = RuleEngine.Evaluate(link, used, now);
                if (verdict == Verdict.Allowed) continue;

                _log.LogInformation("Ending session {Id} for {Child}: {Verdict}", session.Id, link.ChildName, verdict);
                SessionApi.Disconnect(session.Id);
            }
        }
    }
}
