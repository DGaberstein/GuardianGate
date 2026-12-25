using System.Text.Json;

namespace GuardianGate.Service;

// Phone message ids already used, for every connection (relay and home Wi-Fi link) and across restarts, so a
// recorded message cannot be played again on a new connection. Kept as long as a message counts as recent, twice over.
public class SeenStore
{
    public static readonly TimeSpan Keep = PhoneChannel.MaxAge + PhoneChannel.MaxAge;
    private static SeenStore? _shared;
    public static SeenStore Shared => _shared ??= new SeenStore();

    private readonly Func<string> _path;

    public SeenStore(string? path = null)
    {
        _path = path != null ? () => path : () => Path.Combine(ProtectedFolder.Dir, "seen.json");
    }

    // True the first time a phone|id is seen, false when it was seen in the last 10 minutes.
    public bool TryAdd(string key, DateTime nowUtc) => CrossProcessLock.Run("seen", () =>
    {
        var path = _path();
        var nowMs = new DateTimeOffset(nowUtc).ToUnixTimeMilliseconds();
        var all = AtomicFile.ReadJson<Dictionary<string, long>>(path) ?? new();
        foreach (var old in all.Where(kv => nowMs - kv.Value > Keep.TotalMilliseconds).Select(kv => kv.Key).ToList()) all.Remove(old);
        if (all.ContainsKey(key)) return false;
        all[key] = nowMs;
        if (path.StartsWith(ProtectedFolder.Dir, StringComparison.OrdinalIgnoreCase)) ProtectedFolder.Ensure();
        else if (Path.GetDirectoryName(path) is string dir) Directory.CreateDirectory(dir);
        AtomicFile.Write(path, JsonSerializer.Serialize(all));
        return true;
    });
}
