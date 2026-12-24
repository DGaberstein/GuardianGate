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
    public void IssueLinkGoesToTheProjectsNewIssuePage()
    {
        Assert.Equal("https://github.com/DGaberstein/GuardianGate/issues/new/choose", CrashLog.IssueUrl);
    }
}
