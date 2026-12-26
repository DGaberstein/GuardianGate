using GuardianGate.Service;
using Xunit;

public class CrashLogTests
{
    [Fact]
    public void ReportHasVersionPartAndError()
    {
        Exception ex;
        try { throw new InvalidOperationException("boom"); } catch (Exception e) { ex = e; }
        var text = CrashLog.Format(ex, "settings", "window", new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc));
        Assert.Contains("GuardianGate problem report", text);
        Assert.Contains("Part: settings (window)", text);
        Assert.Contains("Time (UTC): 2026-12-24 10:00:00", text);
        Assert.Contains("InvalidOperationException: boom", text);
    }

    [Fact]
    public void NamesAndProfileFolderAreTakenOut()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var text = CrashLog.Redact($@"at {profile}\src\x.cs user {Environment.UserName} on {Environment.MachineName}");
        Assert.DoesNotContain(profile, text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("%USERPROFILE%", text);
        if (Environment.UserName.Length >= 3) Assert.DoesNotContain(" " + Environment.UserName + " ", text, StringComparison.OrdinalIgnoreCase);
        if (Environment.MachineName.Length >= 3) Assert.Contains("<pc>", text);
    }

    [Fact]
    public void EveryAccountAndChildNameIsTakenOut()
    {
        var text = CrashLog.Redact(@"at C:\Users\Mia\x.cs for Mia, Anna Maria and Jo (Kid) failed; Miami stays", new[] { "Mia", "Anna Maria", "Anna", "Jo (Kid)", null, "x" });
        Assert.DoesNotContain("Mia,", text);
        Assert.DoesNotContain(@"\Mia\", text);
        Assert.DoesNotContain("Anna", text);
        Assert.DoesNotContain("Jo (Kid)", text);
        Assert.Contains("Miami stays", text); // whole words only
        Assert.Contains("<name>, <name> and <name> failed", text);
    }

    [Fact]
    public void ReportsUseTheNameSource()
    {
        var before = CrashLog.NameSource;
        try
        {
            CrashLog.NameSource = () => new[] { "Zoltan" };
            Assert.Equal("child <name> here", CrashLog.Redact("child Zoltan here"));
            CrashLog.NameSource = () => throw new InvalidOperationException("no accounts");
            Assert.Equal("child Zoltan here", CrashLog.Redact("child Zoltan here")); // a broken source never stops the report
        }
        finally { CrashLog.NameSource = before; }
    }
    [Fact]
    public void IssueLinkGoesToTheProjectsNewIssuePage()
    {
        Assert.Equal("https://github.com/DGaberstein/GuardianGate/issues/new/choose", CrashLog.IssueUrl);
    }
}

// The phone gets no raw error text from the PC (paths and names can be in it); a problem report is written instead.
[Collection("data-dir")]
public class CommandProblemTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-problem-" + Guid.NewGuid().ToString("N"));
    public CommandProblemTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void AnUnexpectedErrorTellsThePhoneOnlyThatAReportWasWritten()
    {
        var reports = new List<string>();
        var h = new CommandHandler(new SettingsStore(), () => throw new IOException(@"C:\Users\Mia\secret.txt is in use"), (_, _) => 0,
            problem: (ex, where) => reports.Add(where + ": " + ex.Message));
        var r = h.Handle("""{"type":"list-accounts","reqId":7}""");
        Assert.Equal("error", r["type"]!.GetValue<string>());
        Assert.Equal("pc-problem", r["error"]!.GetValue<string>());
        Assert.DoesNotContain("Mia", r.ToJsonString());
        Assert.Equal(7, r["reqId"]!.GetValue<int>());
        Assert.Single(reports);
    }
}