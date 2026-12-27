using System.Text.Json;

namespace GuardianGate.Service;

// What a child did per day, for the report: minutes per app and a count of notable events.
// Only app names are kept, never window titles, screens or keys. The child's window says so openly.
public record DayActivity(Dictionary<string, int> AppSeconds, Dictionary<string, int> Events);

public static class ActivityEvents
{
    public const string TimeUp = "time-up";              // signed out after the parent wait ended
    public const string ScreenClosed = "screen-closed";  // the "time is up" screen was closed, killed or pushed aside
    public const string ParentUnlock = "parent-unlock";
    public const string ExtraMinutes = "extra-minutes";  // counts minutes, not times
    public const string BedtimeSkipped = "bedtime-skipped";
    public const string WrongPassword = "wrong-password";
    public const string SignedOut = "signed-out";        // really signed out (programs closed) after the set minutes
    public const string ClockBack = "clock-back";        // the PC's clock was set back
    public const string WindowMissing = "window-missing"; // GuardianGate's window on the child's screen was kept from running
    // Not kept in the file: the report makes it from the day's app times, while the child's website rules are on.
    public const string OtherBrowser = "other-browser";  // minutes in a browser those rules do not cover
}

public class ActivityStore
{
    public const int KeepDays = 14;
    public const int MaxAppsPerDay = 40; // a long tail goes into "Other"
    public const string Other = "Other";
    private static readonly TimeSpan WriteEvery = TimeSpan.FromSeconds(30);
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "activity.json");

    private readonly Dictionary<string, DayActivity> _days;
    private readonly object _gate = new();
    private DateTime _lastWrite = DateTime.MinValue;
    private bool _dirty;

    public ActivityStore()
    {
        _days = AtomicFile.ReadJson<Dictionary<string, DayActivity>>(FilePath) ?? new();
    }

    private static string Key(string sid, DateOnly day) => $"{sid}|{day:yyyy-MM-dd}";

    public void AddApp(string sid, DateOnly day, string app, int seconds)
    {
        if (seconds <= 0) return;
        app = Clean(app);
        lock (_gate)
        {
            var d = Day(sid, day);
            if (!d.AppSeconds.ContainsKey(app) && d.AppSeconds.Count >= MaxAppsPerDay) app = Other;
            d.AppSeconds[app] = d.AppSeconds.GetValueOrDefault(app) + seconds;
            Changed(day);
        }
    }

    public void AddEvent(string sid, DateOnly day, string kind, int count = 1)
    {
        lock (_gate)
        {
            var d = Day(sid, day);
            d.Events[kind] = d.Events.GetValueOrDefault(kind) + count;
            Changed(day);
        }
    }

    public DayActivity? Get(string sid, DateOnly day)
    {
        lock (_gate)
        {
            if (!_days.TryGetValue(Key(sid, day), out var d)) return null;
            return new DayActivity(new(d.AppSeconds), new(d.Events)); // a copy, safe to use outside the lock
        }
    }

    // For a program that is not the service (the settings window): the day as the file has it now (UsageStore.Fresh).
    private static readonly FreshFile<Dictionary<string, DayActivity>> OnDisk = new(() => FilePath);
    public static DayActivity? Fresh(string sid, DateOnly day) => OnDisk.Read()?.GetValueOrDefault(Key(sid, day));

    public void Flush() { lock (_gate) Write(); }

    private DayActivity Day(string sid, DateOnly day)
    {
        var key = Key(sid, day);
        if (!_days.TryGetValue(key, out var d)) _days[key] = d = new DayActivity(new(), new());
        return d;
    }

    private void Changed(DateOnly today)
    {
        _dirty = true;
        if (DateTime.UtcNow - _lastWrite < WriteEvery) return;
        var cutoff = today.AddDays(-KeepDays);
        foreach (var old in _days.Keys.Where(k => !DateOnly.TryParseExact(k[(k.IndexOf('|') + 1)..], "yyyy-MM-dd", out var d) || d < cutoff).ToList())
            _days.Remove(old);
        Write();
    }

    private void Write()
    {
        if (!_dirty) return;
        ProtectedFolder.Ensure();
        AtomicFile.Write(FilePath, JsonSerializer.Serialize(_days));
        _lastWrite = DateTime.UtcNow;
        _dirty = false;
    }

    // App names come from the child's own session, so they are kept short and plain.
    public static string Clean(string? app)
    {
        var s = new string((app ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (s.Length == 0) return "Windows";
        return s.Length > 48 ? s[..48] : s;
    }
}
