using System.Text.Json;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

// Turns a message from the phone into a settings change and builds the reply.
// Messages: get-state, list-accounts, link, unlink, update-child, extra-time.
public class CommandHandler
{
    private readonly SettingsStore _store;
    private readonly Func<List<WinAccount>> _accounts;
    private readonly Func<string, DateOnly, int> _usedSeconds;
    private readonly Func<DateTime> _now;

    public CommandHandler(SettingsStore store, Func<List<WinAccount>> accounts, Func<string, DateOnly, int> usedSeconds, Func<DateTime>? now = null)
    {
        _store = store; _accounts = accounts; _usedSeconds = usedSeconds; _now = now ?? (() => DateTime.Now);
    }

    private static readonly JsonSerializerOptions CamelCase = new(JsonSerializerDefaults.Web);

    public JsonObject State()
    {
        var now = _now(); var day = DateOnly.FromDateTime(now);
        var children = new JsonArray();
        foreach (var l in _store.Load().Links)
        {
            var used = _usedSeconds(l.Sid, day);
            var verdict = RuleEngine.Evaluate(l, used, now);
            children.Add(new JsonObject
            {
                ["childId"] = l.ChildId, ["name"] = l.ChildName, ["limitMinutes"] = l.DailyLimitMinutes,
                ["usedMinutes"] = used / 60, ["minutesLeft"] = RuleEngine.MinutesLeft(l, used, now),
                ["locked"] = l.Locked, ["bedtimeOn"] = l.BedtimeOn,
                ["bedtimeStart"] = (l.BedtimeStart ?? RuleEngine.DefaultBedStart).ToString("HH:mm"),
                ["bedtimeEnd"] = (l.BedtimeEnd ?? RuleEngine.DefaultBedEnd).ToString("HH:mm"),
                ["status"] = verdict.ToString(),
                ["web"] = JsonSerializer.SerializeToNode(l.Web ?? new WebFilterSettings(On: false), CamelCase),
            });
        }
        return new JsonObject { ["type"] = "state", ["machine"] = Environment.MachineName, ["children"] = children };
    }

    public JsonObject Handle(string message)
    {
        JsonObject? msg;
        try { msg = JsonNode.Parse(message) as JsonObject; } catch { msg = null; }
        var type = msg?["type"]?.GetValue<string>();
        var reqId = msg?["reqId"];
        JsonObject Reply(JsonObject r) { if (reqId != null) r["reqId"] = reqId.DeepClone(); return r; }
        JsonObject Error(string e) => Reply(new JsonObject { ["type"] = "error", ["error"] = e });

        if (msg == null || type == null) return Error("bad message");
        try
        {
            switch (type)
            {
                case "get-state": return Reply(State());

                case "list-accounts":
                {
                    var arr = new JsonArray();
                    foreach (var a in _accounts())
                        arr.Add(new JsonObject { ["name"] = a.Name, ["sid"] = a.Sid, ["isAdmin"] = a.IsAdministrator });
                    return Reply(new JsonObject { ["type"] = "accounts", ["accounts"] = arr });
                }

                case "link":
                {
                    var user = msg["user"]?.GetValue<string>() ?? "";
                    var acct = _accounts().FirstOrDefault(a => a.Name.Equals(user, StringComparison.OrdinalIgnoreCase));
                    if (acct == null) return Error("no such account");
                    var name = msg["name"]?.GetValue<string>() ?? acct.Name;
                    var limit = Clamp(msg["limitMinutes"]?.GetValue<int>() ?? 120);
                    _store.Update(s =>
                    {
                        var links = s.Links.Where(l => l.Sid != acct.Sid).ToList();
                        links.Add(new ChildLink(Guid.NewGuid().ToString("N")[..8], name, acct.Sid, limit));
                        return new FamilySettings(links);
                    });
                    return Reply(State());
                }

                case "unlink":
                {
                    var id = msg["childId"]?.GetValue<string>();
                    _store.Update(s => new FamilySettings(s.Links.Where(l => l.ChildId != id).ToList()));
                    return Reply(State());
                }

                case "update-child":
                case "extra-time":
                {
                    var id = msg["childId"]?.GetValue<string>();
                    var found = false;
                    _store.Update(s =>
                    {
                        var link = s.Links.FirstOrDefault(l => l.ChildId == id);
                        if (link == null) return s;
                        found = true;
                        var updated = type == "extra-time" ? AddExtra(link, msg) : Update(link, msg);
                        return new FamilySettings(s.Links.Select(l => l.ChildId == id ? updated : l).ToList());
                    });
                    if (!found) return Error("unknown child");
                    return Reply(State());
                }
            }
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or JsonException)
        {
            return Error("invalid value");
        }
        return Error("unknown type");
    }

    private static int Clamp(int minutes) => Math.Clamp(minutes, 0, 24 * 60);

    private ChildLink AddExtra(ChildLink l, JsonObject m)
    {
        var today = DateOnly.FromDateTime(_now());
        var add = Math.Clamp(m["minutes"]?.GetValue<int>() ?? 0, -240, 240);
        var current = l.ExtraDate == today ? l.ExtraMinutes : 0;
        return l with { ExtraMinutes = Math.Max(0, current + add), ExtraDate = today };
    }

    private static ChildLink Update(ChildLink l, JsonObject m)
    {
        if (m["limitMinutes"] != null) l = l with { DailyLimitMinutes = Clamp(m["limitMinutes"]!.GetValue<int>()) };
        if (m["locked"] != null) l = l with { Locked = m["locked"]!.GetValue<bool>() };
        if (m["bedtimeOn"] != null) l = l with { BedtimeOn = m["bedtimeOn"]!.GetValue<bool>() };
        if (m["bedtimeStart"] != null) l = l with { BedtimeStart = TimeOnly.Parse(m["bedtimeStart"]!.GetValue<string>()) };
        if (m["bedtimeEnd"] != null) l = l with { BedtimeEnd = TimeOnly.Parse(m["bedtimeEnd"]!.GetValue<string>()) };
        if (m["web"] is JsonObject w)
        {
            var cur = l.Web ?? new WebFilterSettings();
            var blocked = w["blocked"] is JsonArray b ? WebFilterPolicy.CleanList(b.Select(x => x?.GetValue<string>() ?? "")) : cur.Blocked;
            var allowed = w["onlyAllowed"] is JsonArray a ? WebFilterPolicy.CleanList(a.Select(x => x?.GetValue<string>() ?? "")) : cur.OnlyAllowed;
            l = l with { Web = cur with
            {
                On = w["on"]?.GetValue<bool>() ?? cur.On, Blocked = blocked, OnlyAllowed = allowed,
                SafeSearch = w["safeSearch"]?.GetValue<bool>() ?? cur.SafeSearch,
                NoPrivateWindows = w["noPrivateWindows"]?.GetValue<bool>() ?? cur.NoPrivateWindows } };
        }
        return l;
    }
}
