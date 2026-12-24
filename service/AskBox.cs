using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

// "Ask for more time" from the child's window: one open request per child, a few per day. The parents'
// phones get an alert and answer with Give or Deny; the child sees the answer in their window.
public static class AskBox
{
    public const int MaxPerDay = 3;
    public static readonly string[] Reasons = { "homework", "game", "call", "other" };

    public record Ask(int Minutes, string Reason, string? Note, string Status, int Given, DateTime At); // Status: pending, approved, denied

    private static readonly ConcurrentDictionary<string, Ask> Open = new();
    private static readonly ConcurrentDictionary<string, (DateOnly Day, int Count)> Counts = new();

    public static int Left(string sid, DateOnly today) =>
        MaxPerDay - (Counts.TryGetValue(sid, out var c) && c.Day == today ? c.Count : 0);

    public static Ask? For(string sid) => Open.TryGetValue(sid, out var a) && DateTime.Now - a.At < TimeSpan.FromHours(3) ? a : null;

    // Returns null when it was accepted, otherwise why not.
    public static string? Send(string sid, int minutes, string reason, string? note, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        if (For(sid) is { Status: "pending" }) return "pending";
        if (Left(sid, today) <= 0) return "limit";
        if (minutes is not (15 or 30 or 60)) return "minutes";
        if (!Reasons.Contains(reason)) reason = "other";
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(80, note.Trim().Length)];
        Open[sid] = new Ask(minutes, reason, note, "pending", 0, now);
        Counts.AddOrUpdate(sid, _ => (today, 1), (_, c) => c.Day == today ? (today, c.Count + 1) : (today, 1));
        return null;
    }

    public static void Withdraw(string sid) { if (For(sid) is { Status: "pending" }) Open.TryRemove(sid, out _); }

    public static void Dismiss(string sid) { if (For(sid) is { Status: not "pending" }) Open.TryRemove(sid, out _); }

    // A parent's answer: minutes > 0 gives that much, 0 says no. Returns false when nothing was waiting.
    public static bool Answer(string sid, int minutes)
    {
        if (For(sid) is not { Status: "pending" } a) return false;
        Open[sid] = a with { Status = minutes > 0 ? "approved" : "denied", Given = minutes };
        return true;
    }

    public static JsonObject? Json(string sid) => For(sid) is { } a
        ? new JsonObject { ["minutes"] = a.Minutes, ["reason"] = a.Reason, ["note"] = a.Note, ["status"] = a.Status, ["given"] = a.Given }
        : null;
}
