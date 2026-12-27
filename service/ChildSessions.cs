using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

// What the service knows about the small GuardianGate window in each child's Windows session.
// The window shows time left, warnings, and the full-screen "time is up" screen with the parent unlock.
// The window is a convenience: the service still decides, and signs the child out when the window
// is closed, killed, or pushed to the back while the PC should be blocked.
public class ChildSessions
{
    // How long the "time is up" screen may stay up, waiting for a parent, before the child is signed out.
    public static readonly TimeSpan ParentWait = TimeSpan.FromMinutes(3);
    // After two rounds on the notice in one day (signed out after the wait, or the notice got around), the wait is short.
    public static readonly TimeSpan ShortParentWait = TimeSpan.FromSeconds(30);
    public const int FullRoundsPerDay = 2;
    // Time the window gets to appear after the PC becomes blocked.
    public static readonly TimeSpan StartupGrace = TimeSpan.FromSeconds(15);
    // The window reports every 2 seconds. Silence longer than this means it was closed or killed.
    public static readonly TimeSpan HelperTimeout = TimeSpan.FromSeconds(12);
    // The blocking screen must be in front. Being behind another window for longer than this signs the child out.
    public static readonly TimeSpan ForegroundTolerance = TimeSpan.FromSeconds(8);
    // The service starts the window again every 20 seconds while it is silent. When the child has been at the PC this
    // long without a word from it, something keeps it from running, and the parent is told (RulesWorker).
    public static readonly TimeSpan WindowMissingAfter = TimeSpan.FromMinutes(2);

    public record Helper(string Sid, DateTime LastSeen, bool OverlayShown, DateTime ForegroundOkAt, string? App = null);

    public ConcurrentDictionary<int, Helper> Helpers { get; } = new();
    // Seconds each session was at the PC without a word from the window, since the window last reported.
    public ConcurrentDictionary<int, int> SilentSeconds { get; } = new();
    public ConcurrentDictionary<int, DateTime> BlockedSince { get; } = new();
    public ConcurrentDictionary<int, DateTime> LastLaunch { get; } = new();
    // When a child session behind the sign-in screen (disconnected) was first seen still blocked.
    public ConcurrentDictionary<int, DateTime> WaitingSince { get; } = new();

    public const int DefaultSignOutAfterMinutes = 10;
    public static int SignOutAfterMinutes(FamilySettings s) => Math.Clamp(s.SignOutAfterMinutes ?? DefaultSignOutAfterMinutes, 0, 24 * 60);

    // A child sent to the sign-in screen is really signed out once the set minutes have passed. 0 means never.
    public static bool ShouldLogOff(DateTime since, DateTime now, int minutes) => minutes > 0 && now - since >= TimeSpan.FromMinutes(minutes);
    // The parent wait of the current round per session (ParentWaitFor).
    public ConcurrentDictionary<int, TimeSpan> Wait { get; } = new();

    public static TimeSpan ParentWaitFor(int roundsToday) => roundsToday >= FullRoundsPerDay ? ShortParentWait : ParentWait;

    private TimeSpan WaitOf(int sessionId) => Wait.TryGetValue(sessionId, out var w) ? w : ParentWait;

    public void Report(int sessionId, string sid, bool overlayShown, bool overlayInFront, DateTime now, string? app = null)
    {
        var okAt = Helpers.TryGetValue(sessionId, out var old) && old.Sid == sid ? old.ForegroundOkAt : DateTime.MinValue;
        if (overlayShown && overlayInFront) okAt = now;
        if (!overlayShown) okAt = now; // nothing to keep in front
        Helpers[sessionId] = new Helper(sid, now, overlayShown, okAt, app);
    }

    public bool HelperAlive(int sessionId, string sid, DateTime now) =>
        Helpers.TryGetValue(sessionId, out var h) && h.Sid == sid && now - h.LastSeen <= HelperTimeout;

    // One pass of the rules for a session that is on screen. True when the window has been silent for
    // WindowMissingAfter of the time the child was at the PC. The seconds are the ones the rules really ran, so a
    // sleeping PC and a changed clock add nothing. Behind the lock screen (atPc false) the count waits; only a word
    // from the window starts it afresh, so locking the PC now and then does not.
    public bool WindowMissing(int sessionId, string sid, DateTime now, int elapsedSeconds, bool atPc)
    {
        if (HelperAlive(sessionId, sid, now)) { SilentSeconds.TryRemove(sessionId, out _); return false; }
        if (!atPc) return false;
        var silent = SilentSeconds.AddOrUpdate(sessionId, 0, (_, seconds) => seconds + Math.Max(0, elapsedSeconds));
        return silent >= WindowMissingAfter.TotalSeconds;
    }

    // Called while the rules say "blocked". True means: keep the session, the blocking screen is up and a parent may come.
    // roundsToday: how often the child was already sent to the sign-in screen today; it sets the wait of a new round.
    public bool KeepWhileBlocked(int sessionId, string sid, DateTime now, int roundsToday = 0)
    {
        if (!BlockedSince.ContainsKey(sessionId)) Wait[sessionId] = ParentWaitFor(roundsToday);
        var since = BlockedSince.GetOrAdd(sessionId, now);
        var waited = now - since;
        if (waited > WaitOf(sessionId)) return false;
        if (waited <= StartupGrace) return true;
        if (!Helpers.TryGetValue(sessionId, out var h) || h.Sid != sid) return false;
        if (now - h.LastSeen > HelperTimeout) return false;
        if (!h.OverlayShown) return false;
        return now - h.ForegroundOkAt <= ForegroundTolerance;
    }

    // The app in front in that session, as the child window last reported it (null when unknown).
    public string? CurrentApp(int sessionId, string sid, DateTime now) =>
        HelperAlive(sessionId, sid, now) ? Helpers[sessionId].App : null;

    // Why a blocked session is being signed out: the parent wait ended, or the screen was got around.
    public string SignOutReason(int sessionId, string sid, DateTime now)
    {
        var since = BlockedSince.TryGetValue(sessionId, out var s) ? s : now;
        return now - since > WaitOf(sessionId) ? ActivityEvents.TimeUp : ActivityEvents.ScreenClosed;
    }

    public int? SecondsUntilSignOut(int sessionId, DateTime now) =>
        BlockedSince.TryGetValue(sessionId, out var since) ? Math.Max(0, (int)(WaitOf(sessionId) - (now - since)).TotalSeconds) : null;

    public void Unblocked(int sessionId) { BlockedSince.TryRemove(sessionId, out _); Wait.TryRemove(sessionId, out _); }
}

// Checks a Windows user name and password. Returns the account's SID, or null when they do not match.
public interface IPasswordCheck
{
    string? Check(string user, string password);
}

// Requests from the child window. Each request carries the caller's real Windows account (taken from the
// pipe, not from the message), so a child can only ever see and change their own rules.
public class ChildRequests
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan TokenLife = TimeSpan.FromMinutes(2);

    private readonly SettingsStore _store;
    private readonly Func<string, DateOnly, int> _usedSeconds;
    private readonly Func<List<WinAccount>> _accounts;
    private readonly IPasswordCheck _passwords;
    private readonly ChildSessions _sessions;
    private readonly Func<DateTime> _now;
    private readonly Action<string> _audit;
    private readonly Action<string, string, int> _record; // sid, event, count
    private readonly Action<string, string, string?> _alert; // sid, alert kind, detail

    private record ParentToken(int SessionId, string ParentName, DateTime Expires);
    private readonly ParentTries _tries;
    private readonly ConcurrentDictionary<string, ParentToken> _tokens = new();

    public ChildRequests(SettingsStore store, Func<string, DateOnly, int> usedSeconds, Func<List<WinAccount>> accounts,
        IPasswordCheck passwords, ChildSessions sessions, Func<DateTime>? now = null, Action<string>? audit = null,
        Action<string, string, int>? record = null, Action<string, string, string?>? alert = null, ParentTries? tries = null)
    {
        _alert = alert ?? ((_, _, _) => { });
        _tries = tries ?? new ParentTries();
        _store = store; _usedSeconds = usedSeconds; _accounts = accounts; _passwords = passwords; _sessions = sessions;
        _now = now ?? (() => DateTime.Now); _audit = audit ?? (_ => { }); _record = record ?? ((_, _, _) => { });
    }

    // trustedProgram: the pipe client is the GuardianGate program itself (ChildBridge.TrustedClient). Only then does a
    // status report count as "the notice is up and in front"; any other program still gets its answer but changes nothing.
    public JsonObject Handle(string callerSid, int sessionId, JsonObject msg, bool trustedProgram = true)
    {
        var type = msg["type"]?.GetValue<string>();
        try
        {
            return type switch
            {
                "status" => Status(callerSid, sessionId, msg, trustedProgram),
                "parent-login" => Login(callerSid, sessionId, msg),
                "parent-action" => Action(callerSid, sessionId, msg),
                "ask" => AskForTime(callerSid, msg),
                "ask-withdraw" => Done(() => AskBox.Withdraw(callerSid)),
                "ask-dismiss" => Done(() => AskBox.Dismiss(callerSid)),
                _ => Error("unknown type"),
            };
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or System.Text.Json.JsonException)
        {
            return Error("invalid value");
        }
    }

    private static JsonObject Error(string e) => new() { ["type"] = "error", ["error"] = e };
    private static JsonObject Done(Action a) { a(); return new JsonObject { ["type"] = "ok" }; }

    private JsonObject AskForTime(string sid, JsonObject msg)
    {
        if (LinkOf(sid) == null) return Error("not linked");
        var minutes = msg["minutes"]?.GetValue<int>() ?? 30;
        var reason = msg["reason"]?.GetValue<string>() ?? "other";
        var why = AskBox.Send(sid, minutes, reason, msg["note"]?.GetValue<string>(), _now());
        if (why != null) return Error(why);
        _alert(sid, AlertKinds.Ask, $"{minutes}|{reason}|{msg["note"]?.GetValue<string>() ?? ""}");
        return new JsonObject { ["type"] = "ok" };
    }

    private ChildLink? LinkOf(string sid) => _store.Load().Links.FirstOrDefault(l => l.Sid == sid);

    private JsonObject Status(string sid, int sessionId, JsonObject msg, bool trustedProgram)
    {
        var now = _now();
        if (trustedProgram) _sessions.Report(sessionId, sid, msg["overlay"]?.GetValue<bool>() ?? false, msg["inFront"]?.GetValue<bool>() ?? false, now,
            msg["app"]?.GetValue<string>() is string app ? ActivityStore.Clean(app) : null);
        var settings = _store.Load();
        var link = settings.Links.FirstOrDefault(l => l.Sid == sid);
        if (link == null) return new JsonObject { ["type"] = "status", ["linked"] = false };
        var pinSet = settings.ParentPin != null;

        var day = DateOnly.FromDateTime(now);
        var used = _usedSeconds(sid, day);
        var verdict = RuleEngine.Evaluate(link, used, now);
        var rule = RuleEngine.RuleFor(link, day);
        var night = RuleEngine.NightNow(link, now);
        var later = RuleEngine.MinutesUntilBedtime(link, now);
        return new JsonObject
        {
            ["type"] = "status", ["linked"] = true, ["name"] = link.ChildName, ["verdict"] = verdict.ToString(),
            ["minutesLeft"] = RuleEngine.MinutesLeft(link, used, now),
            ["secondsLeft"] = RuleEngine.SecondsLeft(link, used, now),
            ["usedMinutes"] = used / 60, ["limitMinutes"] = RuleEngine.LimitMinutes(link, day),
            ["bedtimeAt"] = rule.BedtimeOn && later != null ? rule.Start.ToString("HH:mm") : null,
            ["freeAt"] = night is DateOnly n ? RuleEngine.RuleFor(link, n).End.ToString("HH:mm") : null,
            ["secondsUntilSignOut"] = verdict == Verdict.Allowed ? null : _sessions.SecondsUntilSignOut(sessionId, now),
            // With a parent PIN the child's screen asks for the PIN only and shows no account names.
            ["auth"] = pinSet ? "pin" : "password",
            ["parents"] = pinSet ? new JsonArray() : new JsonArray(_accounts().Where(a => a.IsAdministrator).Select(a => (JsonNode)a.Name).ToArray()),
            ["ask"] = AskBox.Json(sid),
            ["asksLeft"] = AskBox.Left(sid, day),
            ["web"] = WebStatus(link.Web),
            ["dailyMinutes"] = rule.LimitMinutes,
            // What the notice tells the child about their open programs.
            ["signOutAfterMinutes"] = ChildSessions.SignOutAfterMinutes(settings),
        };
    }

    // The website rule as it is really set, for the child's window: {on, mode: "block" | "only" | "none", safeSearch, noPrivate}.
    internal static JsonObject WebStatus(WebFilterSettings? web)
    {
        var plan = WebFilterPolicy.Build(web);
        if (plan == null) return new JsonObject { ["on"] = false };
        var mode = plan.Allowlist.Count > 0 ? "only" : plan.Blocklist.Count > 0 ? "block" : "none";
        return new JsonObject { ["on"] = true, ["mode"] = mode, ["safeSearch"] = plan.SafeSearch, ["noPrivate"] = plan.NoPrivate };
    }

    private JsonObject Login(string callerSid, int sessionId, JsonObject msg)
    {
        var now = _now();
        if (_tries.Get(callerSid, now) is { } f && f.BlockedUntil > now)
            return new JsonObject { ["type"] = "login", ["ok"] = false, ["error"] = "wait", ["waitSeconds"] = (int)Math.Ceiling((f.BlockedUntil - now).TotalSeconds) };

        // With a parent PIN set, the Windows password is not taken on the child's screen.
        if (_store.Load().ParentPin is { } pinHash)
        {
            if (msg["pin"] == null) return new JsonObject { ["type"] = "login", ["ok"] = false, ["error"] = "pin" };
            var pin = msg["pin"]!.GetValue<string>();
            if (!ParentPin.IsValid(pin) || !ParentPin.Verify(pinHash, pin)) return Fail(callerSid, now, "PIN");
            return SignedIn(callerSid, sessionId, now, ParentPin.Who);
        }

        var user = (msg["user"]?.GetValue<string>() ?? "").Trim();
        var password = msg["password"]?.GetValue<string>() ?? "";
        if (user.Length is 0 or > 256 || password.Length is 0 or > 256) return Fail(callerSid, now, "password");

        var sid = _passwords.Check(user, password);
        var parent = sid == null ? null : _accounts().FirstOrDefault(a => a.Sid == sid && a.IsAdministrator);
        if (parent == null) return Fail(callerSid, now, "password");
        return SignedIn(callerSid, sessionId, now, parent.Name);
    }

    // parentName is the Windows account, or ParentPin.Who for a PIN sign-in. Either way the token can only do
    // what Action allows: unlock, extra time and skip bedtime.
    private JsonObject SignedIn(string callerSid, int sessionId, DateTime now, string parentName)
    {
        _tries.Clear(callerSid);
        foreach (var old in _tokens.Where(t => t.Value.Expires < now).Select(t => t.Key).ToList()) _tokens.TryRemove(old, out _);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _tokens[token] = new ParentToken(sessionId, parentName, now + TokenLife);
        var child = LinkOf(callerSid)?.ChildName ?? callerSid;
        _audit(parentName == ParentPin.Who ? $"Parent PIN used on the child screen of {child}" : $"Parent {parentName} signed in on the child screen of {child}");
        _alert(callerSid, AlertKinds.ParentUsed, parentName);
        return new JsonObject { ["type"] = "login", ["ok"] = true, ["token"] = token, ["parent"] = parentName };
    }

    // The wrong tries are kept on disk (ParentTries): 5 wrong tries, then a wait that doubles up to 30 minutes.
    private JsonObject Fail(string callerSid, DateTime now, string what)
    {
        var f = _tries.Fail(callerSid, now);
        _record(callerSid, ActivityEvents.WrongPassword, 1);
        // What was typed is never sent or logged: it can be a password typed into the wrong field.
        if (f.Count == MaxFailures) _alert(callerSid, AlertKinds.WrongPassword, null);
        _audit($"Wrong parent {what} on the child screen of {LinkOf(callerSid)?.ChildName ?? callerSid} (try {f.Count})");
        var reply = new JsonObject { ["type"] = "login", ["ok"] = false, ["error"] = "wrong" };
        if (f.BlockedUntil > now) { reply["error"] = "wait"; reply["waitSeconds"] = (int)Math.Ceiling((f.BlockedUntil - now).TotalSeconds); }
        return reply;
    }

    private JsonObject Action(string callerSid, int sessionId, JsonObject msg)
    {
        var now = _now();
        var token = msg["token"]?.GetValue<string>() ?? "";
        if (!_tokens.TryGetValue(token, out var t) || t.Expires < now || t.SessionId != sessionId)
            return new JsonObject { ["type"] = "action", ["ok"] = false, ["error"] = "signed out" };

        var action = msg["action"]?.GetValue<string>();
        var minutes = Math.Clamp(msg["minutes"]?.GetValue<int>() ?? 0, 0, 240);
        var today = DateOnly.FromDateTime(now);
        ChildLink? found = null;
        var added = 0;
        _store.Update(s =>
        {
            var links = s.Links.Select(l =>
            {
                if (l.Sid != callerSid) return l;
                found = l;
                return action switch
                {
                    "unlock" => l with { Locked = false },
                    // The same daily cap as the phone (RuleEngine.AddExtra).
                    "extra" => RuleEngine.AddExtra(l, today, minutes, out added),
                    "skip-bedtime" => l with { BedtimeSkipDate = RuleEngine.TonightDate(l, now) },
                    _ => throw new FormatException("unknown action"),
                };
            }).ToList();
            return action == "extra" && minutes > 0 && added == 0 ? s : s with { Links = links };
        });
        if (found == null) return new JsonObject { ["type"] = "action", ["ok"] = false, ["error"] = "not linked" };
        if (action == "extra" && minutes > 0 && added == 0)
            return new JsonObject { ["type"] = "action", ["ok"] = false, ["error"] = "extra-cap", ["capMinutes"] = RuleEngine.ExtraCap(found) };
        if (action == "extra") minutes = added;

        _tokens[token] = t with { Expires = now + TokenLife }; // stays signed in for a moment, for a second change
        _sessions.Unblocked(sessionId);
        _record(callerSid, action switch { "unlock" => ActivityEvents.ParentUnlock, "extra" => ActivityEvents.ExtraMinutes, _ => ActivityEvents.BedtimeSkipped },
            action == "extra" ? minutes : 1);
        _audit($"Parent {t.ParentName} on the child screen: {action}{(action == "extra" ? $" {minutes} min" : "")}");
        return new JsonObject { ["type"] = "action", ["ok"] = true };
    }
}
