using System.Text.Json;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

// One message from a phone, by the relay or the home Wi-Fi link: open it (it must be encrypted with that
// phone's key, recent and not seen before), answer it, and seal the answer for that phone only.
public static class PhoneCommands
{
    // Returns the sealed reply to send, or null when the message is not trusted (logged once per phone and reason).
    private static readonly HashSet<string> ReadOnly = new() { "get-state", "get-report", "list-accounts", "get-alerts", "set-alerts" };

    public static string? Answer(PhoneChannel phones, CommandHandler handler, string? from, string raw, ILogger log, HashSet<string> refused, string via,
        CommandLog? done = null)
    {
        JsonObject? command;
        JsonObject? tooOld = null;
        string? why;
        try { command = phones.Open(from, raw, out why, out tooOld); }
        catch (JsonException) { command = null; why = "bad message"; }
        if (command == null)
        {
            if (refused.Add($"{from}|{why}")) log.LogWarning("Ignored a message from phone {Phone} ({Via}): {Why}", from ?? "(unknown)", via, why);
            if (from != null) PhoneLastSeen.Note(from, "?", false, why);
            // A paired phone whose clock is off: tell it (sealed with its own key, nothing done).
            if (tooOld != null && from != null)
            {
                var clock = new JsonObject { ["type"] = "error", ["error"] = "clock" };
                if (tooOld["reqId"] is JsonNode r) clock["reqId"] = r.DeepClone();
                return phones.Seal(from, clock);
            }
            return null;
        }
        var type = command["type"]?.GetValue<string>() ?? "?";
        if (type != "get-state" && type != "get-report" && type != "list-accounts" && type != "get-alerts")
            log.LogInformation("Phone {Phone} sent {Type} ({Via})", from, type, via);
        command.Remove("ts"); command.Remove("id");
        // One id per parent action (app/src/commands.js): a repeat is answered with the first result, not done again.
        var cmdId = command["cmdId"] is JsonValue c && c.TryGetValue<string>(out var s) && s.Length is > 0 and <= 64 ? s : null;
        command.Remove("cmdId");

        JsonObject reply;
        if (type is "get-alerts" or "set-alerts")
        {
            // Per phone, so they are answered here, where the sender is known.
            var kinds = type == "set-alerts" && command["kinds"] is JsonArray arr
                ? AlertChoices.Set(from!, arr.Select(k => k?.GetValue<string>() ?? ""))
                : AlertChoices.For(from!);
            reply = new JsonObject { ["type"] = "alerts", ["kinds"] = new JsonArray(kinds.Select(k => (JsonNode)k).ToArray()) };
            if (command["reqId"] is JsonNode reqId) reply["reqId"] = reqId.DeepClone();
        }
        else if (cmdId != null && !ReadOnly.Contains(type))
        {
            var text = command.ToJsonString();
            reply = (done ?? CommandLog.Shared).Once(from!, cmdId, DateTime.UtcNow, () => WithoutReqId(handler.Handle(text, fromPhone: true, phoneId: from)), out var repeated);
            if (repeated)
            {
                log.LogInformation("Phone {Phone} sent {Type} again ({Via}); answered with the first result", from, type, via);
                if (reply["type"]?.GetValue<string>() == "state") reply = handler.State(); // the state as it is now
            }
            if (command["reqId"] is JsonNode reqId) reply["reqId"] = reqId.DeepClone();
        }
        else reply = handler.Handle(command.ToJsonString(), fromPhone: true, phoneId: from);
        var failed = reply["type"]?.GetValue<string>() == "error";
        if (type != "get-state") PhoneLastSeen.Note(from!, type, !failed, failed ? reply["error"]?.GetValue<string>() : null);
        return phones.Seal(from!, reply);
    }

    private static JsonObject WithoutReqId(JsonObject reply) { reply.Remove("reqId"); return reply; }
}

// What each phone asked last and whether it worked, for the Phones page (written by the service, read by the
// settings window). Helps to see why a phone's change did not arrive.
public static class PhoneLastSeen
{
    public record Entry(DateTime At, string Type, bool Ok, string? Why);
    private static readonly object Gate = new();
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "phone-last.json");

    // Only paired phones are noted (a stranger cannot fill the file), and removed phones are dropped.
    public static void Note(string phoneId, string type, bool ok, string? why, IReadOnlyCollection<string>? bound = null)
    {
        try
        {
            bound ??= PhoneKeys.Load().Bound.Keys;
            if (!bound.Contains(phoneId)) return;
            lock (Gate)
            {
                var all = (AtomicFile.ReadJson<Dictionary<string, Entry>>(FilePath) ?? new())
                    .Where(kv => bound.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
                all[phoneId] = new Entry(DateTime.Now, type, ok, why);
                ProtectedFolder.Ensure();
                AtomicFile.Write(FilePath, JsonSerializer.Serialize(all));
            }
        }
        catch (Exception) { } // only a hint for the parent; never stops a command
    }

    public static Entry? For(string phoneId)
    {
        try { lock (Gate) return AtomicFile.ReadJson<Dictionary<string, Entry>>(FilePath)?.GetValueOrDefault(phoneId); }
        catch (Exception) { return null; }
    }
}

// The Phones page: the phones the relay knows, plus phones that have a key on this PC but are not on the relay
// (so a phone that still has a key here can always be seen and removed).
public static class PhoneList
{
    public record Item(RelayConfigStore.PhoneInfo Info, bool OnRelay);

    public static List<Item> Merge(IEnumerable<RelayConfigStore.PhoneInfo> relay, IEnumerable<string> bound)
    {
        var list = relay.Select(p => new Item(p, true)).ToList();
        foreach (var id in bound.Where(id => list.All(p => p.Info.Id != id)))
            list.Add(new Item(new RelayConfigStore.PhoneInfo(id, Txt.S("Phone ", "Handy ") + id[..Math.Min(6, id.Length)], null, false), false));
        return list;
    }
}