using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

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
    WebFilterSettings? Web = null,
    // Added with the weekly plan. Older settings files do not have these, so they mean "same every day".
    Dictionary<DayOfWeek, DayRule>? Week = null,
    List<DayException>? Exceptions = null,
    DateOnly? BedtimeSkipDate = null,   // no bedtime for the night that starts on this date
    int? ExtraCapMinutes = null,        // most extra time per day; missing (older files) means 180 minutes
    // Added with "Less time today". Older settings files do not have these: nothing taken away, 5 minutes to finish.
    int LessMinutes = 0,                // minutes a parent took away from the day LessDate; on any other day: none
    DateOnly? LessDate = null,
    int? WrapUpMinutes = null)          // what the child keeps to finish up when time is taken away: 5 (missing), 1 or 0
{
    // Fields written by a newer version are kept as they are, so updating and going back never loses settings.
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; }
}

// Version 0: files from before the version number existed. Version 2: weekly plan and exceptions.
public record FamilySettings(List<ChildLink> Links, int Version = 0)
{
    public const int CurrentVersion = 2;
    // Whole-PC web filter: "off", "malware" or "family". Missing in older files, which means off.
    public string? DnsFilter { get; init; }
    // Direct link to paired phones on the home network. Missing means off.
    public bool LocalLink { get; init; }
    // Install new versions by themselves. Missing (older files) means on.
    public bool? AutoUpdate { get; init; }
    // Parent PIN for the child's screen (ParentPin.cs). Missing (older files) means no PIN: the Windows password works there.
    public PinHash? ParentPin { get; init; }
    // Minutes a child stays signed in (programs open, behind the sign-in screen) after time ran out, before
    // GuardianGate really signs them out. Missing (older files) means 10; 0 means only the sign-in screen.
    public int? SignOutAfterMinutes { get; init; }
    // The parent's Today page names the app that is open right now (its name only). Missing (older files) means on.
    public bool? ShowAppNow { get; init; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; }
}

// Shared by the settings and usage files. Only SYSTEM and Administrators may touch the folder.
public static class ProtectedFolder
{
    // Another folder for this process only: the preview uses sample data in a temp folder.
    internal static string? TrialDir { get; set; }

    // The folder when it is not the real one. GUARDIANGATE_DATA (the tests' folder) is read only in Debug builds:
    // a release build ignores it, so nobody can point the service or the settings window at a folder they control.
    public static string? Custom => TrialDir
#if DEBUG
        ?? Environment.GetEnvironmentVariable("GUARDIANGATE_DATA")
#endif
        ;

    public static string Dir => Custom
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GuardianGate");

    // The folder exists, belongs to SYSTEM or Administrators and only they may touch it (FolderRights). A folder made
    // here is made with its owner and rights in one step. A folder that is already so is only read, not written.
    public static void Ensure()
    {
        if (Custom != null) { Directory.CreateDirectory(Dir); return; } // trial/test folder: keep normal permissions
        var info = new DirectoryInfo(Dir);
        if (!info.Exists)
        {
            try { FileSystemAclExtensions.Create(info, FolderRights.Wanted()); }
            catch (IOException) { } // made by another process at the same moment: checked below like any other
            info.Refresh();
        }
        SecurityIdentifier? owner = null;
        try
        {
            var now = info.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
            if (FolderRights.IsAsWanted(now)) return;
            owner = now.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        }
        catch (UnauthorizedAccessException) { } // its owner shut administrators out: not ours
        FolderRights.TakeBack(Dir);
        if (!FolderRights.Trusted(owner))
            FolderNote.Write(new FolderNote(DateTime.UtcNow, "taken-back", BundleCleared: false));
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

    // One file only, no fallback. Null when it is missing or damaged.
    public static T? TryRead<T>(string path) where T : class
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
    // A third copy that a save never touches: the service refreshes it from settings that loaded fine, so a
    // restart with settings.json and its .bak both damaged still has the rules.
    private static string GoodPath => Path.Combine(ProtectedFolder.Dir, "settings.good.json");
    private static readonly TimeSpan GoodCopyEvery = TimeSpan.FromHours(1);
    private readonly object _gate = new();
    private readonly bool _keepGoodCopy;
    private FamilySettings? _lastGood;
    private DateTime _goodChecked = DateTime.MinValue;

    // keepGoodCopy: set only by the service (Program.cs), so one process keeps settings.good.json.
    public SettingsStore(bool keepGoodCopy = false) { _keepGoodCopy = keepGoodCopy; }

    // Fails closed: settings.json, then its .bak, then the settings that loaded last in this process, then
    // settings.good.json. Throws only when none of them can be read.
    public FamilySettings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(FilePath) && !File.Exists(FilePath + ".bak") && !File.Exists(GoodPath))
                return _lastGood = new FamilySettings(new List<ChildLink>());
            var main = Usable(AtomicFile.TryRead<FamilySettings>(FilePath));
            if (main != null) RefreshGoodCopy(main, force: false);
            var loaded = main ?? Usable(AtomicFile.TryRead<FamilySettings>(FilePath + ".bak"));
            if (loaded != null)
            {
                KeepCopyOfOlderVersion(loaded.Version);
                return _lastGood = loaded;
            }
            if (_lastGood != null) return _lastGood;
            return _lastGood = Usable(AtomicFile.TryRead<FamilySettings>(GoodPath))
                ?? throw new InvalidDataException("settings.json, settings.json.bak and settings.good.json are all unreadable");
        }
    }

    private static FamilySettings? Usable(FamilySettings? s) => s?.Links != null ? s : null;

    // At most once an hour (and after each save by the service), and only written when the content changed.
    private void RefreshGoodCopy(FamilySettings settings, bool force)
    {
        if (!_keepGoodCopy || (!force && DateTime.UtcNow - _goodChecked < GoodCopyEvery)) return;
        _goodChecked = DateTime.UtcNow;
        try
        {
            var text = JsonSerializer.Serialize(settings, Json);
            if (File.Exists(GoodPath) && File.ReadAllText(GoodPath) == text) return;
            AtomicFile.Write(GoodPath, text);
        }
        catch (IOException) { } // a missing copy must never stop the rules
        catch (UnauthorizedAccessException) { }
    }

    // Settings from an older version load as they are: every new field has a default that means "behave as before".
    // Before the first save in the new format, a copy of the old file is kept (settings.v0.json) in case it is needed.
    private static void KeepCopyOfOlderVersion(int version)
    {
        if (version >= FamilySettings.CurrentVersion) return;
        var copy = Path.Combine(ProtectedFolder.Dir, $"settings.v{version}.json");
        try { if (!File.Exists(copy) && File.Exists(FilePath)) File.Copy(FilePath, copy); }
        catch (IOException) { } // a missing copy must never stop the rules
        catch (UnauthorizedAccessException) { }
    }

    // The service, the settings windows and gg each have their own store; this lock across processes makes
    // their saves take turns, and Update reads the file again inside it, so no change overwrites another.
    private const string LockName = "Settings";

    public void Save(FamilySettings settings) => CrossProcessLock.Run(LockName, () => { lock (_gate) SaveLocked(settings); });

    private void SaveLocked(FamilySettings settings)
    {
        ProtectedFolder.Ensure();
        // Never lower the version number or drop fields a newer version wrote.
        settings = settings with
        {
            Version = Math.Max(FamilySettings.CurrentVersion, Math.Max(settings.Version, _lastGood?.Version ?? 0)),
            Extra = settings.Extra ?? _lastGood?.Extra,
        };
        AtomicFile.Write(FilePath, JsonSerializer.Serialize(settings, Json));
        _lastGood = settings;
        RefreshGoodCopy(settings, force: true);
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // Read, change and save as one step, so two commands at once, in this program or another, cannot overwrite each other.
    public FamilySettings Update(Func<FamilySettings, FamilySettings> change) => CrossProcessLock.Run(LockName, () =>
    {
        lock (_gate)
        {
            var before = Load(); // read inside the lock: the file may have been changed by another program
            var after = change(before);
            if (!ReferenceEquals(before, after)) SaveLocked(after);
            return after;
        }
    });
}

// Seconds of active use per account and day. Old days are dropped after two weeks.
public class UsageStore
{
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "usage.json");
    private static readonly TimeSpan WriteEvery = TimeSpan.FromSeconds(30);
    // How far the file can be behind the service's own count: it is written every 30 seconds, by a pass of the
    // rules that comes every 5. A program that reads the file counts this much on top where less would be unfair.
    public const int FileLagSeconds = 35;
    private readonly Dictionary<string, int> _seconds;
    private readonly object _gate = new();
    private DateTime _lastWrite = DateTime.MinValue;

    public UsageStore()
    {
        _seconds = AtomicFile.ReadJson<Dictionary<string, int>>(FilePath) ?? new();
    }

    private static string Key(string sid, DateOnly day) => $"{sid}|{day:yyyy-MM-dd}";

    public int Get(string sid, DateOnly day) { lock (_gate) return _seconds.GetValueOrDefault(Key(sid, day)); }

    // For a program that is not the service (the settings window): the seconds as the file has them now. A store of
    // its own only knows the moment it was made, so its numbers would stand still while the child's time runs.
    private static readonly FreshFile<Dictionary<string, int>> OnDisk = new(() => FilePath);
    public static int Fresh(string sid, DateOnly day) => OnDisk.Read()?.GetValueOrDefault(Key(sid, day)) ?? 0;

    // The service counts every few seconds; the file is written at most every 30 seconds (and on Flush).
    public int Add(string sid, DateOnly day, int seconds)
    {
        lock (_gate)
        {
            var key = Key(sid, day);
            _seconds[key] = _seconds.GetValueOrDefault(key) + seconds;
            var cutoff = day.AddDays(-14);
            foreach (var old in _seconds.Keys.Where(k => !DateOnly.TryParseExact(k[(k.IndexOf('|') + 1)..], "yyyy-MM-dd", out var d) || d < cutoff).ToList())
                _seconds.Remove(old);
            if (DateTime.UtcNow - _lastWrite >= WriteEvery) WriteFile();
            return _seconds[key];
        }
    }

    public void Flush() { lock (_gate) WriteFile(); }

    private void WriteFile()
    {
        ProtectedFolder.Ensure();
        AtomicFile.Write(FilePath, JsonSerializer.Serialize(_seconds));
        _lastWrite = DateTime.UtcNow;
    }
}
