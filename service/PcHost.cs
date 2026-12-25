namespace GuardianGate.Service;

// Everything the rules loop asks of Windows. The service uses WindowsPcHost; the tests use a fake one with
// their own clock and sessions, so the loop itself (RulesWorker.RunTick) can be checked without a real PC.
public interface IPcHost
{
    DateTime Now { get; }
    List<WinAccount> Accounts();
    List<UserSession> Sessions();
    void Disconnect(int sessionId);
    void Logoff(int sessionId);
    void StartChildWindow(int sessionId);
    // False when the child's registry is not loaded yet, so the loop tries again on the next tick.
    bool ApplyWeb(string sid, WebFilterSettings? settings);
    // The changes made, for the log.
    List<string> ApplyDns(string? level);
    void Harden();
    // Writes a problem report (CrashLog) the parent finds under Protection.
    void ProblemReport(Exception ex, string where);
}

public class WindowsPcHost : IPcHost
{
    private readonly AccountService _accounts;

    public WindowsPcHost(AccountService accounts) { _accounts = accounts; }

    public DateTime Now => DateTime.Now;
    public List<WinAccount> Accounts() => _accounts.ListAccounts();
    public List<UserSession> Sessions() => SessionApi.List();
    public void Disconnect(int sessionId) => SessionApi.Disconnect(sessionId);
    public void Logoff(int sessionId) => SessionApi.Logoff(sessionId);

    public void StartChildWindow(int sessionId)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("the program path is not known");
        SessionLauncher.Start(sessionId, exe, RulesWorker.ChildWindowArgument);
    }

    public bool ApplyWeb(string sid, WebFilterSettings? settings) => WebFilterApplier.Apply(sid, settings);
    public List<string> ApplyDns(string? level) => DnsFilter.Apply(level);
    public void Harden() => SystemHardening.Apply();
    public void ProblemReport(Exception ex, string where) => CrashLog.Write(ex, where);
}
