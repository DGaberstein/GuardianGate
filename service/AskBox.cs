using System.Text.Json;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

// "Ask for more time" from the child's window: one open request per child, a few per day. The parents'
// phones get an alert and answer with Give or Deny; the child sees the answer in their window.
// Kept in asks.json, because the settings window on the PC is another process than the service, and so a
// restart does not lose a waiting request or reset the day's count.
public static class AskBox
{
    public const int MaxPerDay = 3;
    public static readonly string[] Reasons = { "homework", "game", "call", "other" };
    public static readonly TimeSpan Life = TimeSpan.FromHours(3);

    public record Ask(int Minutes, string Reason, string? Note, string Status, int Given, DateTime At); // Status: pending, approved, denied
    public record DayCount(DateOnly Day, int Count);
    public record Box(Dictionary<string, Ask> Open, Dictionary<string, DayCount> Counts);

    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "asks.json");

    private static Box Load()
    {
        var b = AtomicFile.ReadJson<Box>(FilePath);
        return new Box(b?.Open ?? new(), b?.Counts ?? new());
    }

    private static T Change<T>(Func<Box, T> change) => CrossProcessLock.Run("asks", () =>
    {
        var box = Load();
        var result = change(box);
        // Answers and counts from earlier days are of no use any more.
        foreach (var old in box.Open.Where(kv => DateTime.Now - kv.Value.At >= Life).Select(kv => kv.Key).ToList()) box.Open.Remove(old);
        var today = DateOnly.FromDateTime(DateTime.Now);
        foreach (var old in box.Counts.Where(kv => kv.Value.Day < today.AddDays(-1)).Select(kv => kv.Key).ToList()) box.Counts.Remove(old);
        ProtectedFolder.Ensure();
        AtomicFile.Write(FilePath, JsonSerializer.Serialize(box));
        return result;
    });

    private static int LeftIn(Box box, string sid, DateOnly today) =>
        MaxPerDay - (box.Counts.TryGetValue(sid, out var c) && c.Day == today ? c.Count : 0);

    private static Ask? ForIn(Box box, string sid) =>
        box.Open.TryGetValue(sid, out var a) && DateTime.Now - a.At < Life ? a : null;

    public static int Left(string sid, DateOnly today) => LeftIn(Load(), sid, today);

    public static Ask? For(string sid) => ForIn(Load(), sid);

    // Returns null when it was accepted, otherwise why not.
    public static string? Send(string sid, int minutes, string reason, string? note, DateTime now) => Change(box =>
    {
        var today = DateOnly.FromDateTime(now);
        if (ForIn(box, sid) is { Status: "pending" }) return "pending";
        if (LeftIn(box, sid, today) <= 0) return "limit";
        if (minutes is not (15 or 30 or 60)) return "minutes";
        if (!Reasons.Contains(reason)) reason = "other";
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(80, note.Trim().Length)];
        box.Open[sid] = new Ask(minutes, reason, note, "pending", 0, now);
        box.Counts[sid] = new DayCount(today, (box.Counts.TryGetValue(sid, out var c) && c.Day == today ? c.Count : 0) + 1);
        return (string?)null;
    });

    public static void Withdraw(string sid) => Change(box => ForIn(box, sid) is { Status: "pending" } && box.Open.Remove(sid));

    public static void Dismiss(string sid) => Change(box => ForIn(box, sid) is { Status: not "pending" } && box.Open.Remove(sid));

    // A parent's answer: minutes > 0 gives that much, 0 says no. Returns false when nothing was waiting.
    public static bool Answer(string sid, int minutes) => Change(box =>
    {
        if (ForIn(box, sid) is not { Status: "pending" } a) return false;
        box.Open[sid] = a with { Status = minutes > 0 ? "approved" : "denied", Given = minutes };
        return true;
    });

    public static JsonObject? Json(string sid) => For(sid) is { } a
        ? new JsonObject { ["minutes"] = a.Minutes, ["reason"] = a.Reason, ["note"] = a.Note, ["status"] = a.Status, ["given"] = a.Given }
        : null;
}
