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
    private readonly Func<string, DateOnly, DayActivity?> _activity;
    // Wrong parent tries on the child's screen. A parent answering from the phone clears them.
    private readonly ParentTries _tries = new();
    // True for the settings window on the PC itself. Some options may only be changed there, not from a phone.
    private readonly bool _pcWindow;
    // Writes a problem report (CrashLog.Write; tests pass their own).
    private readonly Action<Exception, string> _problem;
    // What a child does at the PC right now (LiveNow in the service, LiveFile in the settings window); null: not known.
    private readonly Func<string, LiveChild?> _live;

    public CommandHandler(SettingsStore store, Func<List<WinAccount>> accounts, Func<string, DateOnly, int> usedSeconds, Func<DateTime>? now = null,
        Func<string, DateOnly, DayActivity?>? activity = null, bool pcWindow = false, Action<Exception, string>? problem = null,
        Func<string, LiveChild?>? live = null)
    {
        _pcWindow = pcWindow;
        _live = live ?? (_ => null);
        _problem = problem ?? ((ex, where) => CrashLog.Write(ex, where));
        _store = store; _accounts = accounts; _usedSeconds = usedSeconds; _now = now ?? (() => DateTime.Now); _activity = activity ?? ((_, _) => null);
    }

    // The last days for one child: time used against the limit, minutes per app, and events.
    public JsonObject Report(ChildLink l, int days)
    {
        var today = DateOnly.FromDateTime(_now());
        var list = new JsonArray();
        for (var i = days - 1; i >= 0; i--)
        {
            var day = today.AddDays(-i);
            var a = _activity(l.Sid, day);
            var apps = new JsonArray((a?.AppSeconds ?? new()).OrderByDescending(kv => kv.Value).Where(kv => kv.Value >= 60)
                .Select(kv => (JsonNode)new JsonObject { ["app"] = kv.Key, ["minutes"] = kv.Value / 60 }).ToArray());
            var events = new JsonObject();
            foreach (var (k, v) in a?.Events ?? new()) events[k] = v;
            // The website rules only work in Edge and Chrome. While they are on, the day says how long another
            // browser was in front (the phones hear of it once a day as an alert, too).
            if (l.Web?.On == true)
            {
                var other = (a?.AppSeconds ?? new()).Where(kv => WebFilterPolicy.IsOtherBrowser(kv.Key)).Sum(kv => kv.Value) / 60;
                if (other > 0) events[ActivityEvents.OtherBrowser] = other;
            }
            list.Add(new JsonObject
            {
                ["date"] = day.ToString("yyyy-MM-dd"), ["usedMinutes"] = _usedSeconds(l.Sid, day) / 60,
                ["limitMinutes"] = RuleEngine.LimitMinutes(l, day), ["apps"] = apps, ["events"] = events,
            });
        }
        return new JsonObject { ["type"] = "report", ["childId"] = l.ChildId, ["name"] = l.ChildName, ["days"] = list };
    }

    private static readonly JsonSerializerOptions CamelCase = new(JsonSerializerDefaults.Web);

    public JsonObject State()
    {
        var now = _now(); var day = DateOnly.FromDateTime(now);
        var children = new JsonArray();
        var settings = _store.Load();
        var showApp = settings.ShowAppNow != false;
        foreach (var l in settings.Links)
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
                ["today"] = TodayJson(l, day),
                ["ask"] = AskBox.Json(l.Sid),
                ["extraCapMinutes"] = RuleEngine.ExtraCap(l), ["extraTodayMinutes"] = RuleEngine.ExtraToday(l, day),
                // "Less time today": what a parent took away today, and what the child keeps to finish up (5, 1 or 0).
                ["lessTodayMinutes"] = RuleEngine.LessToday(l, day), ["wrapUpMinutes"] = RuleEngine.WrapUp(l),
                // What the child does right now: signed in, at the PC, the app in front (its name only). Null: not known.
                ["now"] = NowJson(l.Sid, showApp),
                ["bedtimeSkipped"] = l.BedtimeSkipDate == RuleEngine.TonightDate(l, now),
                ["week"] = WeekJson(l),
                ["rulesRev"] = RulesRev(l),
                ["exceptions"] = new JsonArray(ScheduleText.Tidy(l.Exceptions ?? new(), day).Select(e => (JsonNode)new JsonObject
                {
                    ["from"] = e.From.ToString("yyyy-MM-dd"), ["to"] = e.To.ToString("yyyy-MM-dd"), ["note"] = e.Note, ["rule"] = RuleJson(e.Rule),
                }).ToArray()),
            });
        }
        return new JsonObject
        {
            ["type"] = "state", ["machine"] = Preview.On ? Preview.PcName : Environment.MachineName, ["children"] = children,
            ["dnsFilter"] = DnsFilter.Normalize(settings.DnsFilter), ["localLink"] = settings.LocalLink,
            ["signOutAfterMinutes"] = ChildSessions.SignOutAfterMinutes(settings),
            // The Today page names the app that is open right now (a parent's choice; on unless turned off).
            ["showAppNow"] = showApp,
            // Where the installed phone app can reach this PC directly at home (empty when the link is off).
            ["lan"] = new JsonArray(LocalLink.CurrentUrls.Select(x => (JsonNode)x).ToArray()),
        };
    }

    // The app's name goes only while the parent wants it and the child is at the PC, whatever the source holds.
    private JsonObject? NowJson(string sid, bool showApp) => _live(sid) is { } n
        ? new JsonObject { ["signedIn"] = n.SignedIn, ["atPc"] = n.SignedIn && n.AtPc, ["app"] = showApp && n.SignedIn && n.AtPc ? n.App : null }
        : null;

    private static JsonObject RuleJson(DayRule r) => new()
    {
        ["limitMinutes"] = r.LimitMinutes, ["bedtimeOn"] = r.BedtimeOn,
        ["bedtimeStart"] = r.Start.ToString("HH:mm"), ["bedtimeEnd"] = r.End.ToString("HH:mm"),
    };

    private static JsonObject TodayJson(ChildLink l, DateOnly day)
    {
        var rule = RuleEngine.RuleFor(l, day, out var source, out var note);
        var o = RuleJson(rule);
        o["limitWithExtraMinutes"] = RuleEngine.LimitMinutes(l, day);
        o["source"] = source.ToString().ToLowerInvariant();
        o["note"] = note;
        return o;
    }

    // All seven days, so the app can show the plan without knowing the defaults.
    private static JsonObject WeekJson(ChildLink l)
    {
        var o = new JsonObject();
        foreach (var d in ScheduleText.WeekOrder)
        {
            var custom = l.Week != null && l.Week.ContainsKey(d);
            var r = custom ? l.Week![d] : new DayRule(l.DailyLimitMinutes, l.BedtimeOn, l.BedtimeStart, l.BedtimeEnd);
            var j = RuleJson(r);
            j["custom"] = custom;
            o[d.ToString().ToLowerInvariant()] = j;
        }
        return o;
    }

    // A short fingerprint of the week plan and the exceptions. An app sends back the one it edited; when the plan
    // has changed since (another phone, the PC), the save is refused instead of overwriting that change.
    internal static string RulesRev(ChildLink l)
    {
        var exceptions = new JsonArray((l.Exceptions ?? new()).Select(e => (JsonNode)new JsonObject
        {
            ["from"] = e.From.ToString("yyyy-MM-dd"), ["to"] = e.To.ToString("yyyy-MM-dd"), ["note"] = e.Note, ["rule"] = RuleJson(e.Rule),
        }).ToArray());
        var text = WeekJson(l).ToJsonString() + exceptions.ToJsonString();
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();
    }

    // True when a week or exceptions save carries a rulesRev that no longer matches. Older apps send none: accepted.
    internal static bool Outdated(ChildLink l, JsonObject m) =>
        (m["week"] != null || m["exceptions"] != null)
        && m["rulesRev"] is JsonValue v && v.TryGetValue<string>(out var rev) && rev != RulesRev(l);

    private static DayRule ParseRule(JsonObject j, DayRule? basis = null)
    {
        var b = basis ?? new DayRule(120);
        var rule = new DayRule(
            j["limitMinutes"] != null ? Clamp(j["limitMinutes"]!.GetValue<int>()) : b.LimitMinutes,
            j["bedtimeOn"]?.GetValue<bool>() ?? b.BedtimeOn,
            j["bedtimeStart"] != null ? TimeOnly.Parse(j["bedtimeStart"]!.GetValue<string>()) : b.BedtimeStart,
            j["bedtimeEnd"] != null ? TimeOnly.Parse(j["bedtimeEnd"]!.GetValue<string>()) : b.BedtimeEnd);
        if (TouchesBedtime(j) && ScheduleText.EqualBedtime(rule)) throw new FormatException("bedtime starts when it ends");
        return rule;
    }

    private static bool TouchesBedtime(JsonObject j) => j["bedtimeOn"] != null || j["bedtimeStart"] != null || j["bedtimeEnd"] != null;

    // Commands that take protection away. From a phone they need the parent PIN (ParentPin), with the same wait
    // after wrong tries as on the child's screen, counted per phone. The settings window on the PC needs none.
    internal static bool NeedsPin(string? type, JsonObject msg) =>
        type is "unlink" or "link" or "set-options" || (type == "set-dns" && msg["level"]?.GetValue<string>() == DnsFilter.Off);

    // Null when the PIN is right; otherwise the error reply (needs-pin, pin-required, wrong-pin with waitSeconds).
    private JsonObject? PinRefused(JsonObject msg, string? phoneId)
    {
        var stored = _store.Load().ParentPin;
        if (stored == null) return new JsonObject { ["type"] = "error", ["error"] = "needs-pin" };
        if (msg["pin"] is not JsonValue v || !v.TryGetValue<string>(out var pin) || pin.Length == 0)
            return new JsonObject { ["type"] = "error", ["error"] = "pin-required" };
        var key = "phone:" + (phoneId ?? "?");
        var now = _now();
        JsonObject Wrong(DateTime until)
        {
            var r = new JsonObject { ["type"] = "error", ["error"] = "wrong-pin" };
            if (until > now) r["waitSeconds"] = (int)Math.Ceiling((until - now).TotalSeconds);
            return r;
        }
        if (_tries.Get(key, now) is { } e && e.BlockedUntil > now) return Wrong(e.BlockedUntil);
        if (!ParentPin.IsValid(pin) || !ParentPin.Verify(stored, pin)) return Wrong(_tries.Fail(key, now).BlockedUntil);
        _tries.Clear(key);
        return null;
    }

    // fromPhone: the message came from a paired phone (relay or home link), phoneId says which one.
    public JsonObject Handle(string message, bool fromPhone = false, string? phoneId = null)
    {
        JsonObject? msg;
        try { msg = JsonNode.Parse(message) as JsonObject; } catch { msg = null; }
        var type = msg?["type"]?.GetValue<string>();
        var reqId = msg?["reqId"];
        JsonObject Reply(JsonObject r) { if (reqId != null) r["reqId"] = reqId.DeepClone(); return r; }
        JsonObject Error(string e) => Reply(new JsonObject { ["type"] = "error", ["error"] = e });
        // Today's extra time is at its cap: nothing was added.
        JsonObject CapError(ChildLink l) => Reply(new JsonObject { ["type"] = "error", ["error"] = "extra-cap", ["capMinutes"] = RuleEngine.ExtraCap(l) });
        // Time was to be taken away and nothing could be: the day has no limit ("no-limit"), or the child keeps what
        // is left ("less-floor", with the minutes kept to finish up and the minutes left today).
        JsonObject KeptError(ChildLink l, string why)
        {
            var r = new JsonObject { ["type"] = "error", ["error"] = why };
            if (why == "less-floor")
            {
                var today = DateOnly.FromDateTime(_now());
                r["keepMinutes"] = RuleEngine.WrapUp(l);
                r["leftMinutes"] = Math.Max(0, RuleEngine.LimitMinutes(l, today) * 60 - _usedSeconds(l.Sid, today)) / 60;
            }
            return Reply(r);
        }

        if (msg == null || type == null) return Error("bad message");
        try
        {
            if (fromPhone && NeedsPin(type, msg) && PinRefused(msg, phoneId) is { } refused) return Reply(refused);
            msg.Remove("pin");
            switch (type)
            {
                case "get-state": return Reply(State());

                case "answer-ask":
                {
                    var id = msg["childId"]?.GetValue<string>();
                    var link = _store.Load().Links.FirstOrDefault(l => l.ChildId == id);
                    if (link == null) return Error("unknown child");
                    var give = Math.Clamp(msg["minutes"]?.GetValue<int>() ?? 0, 0, 120);
                    if (AskBox.For(link.Sid) is not { Status: "pending" }) return Error("no request waiting");
                    var today = DateOnly.FromDateTime(_now());
                    var given = 0;
                    if (give > 0)
                    {
                        _store.Update(s => s with { Links = s.Links.Select(l => l.ChildId != id ? l : RuleEngine.AddExtra(l, today, give, out given)).ToList() });
                        if (given == 0) return CapError(link);
                    }
                    if (!AskBox.Answer(link.Sid, given)) return Error("no request waiting");
                    _tries.Clear(link.Sid);
                    return Reply(State());
                }

                case "set-dns":
                {
                    var level = msg["level"]?.GetValue<string>();
                    if (!DnsFilter.Levels.Contains(level)) return Error("unknown level");
                    _store.Update(s => s with { DnsFilter = level });
                    return Reply(State());
                }

                // How long a child stays signed in behind the sign-in screen before GuardianGate really signs them out,
                // and whether the Today page names the app that is open right now.
                // From the settings window on the PC, or from a phone with the parent PIN (checked above).
                case "set-options":
                {
                    if (!_pcWindow && !fromPhone) return Error("pc-only");
                    // Both values are read before either is saved: a message with one value that cannot be used
                    // changes nothing.
                    int? minutes = null;
                    bool? showApp = null;
                    if (msg["signOutAfterMinutes"] is { } node)
                    {
                        minutes = node.GetValue<int>();
                        if (minutes is < 0 or > 240) return Error("invalid value");
                    }
                    // Whether the Today page names the app that is open right now.
                    if (msg["showAppNow"] is { } show) showApp = show.GetValue<bool>();
                    if (minutes != null || showApp != null)
                        _store.Update(s => s with { SignOutAfterMinutes = minutes ?? s.SignOutAfterMinutes, ShowAppNow = showApp ?? s.ShowAppNow });
                    return Reply(State());
                }

                case "get-report":
                {
                    var link = _store.Load().Links.FirstOrDefault(l => l.ChildId == msg["childId"]?.GetValue<string>());
                    if (link == null) return Error("unknown child");
                    return Reply(Report(link, Math.Clamp(msg["days"]?.GetValue<int>() ?? 7, 1, ActivityStore.KeepDays)));
                }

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
                    // Linking an account that is already linked keeps its id, weekly plan, exceptions and web filter.
                    _store.Update(s => s with { Links = Upsert(s.Links, acct.Sid, name, limit) });
                    return Reply(State());
                }

                case "unlink":
                {
                    var id = msg["childId"]?.GetValue<string>();
                    _store.Update(s => s with { Links = s.Links.Where(l => l.ChildId != id).ToList() });
                    return Reply(State());
                }

                case "update-child":
                case "extra-time":
                {
                    var id = msg["childId"]?.GetValue<string>();
                    ChildLink? found = null;
                    var capped = false;
                    var outdated = false;
                    string? kept = null;
                    _store.Update(s =>
                    {
                        var link = s.Links.FirstOrDefault(l => l.ChildId == id);
                        if (link == null) return s;
                        found = link;
                        if (type == "update-child" && Outdated(link, msg)) { outdated = true; return s; }
                        var updated = type == "extra-time" ? AddExtra(link, msg, out capped, out kept) : Update(link, msg);
                        if (capped || kept != null) return s;
                        return s with { Links = s.Links.Select(l => l.ChildId == id ? updated : l).ToList() };
                    });
                    if (found == null) return Error("unknown child");
                    if (outdated) return Error("changed");
                    if (capped) return CapError(found);
                    if (kept != null) return KeptError(found, kept);
                    if (type == "extra-time" || msg["locked"]?.GetValue<bool>() == false || msg["skipBedtimeTonight"]?.GetValue<bool>() == true)
                        _tries.Clear(found.Sid);
                    return Reply(State());
                }
            }
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or JsonException)
        {
            return Error("invalid value");
        }
        catch (Exception ex)
        {
            // Anything else (a file that cannot be written, ...): the phone hears that something went wrong instead
            // of waiting in vain, and a problem report is written. The raw error text (paths, names) stays on the PC.
            _problem(ex, "phone command " + type);
            return Error("pc-problem");
        }
        return Error("unknown type");
    }

    private static int Clamp(int minutes) => Math.Clamp(minutes, 0, 24 * 60);

    // Adds a new child link, or updates name and everyday limit of an existing one and keeps everything else.
    public static List<ChildLink> Upsert(List<ChildLink> links, string sid, string name, int limitMinutes,
        bool? bedtimeOn = null, TimeOnly? bedStart = null, TimeOnly? bedEnd = null)
    {
        var existing = links.FirstOrDefault(l => l.Sid == sid);
        var link = existing == null
            ? new ChildLink(Guid.NewGuid().ToString("N")[..8], name, sid, limitMinutes)
            : existing with { ChildName = name, DailyLimitMinutes = limitMinutes };
        if (bedtimeOn != null) link = link with { BedtimeOn = bedtimeOn.Value, BedtimeStart = bedStart ?? link.BedtimeStart, BedtimeEnd = bedEnd ?? link.BedtimeEnd };
        return links.Where(l => l.Sid != sid).Append(link).ToList();
    }

    // capped: more time was asked for, but the day's cap was already reached.
    // kept: time was to be taken away (minutes below 0) and nothing could be: "no-limit" or "less-floor".
    private ChildLink AddExtra(ChildLink l, JsonObject m, out bool capped, out string? kept)
    {
        var today = DateOnly.FromDateTime(_now());
        var add = Math.Clamp(m["minutes"]?.GetValue<int>() ?? 0, -240, 240);
        capped = false; kept = null;
        if (add < 0)
        {
            // The settings window reads the used time from the service's file, which can be a little behind.
            var used = _usedSeconds(l.Sid, today) + (_pcWindow ? UsageStore.FileLagSeconds : 0);
            var less = RuleEngine.TakeAway(l, today, -add, used, out var taken);
            if (taken == 0) kept = RuleEngine.RuleFor(l, today).LimitMinutes >= 24 * 60 ? "no-limit" : "less-floor";
            return less;
        }
        var updated = RuleEngine.AddExtra(l, today, add, out var added);
        capped = add > 0 && added == 0;
        return updated;
    }

    private ChildLink Update(ChildLink l, JsonObject m)
    {
        var now = _now();
        var today = DateOnly.FromDateTime(now);

        // "week": { "friday": { "limitMinutes": 180, "bedtimeStart": "22:00" }, "monday": null }
        // A day set to null goes back to the everyday rules.
        if (m["week"] is JsonObject week)
        {
            var plan = new Dictionary<DayOfWeek, DayRule>(l.Week ?? new());
            foreach (var (key, value) in week)
            {
                var day = ScheduleText.ParseDay(key) ?? throw new FormatException("unknown day " + key);
                if (value == null) { plan.Remove(day); continue; }
                var basis = plan.TryGetValue(day, out var cur) ? cur : RuleEngine.RuleFor(l with { Week = null, Exceptions = null }, today);
                plan[day] = ParseRule(value as JsonObject ?? throw new FormatException("day must be an object"), basis);
            }
            l = l with { Week = plan.Count == 0 ? null : plan };
        }

        // "exceptions": the complete new list, [{ "from": "2026-12-24", "to": "2026-12-26", "note": "Christmas", "rule": {...} }]
        if (m["exceptions"] is JsonArray list)
        {
            var parsed = new List<DayException>();
            foreach (var item in list)
            {
                var o = item as JsonObject ?? throw new FormatException("exception must be an object");
                var from = ScheduleText.ParseDate(o["from"]?.GetValue<string>() ?? "") ?? throw new FormatException("bad date");
                var to = o["to"] != null ? ScheduleText.ParseDate(o["to"]!.GetValue<string>()) ?? throw new FormatException("bad date") : from;
                if (to < from || to.DayNumber - from.DayNumber >= ScheduleText.MaxExceptionDays) throw new FormatException("bad date range");
                var note = o["note"]?.GetValue<string>();
                if (note?.Length > 60) note = note[..60];
                var rule = o["rule"] == null ? new JsonObject() : o["rule"] as JsonObject ?? throw new FormatException("rule must be an object");
                parsed.Add(new DayException(from, to, ParseRule(rule, RuleEngine.RuleFor(l with { Exceptions = null }, from)), note));
            }
            if (parsed.Count > ScheduleText.MaxExceptions) throw new FormatException("too many exceptions");
            l = l with { Exceptions = ScheduleText.Tidy(parsed, today) };
        }

        if (m["skipBedtimeTonight"] != null)
            l = l with { BedtimeSkipDate = m["skipBedtimeTonight"]!.GetValue<bool>() ? RuleEngine.TonightDate(l, now) : null };

        if (m["limitMinutes"] != null) l = l with { DailyLimitMinutes = Clamp(m["limitMinutes"]!.GetValue<int>()) };
        if (m["extraCapMinutes"] != null) l = l with { ExtraCapMinutes = Clamp(m["extraCapMinutes"]!.GetValue<int>()) };
        if (m["wrapUpMinutes"] != null)
        {
            var keep = m["wrapUpMinutes"]!.GetValue<int>();
            if (!RuleEngine.WrapUpChoices.Contains(keep)) throw new FormatException("the time to finish up is 0, 1 or 5 minutes");
            l = l with { WrapUpMinutes = keep };
        }
        if (m["locked"] != null) l = l with { Locked = m["locked"]!.GetValue<bool>() };
        if (m["bedtimeOn"] != null) l = l with { BedtimeOn = m["bedtimeOn"]!.GetValue<bool>() };
        if (m["bedtimeStart"] != null) l = l with { BedtimeStart = TimeOnly.Parse(m["bedtimeStart"]!.GetValue<string>()) };
        if (m["bedtimeEnd"] != null) l = l with { BedtimeEnd = TimeOnly.Parse(m["bedtimeEnd"]!.GetValue<string>()) };
        if (TouchesBedtime(m) && ScheduleText.EqualBedtime(new DayRule(l.DailyLimitMinutes, l.BedtimeOn, l.BedtimeStart, l.BedtimeEnd)))
            throw new FormatException("bedtime starts when it ends");
        if (m["web"] is JsonObject w)
        {
            var cur = l.Web ?? new WebFilterSettings();
            var blocked = w["blocked"] is JsonArray b ? WebFilterPolicy.CleanList(b.Select(x => x?.GetValue<string>() ?? "")) : cur.Blocked;
            var allowed = w["onlyAllowed"] is JsonArray a ? WebFilterPolicy.CleanList(a.Select(x => x?.GetValue<string>() ?? "")) : cur.OnlyAllowed;
            // The "only these sites" list kept while blocking is chosen (older apps do not send it: unchanged).
            var kept = w["keptOnlyAllowed"] is JsonArray k ? WebFilterPolicy.CleanList(k.Select(x => x?.GetValue<string>() ?? "")) : cur.KeptOnlyAllowed;
            if (allowed is { Count: > 0 } || kept is { Count: 0 }) kept = null;
            l = l with { Web = cur with
            {
                On = w["on"]?.GetValue<bool>() ?? cur.On, Blocked = blocked, OnlyAllowed = allowed, KeptOnlyAllowed = kept,
                SafeSearch = w["safeSearch"]?.GetValue<bool>() ?? cur.SafeSearch,
                NoPrivateWindows = w["noPrivateWindows"]?.GetValue<bool>() ?? cur.NoPrivateWindows } };
        }
        return l;
    }
}
