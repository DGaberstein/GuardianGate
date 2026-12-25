using GuardianGate.Service;
using Xunit;

public class UpdaterTests
{
    private const string Rel = "https://github.com/DGaberstein/GuardianGate/releases/download/v0.6.0/";

    private static string Json(string tag, bool pre = false, string host = Rel) =>
        "{\"tag_name\":\"" + tag + "\",\"draft\":false,\"prerelease\":" + (pre ? "true" : "false") + ",\"assets\":[" +
        "{\"name\":\"GuardianGate-Setup.exe\",\"browser_download_url\":\"" + host + "GuardianGate-Setup.exe\"}," +
        "{\"name\":\"GuardianGate-Setup.exe.sha256\",\"browser_download_url\":\"" + host + "GuardianGate-Setup.exe.sha256\"}]}";

    [Fact]
    public void ReadsANewerRelease()
    {
        var r = Updater.ParseRelease(Json("v0.6.0"))!;
        Assert.Equal(new Version(0, 6, 0), r.Version);
        Assert.Equal(Rel + "GuardianGate-Setup.exe", r.ExeUrl);
        Assert.True(Updater.IsNewer(r.Version, "0.5.0"));
        Assert.False(Updater.IsNewer(r.Version, "0.6.0"));
        Assert.False(Updater.IsNewer(r.Version, "0.7.1"));
    }

    [Fact]
    public void ThisBuildIsAboveTheOlderReleases()
    {
        // PCs still on the 0.4.0 or 0.5.0 builds must see this version as an update.
        Assert.Equal("0.6.0", SetupActions.Version);
        var current = Version.Parse(SetupActions.Version);
        Assert.True(Updater.IsNewer(current, "0.5.0"));
        Assert.True(Updater.IsNewer(current, "0.4.0"));
        Assert.False(Updater.IsNewer(current, "0.6.0"));
    }

    [Fact]
    public void IgnoresPrereleasesAndOtherPlaces()
    {
        Assert.Null(Updater.ParseRelease(Json("v0.6.0", pre: true)));
        Assert.Null(Updater.ParseRelease(Json("v0.6.0", host: "https://evil.example/")));
        Assert.Null(Updater.ParseRelease(Json("v0.6.0", host: "https://github.com/someone/else/releases/download/v0.6.0/")));
        Assert.False(Updater.TrustedUrl("http://github.com/DGaberstein/GuardianGate/releases/download/v1/x.exe"));
    }

    [Fact]
    public void ReadsTheChecksumFile()
    {
        var h = new string('a', 64);
        Assert.Equal(h, Updater.ParseSha(h.ToUpperInvariant() + "  GuardianGate-Setup.exe"));
        Assert.Equal(h, Updater.ParseSha(h + "\n"));
        Assert.Null(Updater.ParseSha("not a hash"));
    }
}
