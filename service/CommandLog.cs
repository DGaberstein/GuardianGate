using System.Text.Json;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

// Commands a phone has already had done, by the command id the app gives each parent action. When the app
// sends the same action again (a retry after a timeout, the same message on the relay and the home link),
// the PC answers with the first result instead of doing it twice. Kept 24 hours, at most 500.
public class CommandLog
{
    public static readonly TimeSpan Keep = TimeSpan.FromHours(24);
    public const int MaxEntries = 500;
    private static CommandLog? _shared;
    public static CommandLog Shared => _shared ??= new CommandLog();

    public record Entry(long AtMs, string Reply);

    private readonly Func<string> _path;

    public CommandLog(string? path = null)
    {
        _path = path != null ? () => path : () => Path.Combine(ProtectedFolder.Dir, "commands.json");
    }

    // Runs the command once per phone and command id; a repeat gets a copy of the first reply.
    // repeated: true when the stored reply was used.
    public JsonObject Once(string phoneId, string cmdId, DateTime nowUtc, Func<JsonObject> run, out bool repeated)
    {
        var found = false;
        var reply = CrossProcessLock.Run("commands", () =>
        {
            var path = _path();
            var nowMs = new DateTimeOffset(nowUtc).ToUnixTimeMilliseconds();
            var all = AtomicFile.ReadJson<Dictionary<string, Entry>>(path) ?? new();
            var key = phoneId + "|" + cmdId;
            if (all.TryGetValue(key, out var done) && nowMs - done.AtMs <= Keep.TotalMilliseconds
                && JsonNode.Parse(done.Reply) is JsonObject stored)
            {
                found = true;
                return stored;
            }
            var result = run();
            all[key] = new Entry(nowMs, result.ToJsonString());
            var keep = all.Where(kv => nowMs - kv.Value.AtMs <= Keep.TotalMilliseconds)
                .OrderByDescending(kv => kv.Value.AtMs).Take(MaxEntries).ToDictionary(kv => kv.Key, kv => kv.Value);
            if (path.StartsWith(ProtectedFolder.Dir, StringComparison.OrdinalIgnoreCase)) ProtectedFolder.Ensure();
            else if (Path.GetDirectoryName(path) is string dir) Directory.CreateDirectory(dir);
            AtomicFile.Write(path, JsonSerializer.Serialize(keep));
            return result;
        });
        repeated = found;
        return reply;
    }
}
