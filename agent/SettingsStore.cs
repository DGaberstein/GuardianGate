using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace GuardianGate.Agent;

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

public record AgentSettings(List<ChildLink> Links);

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

public class SettingsStore
{
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "settings.json");

    public AgentSettings Load()
    {
        if (!File.Exists(FilePath)) return new AgentSettings(new List<ChildLink>());
        return JsonSerializer.Deserialize<AgentSettings>(File.ReadAllText(FilePath))
               ?? new AgentSettings(new List<ChildLink>());
    }

    public void Save(AgentSettings settings)
    {
        ProtectedFolder.Ensure();
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings));
    }
}

// Seconds of active use per account and day. Old days are dropped after two weeks.
public class UsageStore
{
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "usage.json");
    private Dictionary<string, int> _seconds;

    public UsageStore()
    {
        _seconds = File.Exists(FilePath)
            ? JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(FilePath)) ?? new()
            : new();
    }

    private static string Key(string sid, DateOnly day) => $"{sid}|{day:yyyy-MM-dd}";

    public int Get(string sid, DateOnly day) => _seconds.GetValueOrDefault(Key(sid, day));

    public int Add(string sid, DateOnly day, int seconds)
    {
        var key = Key(sid, day);
        _seconds[key] = _seconds.GetValueOrDefault(key) + seconds;
        var cutoff = day.AddDays(-14);
        foreach (var old in _seconds.Keys.Where(k => DateOnly.ParseExact(k[(k.IndexOf('|') + 1)..], "yyyy-MM-dd") < cutoff).ToList())
            _seconds.Remove(old);
        ProtectedFolder.Ensure();
        File.WriteAllText(FilePath, JsonSerializer.Serialize(_seconds));
        return _seconds[key];
    }
}
