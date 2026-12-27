using GuardianGate.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

// No error may end one of the service's loops: the whole service would stop, and Windows does not start a service
// again that stopped by itself. The look for updates read the settings outside its own catch.
[Collection("data-dir")]
public class UpdaterLoopTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-update-" + Guid.NewGuid().ToString("N"));

    public UpdaterLoopTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void ALookForUpdatesThatCannotReadTheSettingsEndsWithoutAnError()
    {
        Directory.CreateDirectory(_dir);
        foreach (var file in new[] { "settings.json", "settings.json.bak", "settings.good.json" }) File.WriteAllText(Path.Combine(_dir, file), "garbage");
        var store = new SettingsStore();
        Assert.Throws<InvalidDataException>(() => store.Load()); // what the rules tell the parent about, once an hour
        var look = new Updater(NullLogger<Updater>.Instance, store).Round(CancellationToken.None);
        Assert.True(look.IsCompletedSuccessfully); // ended at once: no error left it, and nothing was asked of GitHub
    }

    [Fact]
    public void WithUpdatesTurnedOffNothingIsLookedFor()
    {
        new SettingsStore().Save(new FamilySettings(new()) { AutoUpdate = false });
        var look = new Updater(NullLogger<Updater>.Instance, new SettingsStore()).Round(CancellationToken.None);
        Assert.True(look.IsCompletedSuccessfully); // ended at once: no request was made
    }
}

public class UpdaterTests
{
    private const string Rel = "https://github.com/DGaberstein/GuardianGate/releases/download/v0.6.0/";

    private static string Json(string tag, bool pre = false, string host = Rel, bool sig = true, bool draft = false) =>
        "{\"tag_name\":\"" + tag + "\",\"draft\":" + (draft ? "true" : "false") + ",\"prerelease\":" + (pre ? "true" : "false") + ",\"assets\":[" +
        "{\"name\":\"GuardianGate-Setup.exe\",\"browser_download_url\":\"" + host + "GuardianGate-Setup.exe\"}," +
        (sig ? "{\"name\":\"GuardianGate-Setup.exe.sig\",\"browser_download_url\":\"" + host + "GuardianGate-Setup.exe.sig\"}," : "") +
        "{\"name\":\"GuardianGate-Setup.exe.sha256\",\"browser_download_url\":\"" + host + "GuardianGate-Setup.exe.sha256\"}]}";

    [Fact]
    public void ReadsANewerRelease()
    {
        var r = Updater.ParseRelease(Json("v0.6.0"))!;
        Assert.Equal(new Version(0, 6, 0), r.Version);
        Assert.Equal(Rel + "GuardianGate-Setup.exe", r.ExeUrl);
        Assert.Equal(Rel + "GuardianGate-Setup.exe.sig", r.SigUrl);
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
    public void AReleaseWithoutASignatureFileIsNeverUsed()
    {
        Assert.Null(Updater.ParseRelease(Json("v0.6.0", sig: false)));
        Assert.Null(Updater.ParseRelease(Json("v0.6.0", draft: true)));
    }

    [Fact]
    public void TheSetupStartsOnlyWithAValidSignature()
    {
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        var v = new Version(0, 6, 1);
        var sha = new string('d', 64);
        var sig = Convert.ToBase64String(key.SignData(System.Text.Encoding.UTF8.GetBytes(UpdateSignature.Message(v, sha)),
            System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.DSASignatureFormat.Rfc3279DerSequence));

        Assert.Null(Updater.WhyNotInstall(pub, v, sha, sha, sig + "\r\n"));
        Assert.NotNull(Updater.WhyNotInstall(pub, v, sha, new string('e', 64), sig)); // download differs from its checksum
        Assert.NotNull(Updater.WhyNotInstall(pub, new Version(0, 6, 2), sha, sha, sig));
        Assert.NotNull(Updater.WhyNotInstall("", v, sha, sha, sig)); // the placeholder key refuses every update
        Assert.NotNull(Updater.WhyNotInstall(pub, v, sha, sha, ""));
    }

    [Fact]
    public void ANewVersionIsHealthyOnlyWithAFreshHeartbeatOfItsOwn()
    {
        var since = new DateTime(2027, 1, 2, 10, 0, 0, DateTimeKind.Utc);
        var fresh = UpdateHealth.Json("0.6.1", since.AddSeconds(5));
        Assert.True(UpdateHealth.Healthy(fresh, "0.6.1", since));
        Assert.False(UpdateHealth.Healthy(UpdateHealth.Json("0.6.0", since.AddSeconds(5)), "0.6.1", since)); // the old version
        Assert.False(UpdateHealth.Healthy(UpdateHealth.Json("0.6.1", since.AddSeconds(-1)), "0.6.1", since)); // written before the update
        Assert.False(UpdateHealth.Healthy(null, "0.6.1", since)); // missing
        Assert.False(UpdateHealth.Healthy("", "0.6.1", since));
        Assert.False(UpdateHealth.Healthy("{not json", "0.6.1", since));
        Assert.False(UpdateHealth.Healthy("{\"version\":\"0.6.1\"}", "0.6.1", since));
    }

    [Fact]
    public void TheOldestBackupsAreRemovedByDateNotByName()
    {
        var names = new[] { "0.0.10-20270102-080000", "0.0.9-20270101-090000", "0.6.0-20270105-070000" };
        Assert.Equal(new[] { "0.0.9-20270101-090000" }, Updater.BackupsToDelete(names, 2));
        Assert.Equal(new[] { "0.0.10-20270102-080000", "0.0.9-20270101-090000" }, Updater.BackupsToDelete(names, 1));
        Assert.Empty(Updater.BackupsToDelete(names, 5));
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
