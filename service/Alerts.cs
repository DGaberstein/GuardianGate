using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;

namespace GuardianGate.Service;

// Notifications for the parents' phones. Raised on the PC, end-to-end encrypted for each phone, and sent
// through the relay as a push, so they arrive while the app is closed. Each phone picks which kinds it wants.
public static class AlertKinds
{
    public const string TimeUp = "time-up";          // the day's time ran out
    public const string Bedtime = "bedtime";         // bedtime started while the child was on the PC
    public const string GotAround = "got-around";    // the "time is up" notice was closed, killed or pushed aside
    public const string WrongPassword = "wrong-password"; // 5 wrong parent passwords on the child's screen
    public const string ParentUsed = "parent-used";  // a parent password was used on the child's screen

    public const string Ask = "ask";                 // the child asked for more time (detail: "minutes|reason|note")
    public const string OtherBrowser = "other-browser"; // a browser the website rules do not cover was used (detail: its name)
    public const string Problem = "problem";         // something stops the rules; always sent, so not in All

    // The kinds a phone can choose.
    public static readonly string[] All = { Ask, TimeUp, Bedtime, GotAround, WrongPassword, ParentUsed, OtherBrowser };
}

// The detail of a Problem alert says what is wrong (app texts ntf_problem_<detail>, sw.js problem).
public static class ProblemDetails
{
    public const string Settings = "settings";   // the settings cannot be read
    public const string AdminChild = "admin";    // a linked child has an administrator account
    public const string Clock = "clock";         // the PC's clock was set back
    public const string Window = "window";       // GuardianGate's window on the child's screen is kept from running
    public const string Folder = "folder";       // the data folder had another owner and was taken back (FolderNote)
}

public record Alert(string Kind, string ChildSid, string? Detail, DateTime AtUtc);

public class Alerts
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(1);
    private readonly Channel<Alert> _queue = Channel.CreateBounded<Alert>(new BoundedChannelOptions(50) { FullMode = BoundedChannelFullMode.DropOldest });
    private readonly ConcurrentDictionary<string, byte> _sentToday = new();
    private DateOnly _day;

    public ChannelReader<Alert> Reader => _queue.Reader;

    // Time up, bedtime and got-around are raised at most once per child, kind and day. onceKey makes it once per
    // child, kind, day and that key: time up and bedtime pass the day's limit, so after more time a new end is told.
    public void Raise(string kind, string childSid, string? detail = null, bool oncePerDay = true, string? onceKey = null)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (today != _day) { _sentToday.Clear(); _day = today; }
        if (oncePerDay && !_sentToday.TryAdd($"{kind}|{childSid}|{onceKey}", 0)) return;
        _queue.Writer.TryWrite(new Alert(kind, childSid, detail, DateTime.UtcNow));
    }

    // An alert whose sending failed goes back in the queue (it still runs out after MaxAge).
    public void Requeue(Alert alert) => _queue.Writer.TryWrite(alert);
}

// Which alerts each phone wants. A phone that never said gets all of them.
public static class AlertChoices
{
    private static readonly object Gate = new();
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "alerts.json");

    public static string[] For(string phoneId)
    {
        lock (Gate)
        {
            var all = AtomicFile.ReadJson<Dictionary<string, string[]>>(FilePath);
            return all != null && all.TryGetValue(phoneId, out var kinds) ? kinds : AlertKinds.All;
        }
    }

    public static string[] Set(string phoneId, IEnumerable<string> kinds)
    {
        var clean = kinds.Where(k => AlertKinds.All.Contains(k)).Distinct().ToArray();
        lock (Gate)
        {
            var all = AtomicFile.ReadJson<Dictionary<string, string[]>>(FilePath) ?? new();
            all[phoneId] = clean;
            ProtectedFolder.Ensure();
            AtomicFile.Write(FilePath, JsonSerializer.Serialize(all));
        }
        return clean;
    }
}
