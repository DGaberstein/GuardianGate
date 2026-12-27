using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace GuardianGate.Service;

// Automatic updates. A few minutes after start and then every 6 hours the service asks GitHub for the newest
// release of this project. When it is newer, it downloads GuardianGate-Setup.exe with its .sha256 and .sig files,
// checks that the file matches its checksum and that the owner's signing key signed it (UpdateSignature), saves
// a copy of all settings, and runs the new setup file with --self-update. An unsigned setup file is never started.
// That installs the new program over the old one; the settings folder (children, rules, used time, phones) is
// never touched by an install, and the copy in "backup" is there in case anything ever goes wrong.
// Only https downloads from this project's own GitHub releases are accepted, and only newer versions.
public sealed class Updater : BackgroundService
{
    public const string Repo = "DGaberstein/GuardianGate";
    private const string Asset = "GuardianGate-Setup.exe";
    private static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(5), Every = TimeSpan.FromHours(6);
    private readonly ILogger<Updater> _log;
    private readonly SettingsStore _settings;

    public Updater(ILogger<Updater> log, SettingsStore settings) { _log = log; _settings = settings; }

    public static string UpdateDir => Path.Combine(ProtectedFolder.Dir, "update");
    public static string BackupDir => Path.Combine(ProtectedFolder.Dir, "backup");

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(FirstCheck, stop); } catch (OperationCanceledException) { return; }
        while (!stop.IsCancellationRequested)
        {
            await Round(stop);
            try { await Task.Delay(Every, stop); } catch (OperationCanceledException) { return; }
        }
    }

    // One look for a newer version. No error may leave it: an error that ends one of the service's loops stops the
    // whole service, and Windows does not start a service again that stopped by itself. That holds for settings
    // that cannot be read too (the rules tell the parent about those, RulesWorker): nothing is installed then.
    internal async Task Round(CancellationToken stop)
    {
        try
        {
            if (_settings.Load().AutoUpdate != false) await CheckAndInstall(stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex) { _log.LogWarning("Update check failed: {Msg}", ex.Message); }
    }

    public record Release(Version Version, string ExeUrl, string ShaUrl, string SigUrl);

    // The newest release on GitHub, or null when there is none with all three files.
    public static Release? ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("draft", out var d) && d.GetBoolean()) return null;
        if (root.TryGetProperty("prerelease", out var p) && p.GetBoolean()) return null;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) return null;
        string? exe = null, sha = null, sig = null;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString();
            var url = a.GetProperty("browser_download_url").GetString();
            if (url == null || !TrustedUrl(url)) continue;
            if (name == Asset) exe = url;
            if (name == Asset + ".sha256") sha = url;
            if (name == Asset + ".sig") sig = url;
        }
        return exe != null && sha != null && sig != null ? new Release(version, exe, sha, sig) : null;
    }

    // Null when the downloaded file may be started, otherwise the reason it may not.
    public static string? WhyNotInstall(string publicKey, Version version, string expectedSha, string actualSha, string signature)
    {
        if (!string.Equals(expectedSha, actualSha, StringComparison.OrdinalIgnoreCase)) return "the download does not match its checksum";
        if (!UpdateSignature.Verify(publicKey, version, actualSha, signature)) return "the update is not signed with the GuardianGate key";
        return null;
    }

    // Only files from this project's releases on github.com, over https.
    public static bool TrustedUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host == "github.com"
        && u.AbsolutePath.StartsWith($"/{Repo}/releases/download/", StringComparison.OrdinalIgnoreCase);

    public static bool IsNewer(Version candidate, string current) =>
        Version.TryParse(current, out var now) && candidate > now;

    // "3a7b... *GuardianGate-Setup.exe" or just the hash.
    public static string? ParseSha(string text)
    {
        var first = text.Trim().Split(new[] { ' ', '\t', '\r', '\n', '*' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return first != null && first.Length == 64 && first.All(Uri.IsHexDigit) ? first.ToLowerInvariant() : null;
    }

    private async Task CheckAndInstall(CancellationToken stop)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("GuardianGate", SetupActions.Version));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        var json = await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest", stop);
        var release = ParseRelease(json);
        if (release == null || !IsNewer(release.Version, SetupActions.Version)) return;

        _log.LogInformation("Version {New} is available (this is {Old}); downloading it", release.Version, SetupActions.Version);
        var expected = ParseSha(await http.GetStringAsync(release.ShaUrl, stop)) ?? throw new InvalidDataException("the checksum file is not readable");
        var signature = await http.GetStringAsync(release.SigUrl, stop);
        Directory.CreateDirectory(UpdateDir);
        foreach (var old in Directory.GetFiles(UpdateDir)) try { File.Delete(old); } catch (IOException) { }
        var file = Path.Combine(UpdateDir, $"GuardianGate-Setup-{release.Version}.exe");
        await using (var src = await http.GetStreamAsync(release.ExeUrl, stop))
        await using (var dst = File.Create(file)) await src.CopyToAsync(dst, stop);
        string actual;
        await using (var check = File.OpenRead(file)) actual = Convert.ToHexString(await SHA256.HashDataAsync(check, stop)).ToLowerInvariant();
        if (WhyNotInstall(UpdateKey.PublicKey, release.Version, expected, actual, signature) is string why)
        { File.Delete(file); throw new InvalidDataException(why); }

        BackUpSettings();
        _log.LogInformation("Installing version {New}", release.Version);
        // The new setup file stops this service, replaces the program and starts it again.
        Process.Start(new ProcessStartInfo(file, "--self-update") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = UpdateDir });
    }

    // A copy of every settings file (rules, used time, activity, phones, relay) before each update. The last 5 stay.
    public static string BackUpSettings()
    {
        var target = Path.Combine(BackupDir, $"{SetupActions.Version}-{DateTime.Now:yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(target);
        foreach (var f in Directory.GetFiles(ProtectedFolder.Dir)) File.Copy(f, Path.Combine(target, Path.GetFileName(f)), overwrite: true);
        foreach (var old in BackupsToDelete(Directory.GetDirectories(BackupDir).Select(d => Path.GetFileName(d)!), 5))
            try { Directory.Delete(Path.Combine(BackupDir, old), true); } catch (IOException) { }
        return target;
    }

    // Folder names are "<version>-yyyyMMdd-HHmmss". All but the newest `keep` by that date, newest first.
    // A name without a readable date counts as the oldest.
    public static List<string> BackupsToDelete(IEnumerable<string> folderNames, int keep) =>
        folderNames.OrderByDescending(BackupTime).ThenByDescending(n => n, StringComparer.Ordinal).Skip(keep).ToList();

    private static DateTime BackupTime(string name)
    {
        var parts = name.Split('-');
        return parts.Length >= 3 && DateTime.TryParseExact(parts[^2] + "-" + parts[^1], "yyyyMMdd-HHmmss",
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t) ? t : DateTime.MinValue;
    }

    // Run by the downloaded setup file (as the system account, started by the service): install over the old
    // version, keeping the old program as GuardianGate.exe.old. The new service must write its heartbeat within
    // a minute; if it does not, or the install fails, the old program is put back and started again, so the PC
    // stays protected.
    public static int SelfUpdate()
    {
        var log = Path.Combine(UpdateDir, "update.log");
        void Note(string s) { try { Directory.CreateDirectory(UpdateDir); File.AppendAllText(log, $"{DateTime.Now:s} {s}{Environment.NewLine}"); } catch (Exception) { } }
        Note($"installing {SetupActions.Version}");
        var since = DateTime.UtcNow;
        try
        {
            SetupActions.Install(new Progress<string>(Note), keepOld: true);
            Note("installed, waiting for the new service to run");
            var until = DateTime.UtcNow + HealthWait;
            while (DateTime.UtcNow < until)
            {
                if (UpdateHealth.Healthy(UpdateHealth.Read(), SetupActions.Version, since))
                {
                    try { File.Delete(SetupActions.InstalledExe + ".old"); } catch (Exception) { }
                    Note("done");
                    return 0;
                }
                Thread.Sleep(2000);
            }
            throw new TimeoutException($"version {SetupActions.Version} did not run within {HealthWait.TotalSeconds:0} seconds");
        }
        catch (Exception ex)
        {
            Note("failed: " + ex.Message);
            CrashLog.Write(ex, "update");
            try { if (SetupActions.RestoreOld()) Note("the previous version is back"); } catch (Exception e) { Note("going back failed: " + e.Message); }
            try { SetupActions.StartService(); } catch (Exception) { }
            return 1;
        }
    }

    private static readonly TimeSpan HealthWait = TimeSpan.FromSeconds(60);
}

// The running service writes heartbeat.json ({version, utc}) in the data folder at most every 30 seconds. After an
// update, a heartbeat of the new version written after the install started shows that the new service runs.
public static class UpdateHealth
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(30);
    public static string FilePath => Path.Combine(ProtectedFolder.Dir, "heartbeat.json");

    private sealed record Beat(string? version, DateTime? utc);

    public static string Json(string version, DateTime utc) => JsonSerializer.Serialize(new Beat(version, utc.ToUniversalTime()));

    public static bool Healthy(string? json, string version, DateTime sinceUtc)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            var b = JsonSerializer.Deserialize<Beat>(json);
            return b?.version == version && b.utc is DateTime t && t.ToUniversalTime() >= sinceUtc;
        }
        catch (JsonException) { return false; }
    }

    public static void Write(string version) => AtomicFile.Write(FilePath, Json(version, DateTime.UtcNow));

    public static string? Read()
    {
        try { return File.Exists(FilePath) ? File.ReadAllText(FilePath) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
