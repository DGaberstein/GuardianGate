using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace GuardianGate.Service;

public record ChildLink(
    string ChildId,
    string ChildName,
    string Sid,
    int DailyLimitMinutes,
    bool BedtimeOn = true,
    TimeOnly? BedtimeStart = null,
    TimeOnly? BedtimeEnd = null,
    bool Locked = false,
    int ExtraMinutes = 0,
    DateOnly? ExtraDate = null,
    WebFilterSettings? Web = null);

public record FamilySettings(List<ChildLink> Links);

// Shared by the settings and usage files. Only SYSTEM and Administrators may touch the folder.
public static class ProtectedFolder
{
    // GUARDIANGATE_DATA lets tests and trial runs use another folder.
    public static string Dir => Environment.GetEnvironmentVariable("GUARDIANGATE_DATA")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GuardianGate");

    public static void Ensure()
    {
        Directory.CreateDirectory(Dir);
        if (Environment.GetEnvironmentVariable("GUARDIANGATE_DATA") != null) return; // trial/test folder: keep normal permissions
        var info = new DirectoryInfo(Dir);
        var security = info.GetAccessControl();
        security.SetAccessRuleProtection(true, false); // drop inherited rules, which include normal users
        foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
        {
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(sid, null), FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
        }
        info.SetAccessControl(security);
    }
}

// Writes never leave a half-written file: the new content goes to a temp file, which then replaces the
// real one in a single step. The previous version is kept as ".bak", so a damaged file can fall back to it.
public static class AtomicFile
{
    public static void Write(string path, string text)
    {
        var tmp = path + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = new UTF8Encoding(false).GetBytes(text);
            fs.Write(bytes);
            fs.Flush(true); // on disk before the swap, so a power cut cannot leave an empty file
        }
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true);
                else File.Move(tmp, path);
                return;
            }
            catch (IOException) when (attempt < 10) { Thread.Sleep(50); } // a reader has it open for a moment
        }
    }

    // Reads and parses the file, falling back to the ".bak" copy when the main file is missing or damaged.
    // Returns default when neither can be read.
    public static T? ReadJson<T>(string path) where T : class =>
        TryRead<T>(path) ?? TryRead<T>(path + ".bak");

    private static T? TryRead<T>(string path) where T : class
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (!File.Exists(path)) return null;
            try
            {
                // Share Delete so a writer can swap the file while we read.
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return JsonSerializer.Deserialize<T>(fs);
            }
            catch (JsonException) { return null; }
            catch (IOException) { Thread.Sleep(50); }
        }
        return null;
    }
}

public class SettingsStore
{
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "settings.json");
    private readonly object _gate = new();
    private FamilySettings? _lastGood;

    // Fails closed: if the file and its backup are both unreadable, the last settings that loaded keep applying.
    public FamilySettings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(FilePath) && !File.Exists(FilePath + ".bak"))
                return _lastGood = new FamilySettings(new List<ChildLink>());
            var loaded = AtomicFile.ReadJson<FamilySettings>(FilePath);
            if (loaded?.Links != null) return _lastGood = loaded;
            return _lastGood ?? throw new InvalidDataException("settings.json and settings.json.bak are both unreadable");
        }
    }

    public void Save(FamilySettings settings)
    {
        lock (_gate)
        {
            ProtectedFolder.Ensure();
            AtomicFile.Write(FilePath, JsonSerializer.Serialize(settings));
            _lastGood = settings;
        }
    }

    // Read, change and save as one step, so two phone commands at once cannot overwrite each other.
    public FamilySettings Update(Func<FamilySettings, FamilySettings> change)
    {
        lock (_gate)
        {
            var before = Load();
            var after = change(before);
            if (!ReferenceEquals(before, after)) Save(after);
            return after;
        }
    }
}

// Seconds of active use per account and day. Old days are dropped after two weeks.
public class UsageStore
{
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "usage.json");
    private Dictionary<string, int> _seconds;

    public UsageStore()
    {
        _seconds = AtomicFile.ReadJson<Dictionary<string, int>>(FilePath) ?? new();
    }

    private static string Key(string sid, DateOnly day) => $"{sid}|{day:yyyy-MM-dd}";

    public int Get(string sid, DateOnly day) => _seconds.GetValueOrDefault(Key(sid, day));

    public int Add(string sid, DateOnly day, int seconds)
    {
        var key = Key(sid, day);
        _seconds[key] = _seconds.GetValueOrDefault(key) + seconds;
        var cutoff = day.AddDays(-14);
        foreach (var old in _seconds.Keys.Where(k => !DateOnly.TryParseExact(k[(k.IndexOf('|') + 1)..], "yyyy-MM-dd", out var d) || d < cutoff).ToList())
            _seconds.Remove(old);
        ProtectedFolder.Ensure();
        AtomicFile.Write(FilePath, JsonSerializer.Serialize(_seconds));
        return _seconds[key];
    }
}
