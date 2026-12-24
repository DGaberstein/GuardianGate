using System.Text.Json;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

// One message from a phone, by the relay or the home Wi-Fi link: open it (it must be encrypted with that
// phone's key, recent and not seen before), answer it, and seal the answer for that phone only.
public static class PhoneCommands
{
    // Returns the sealed reply to send, or null when the message is not trusted (logged once per phone and reason).
    public static string? Answer(PhoneChannel phones, CommandHandler handler, string? from, string raw, ILogger log, HashSet<string> refused, string via)
    {
        JsonObject? command;
        string? why;
        try { command = phones.Open(from, raw, out why); }
        catch (JsonException) { command = null; why = "bad message"; }
        if (command == null)
        {
            if (refused.Add($"{from}|{why}")) log.LogWarning("Ignored a message from phone {Phone} ({Via}): {Why}", from ?? "(unknown)", via, why);
            return null;
        }
        var type = command["type"]?.GetValue<string>() ?? "?";
        if (type != "get-state" && type != "get-report" && type != "list-accounts" && type != "get-alerts")
            log.LogInformation("Phone {Phone} sent {Type} ({Via})", from, type, via);
        command.Remove("ts"); command.Remove("id");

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
        else reply = handler.Handle(command.ToJsonString());
        return phones.Seal(from!, reply);
    }
}
