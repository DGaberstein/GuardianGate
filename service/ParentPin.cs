using System.Security.Cryptography;
using System.Text.Json;

namespace GuardianGate.Service;

// A PIN stored as a salted PBKDF2-SHA256 hash. The PIN itself is never stored.
public record PinHash(string Salt, string Hash, int Iterations);

// The GuardianGate parent PIN for the child's screen. Set only in the settings window on the PC. While it is set,
// the child's screen does not take a Windows password, and the PIN can only unlock, give more time or skip bedtime.
public static class ParentPin
{
    public const int Iterations = 200_000;
    // Shown in alerts and the log instead of an account name.
    public const string Who = "PIN";

    public static bool IsValid(string? pin) => pin is { Length: >= 6 and <= 12 } && pin.All(char.IsAsciiDigit);

    public static PinHash Hash(string pin)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return new PinHash(Convert.ToBase64String(salt), Convert.ToBase64String(hash), Iterations);
    }

    public static bool Verify(PinHash? stored, string pin)
    {
        if (stored == null || stored.Iterations < 1) return false;
        try
        {
            var expected = Convert.FromBase64String(stored.Hash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(pin, Convert.FromBase64String(stored.Salt), stored.Iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException) { return false; }
    }
}

// Wrong parent tries on the child's screen, per child account and day, kept on disk (parent-tries.json), so signing
// out and in again does not reset the wait. A phone action for that child clears them: the phone always overrides.
public class ParentTries
{
    public record Entry(DateOnly Day, int Count, DateTime BlockedUntil);

    private readonly Func<string> _path;

    public ParentTries(string? path = null)
    {
        _path = path != null ? () => path : () => Path.Combine(ProtectedFolder.Dir, "parent-tries.json");
    }

    // Today's tries, or a wait that started yesterday and still runs. Null when there is nothing.
    public Entry? Get(string sid, DateTime now) => CrossProcessLock.Run("parent-tries", () => Current(Read(), sid, now));

    // One more wrong try. 5 wrong tries: wait 1 minute. Every further wrong try doubles the wait, up to 30 minutes.
    public Entry Fail(string sid, DateTime now) => CrossProcessLock.Run("parent-tries", () =>
    {
        var all = Read();
        var count = (Current(all, sid, now)?.Count ?? 0) + 1;
        var until = count >= ChildRequests.MaxFailures
            ? now + TimeSpan.FromMinutes(Math.Min(30, Math.Pow(2, count - ChildRequests.MaxFailures)))
            : DateTime.MinValue;
        var entry = new Entry(DateOnly.FromDateTime(now), count, until);
        all[sid] = entry;
        Write(all);
        return entry;
    });

    public void Clear(string sid) => CrossProcessLock.Run("parent-tries", () =>
    {
        var all = Read();
        if (all.Remove(sid)) Write(all);
    });

    private static Entry? Current(Dictionary<string, Entry> all, string sid, DateTime now) =>
        all.TryGetValue(sid, out var e) && (e.Day == DateOnly.FromDateTime(now) || e.BlockedUntil > now) ? e : null;

    private Dictionary<string, Entry> Read() => AtomicFile.ReadJson<Dictionary<string, Entry>>(_path()) ?? new();

    private void Write(Dictionary<string, Entry> all)
    {
        var path = _path();
        if (path.StartsWith(ProtectedFolder.Dir, StringComparison.OrdinalIgnoreCase)) ProtectedFolder.Ensure();
        else if (Path.GetDirectoryName(path) is string dir) Directory.CreateDirectory(dir);
        AtomicFile.Write(path, JsonSerializer.Serialize(all));
    }
}
