using System.Text.Json.Nodes;
using GuardianGate.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GuardianGate.Service.Tests;

// The whole way of a parent's change, on the pieces the service is made of: the phone's sealed message (as through
// the relay or the home link) -> PhoneCommands -> CommandHandler -> the settings -> the next pass of the rules on a
// PC without Windows calls -> what the child's window is told when it asks. And back: what the child's window and
// the rules make known reaches the phone in the state, the report and the alerts.
[Collection("data-dir")]
public class RemoteControlTests : IDisposable
{
    private const string Family = "fam", Kai = "S-1-5-21-5", Pin = "482916730519"; // 12 digits: no time stamp in a file holds them by chance
    private const int Session = 3;
    private static readonly DateTime T0 = new(2026, 11, 9, 16, 0, 0); // a Monday afternoon
    private static DateOnly Day => DateOnly.FromDateTime(T0);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-remote-" + Guid.NewGuid().ToString("N"));
    private readonly FakePcHost _host = new() { Now = T0 };
    private readonly SettingsStore _store = new();
    private readonly UsageStore _usage;
    private readonly ActivityStore _activity;
    private readonly ChildSessions _children = new();
    private readonly Alerts _alerts = new();
    private readonly LiveNow _live = new();
    private readonly RulesWorker _worker;
    private readonly CommandHandler _handler;
    private readonly ChildRequests _window;
    private readonly byte[] _key = PhoneCrypto.NewKey();
    private PhoneKeyFile _keys;
    private readonly PhoneChannel _channel;
    private int _sent;
    private bool _noticeUp; // what the child's window shows: the notice, whenever it is told that the PC is not allowed

    public RemoteControlTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 120, BedtimeOn: true, BedtimeStart: new TimeOnly(21, 0), BedtimeEnd: new TimeOnly(7, 0)) }));
        _usage = new UsageStore();
        _activity = new ActivityStore();
        _host.AccountList.Add(new WinAccount("Kai", Kai, false));
        _host.SessionList.Add(new UserSession(Session, "Kai", "PC", Kai, Active: true));
        _worker = new RulesWorker(NullLogger<RulesWorker>.Instance, _host, _store, _usage, _children, _activity, _alerts, _live);
        _handler = new CommandHandler(_store, () => _host.AccountList, _usage.Get, () => _host.Now, _activity.Get, live: _live.For);
        _window = new ChildRequests(_store, _usage.Get, () => _host.AccountList, new NoPasswords(), _children, () => _host.Now,
            record: (sid, kind, count) => _activity.AddEvent(sid, DateOnly.FromDateTime(_host.Now), kind, count),
            alert: (sid, kind, detail) => _alerts.Raise(kind, sid, detail, oncePerDay: false));
        _keys = new(new() { ["p1"] = PhoneCrypto.ToBase64Url(_key) }, new());
        _channel = new PhoneChannel(Family, () => _keys, f => _keys = f(_keys));
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private sealed class NoPasswords : IPasswordCheck { public string? Check(string user, string password) => null; }

    // The parent's phone: one command, sealed with the phone's key as the app seals it, through the code the relay
    // link and the home link both use. The answer is opened with the same key.
    private JsonObject Phone(string json)
    {
        var body = JsonNode.Parse(json)!.AsObject();
        _sent++;
        body["reqId"] = _sent; body["ts"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); body["id"] = "m" + _sent; body["cmdId"] = "c" + _sent;
        var raw = new JsonObject { ["e"] = PhoneCrypto.Seal(_key, Family, PhoneCrypto.ToPc, body.ToJsonString()) }.ToJsonString();
        var answer = PhoneCommands.Answer(_channel, _handler, "p1", raw, NullLogger.Instance, new(), "test");
        Assert.NotNull(answer);
        var reply = JsonNode.Parse(PhoneCrypto.Open(_key, Family, PhoneCrypto.ToPhone, JsonNode.Parse(answer!)!["e"]!.GetValue<string>())!)!.AsObject();
        Assert.Equal(_sent, reply["reqId"]!.GetValue<int>());
        return reply;
    }

    private static string? Err(JsonObject r) => r["type"]!.GetValue<string>() == "error" ? r["error"]!.GetValue<string>() : null;
    private static JsonNode Child(JsonObject state) => state["children"]![0]!;

    // The child's window asks every 2 seconds, says what it shows and which app is in front, and then shows what
    // it is told: the notice whenever the PC is not allowed.
    private JsonObject Window(string app = "Minecraft")
    {
        var status = _window.Handle(Kai, Session, new JsonObject { ["type"] = "status", ["overlay"] = _noticeUp, ["inFront"] = _noticeUp, ["app"] = _noticeUp ? null : app });
        _noticeUp = status["verdict"]!.GetValue<string>() != "Allowed";
        return status;
    }

    // Five seconds pass: the window asks, then the rules make their pass.
    private void Pass(string app = "Minecraft")
    {
        _host.Now = _host.Now.AddSeconds(5);
        Window(app);
        _worker.RunTick(5);
    }

    private List<Alert> Told()
    {
        var list = new List<Alert>();
        while (_alerts.Reader.TryRead(out var a)) list.Add(a);
        return list;
    }

    [Fact]
    public void TheStateTheNowLineAndTheReportReachThePhone()
    {
        _worker.RunTick(5); // the child signs in: the service starts GuardianGate's window in that session
        Assert.Equal(new[] { Session }, _host.Started);
        for (var i = 0; i < 13; i++) Pass(); // 65 seconds at the PC, in a game
        var kai = Child(Phone("""{"type":"get-state"}"""));
        Assert.Equal("Allowed", kai["status"]!.GetValue<string>());
        Assert.Equal(1, kai["usedMinutes"]!.GetValue<int>());
        Assert.Equal(118, kai["minutesLeft"]!.GetValue<int>());
        Assert.True(kai["now"]!["atPc"]!.GetValue<bool>());
        Assert.Equal("Minecraft", kai["now"]!["app"]!.GetValue<string>());

        var today = Phone("""{"type":"get-report","childId":"kai","days":1}""")["days"]![0]!;
        Assert.Equal(1, today["usedMinutes"]!.GetValue<int>());
        Assert.Equal("Minecraft", today["apps"]![0]!["app"]!.GetValue<string>());
        Assert.Equal(new[] { Session }, _host.Started); // the window answers: it is not started a second time
    }

    [Fact]
    public void LockNowPutsTheNoticeUpAndUnlockTakesItAway()
    {
        Pass();
        Assert.Equal("Locked", Child(Phone("""{"type":"update-child","childId":"kai","locked":true}"""))["status"]!.GetValue<string>());
        Assert.Equal("Locked", Window()["verdict"]!.GetValue<string>()); // told at the window's next question: the notice goes up
        Assert.True(_noticeUp);
        var used = _usage.Get(Kai, Day);
        for (var i = 0; i < 6; i++) Pass();
        Assert.Empty(_host.Disconnected);                 // the notice is up and in front: the child waits for a parent
        Assert.Equal(used, _usage.Get(Kai, Day));         // the time on the notice is not counted
        Assert.DoesNotContain(Told(), a => a.Kind == AlertKinds.TimeUp); // a parent did this: no alert about it

        Assert.Equal("Allowed", Child(Phone("""{"type":"update-child","childId":"kai","locked":false}"""))["status"]!.GetValue<string>());
        Assert.Equal("Allowed", Window()["verdict"]!.GetValue<string>());
        Assert.False(_noticeUp);
        Pass();
        Assert.Empty(_host.Disconnected);
        Assert.False(_children.BlockedSince.ContainsKey(Session));
        Assert.Equal(used + 5, _usage.Get(Kai, Day));     // and the time runs again
    }

    [Fact]
    public void MoreTimeEndsTheNoticeWhenTheTimeWasUp()
    {
        _usage.Add(Kai, Day, 120 * 60);
        Pass();
        var up = Window();
        Assert.Equal("OutOfTime", up["verdict"]!.GetValue<string>());
        Assert.NotNull(up["secondsUntilSignOut"]); // the notice counts down to the sign-out
        Assert.Single(Told(), a => a.Kind == AlertKinds.TimeUp && a.ChildSid == Kai); // the phones hear that the time is up

        var kai = Child(Phone("""{"type":"extra-time","childId":"kai","minutes":15}"""));
        Assert.Equal((15, 135, "Allowed"), (kai["extraTodayMinutes"]!.GetValue<int>(), kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>(), kai["status"]!.GetValue<string>()));
        var again = Window();
        Assert.Equal("Allowed", again["verdict"]!.GetValue<string>());
        Assert.Equal(15, again["minutesLeft"]!.GetValue<int>());
        Assert.Equal(135, again["limitMinutes"]!.GetValue<int>());
        Assert.False(_noticeUp);
        Pass();
        Assert.Empty(_host.Disconnected);
    }

    [Fact]
    public void TimeTakenAwayIsToldToTheChildAtOnceAndLeavesTimeToFinish()
    {
        _usage.Add(Kai, Day, 100 * 60);
        var before = Window();
        Assert.Equal((120, 20), (before["limitMinutes"]!.GetValue<int>(), before["minutesLeft"]!.GetValue<int>()));

        var kai = Child(Phone("""{"type":"extra-time","childId":"kai","minutes":-30}"""));
        Assert.Equal((105, 15, "Allowed"), (kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>(), kai["lessTodayMinutes"]!.GetValue<int>(), kai["status"]!.GetValue<string>()));

        var after = Window();
        Assert.Equal("Allowed", after["verdict"]!.GetValue<string>());
        Assert.Equal((105, 5, 300), (after["limitMinutes"]!.GetValue<int>(), after["minutesLeft"]!.GetValue<int>(), after["secondsLeft"]!.GetValue<int>()));
        // the window sees the drop and shows "15 minutes less today" in place of the step's note, which it remembers
        Assert.Equal(15, LimitChange.Taken(new DayLimit(Day, before["limitMinutes"]!.GetValue<int>()), new DayLimit(Day, after["limitMinutes"]!.GetValue<int>())));
        Assert.Equal(300, Warnings.Next(after["secondsLeft"]!.GetValue<int>(), null).Last);
        Assert.Equal(60, Warnings.Next(60, 300).Show); // so the notes at 1 minute and 30 seconds still come
        Assert.False(_noticeUp);

        // then the time runs out as on any day
        _usage.Add(Kai, Day, 5 * 60);
        Assert.Equal("OutOfTime", Window()["verdict"]!.GetValue<string>());
        // and more time first gives back what was taken
        kai = Child(Phone("""{"type":"extra-time","childId":"kai","minutes":15}"""));
        Assert.Equal((0, 0, 120), (kai["lessTodayMinutes"]!.GetValue<int>(), kai["extraTodayMinutes"]!.GetValue<int>(), kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>()));
        Assert.Equal("Allowed", Window()["verdict"]!.GetValue<string>());
    }

    [Fact]
    public void NoBedtimeTonightTakesTheBedtimeNoticeAwayForThisNight()
    {
        _host.Now = new DateTime(2026, 11, 9, 21, 30, 0);
        var bed = Window();
        Assert.Equal("Bedtime", bed["verdict"]!.GetValue<string>());
        Assert.Equal("07:00", bed["freeAt"]!.GetValue<string>());
        Pass();
        Assert.Single(Told(), a => a.Kind == AlertKinds.Bedtime && a.ChildSid == Kai);

        var kai = Child(Phone("""{"type":"update-child","childId":"kai","skipBedtimeTonight":true}"""));
        Assert.True(kai["bedtimeSkipped"]!.GetValue<bool>());
        Assert.Equal("Allowed", kai["status"]!.GetValue<string>());
        Assert.Equal("Allowed", Window()["verdict"]!.GetValue<string>());
        Pass();
        Assert.Empty(_host.Disconnected);
        // the night after it, bedtime counts again
        Assert.Equal(Verdict.Bedtime, RuleEngine.Evaluate(_store.Load().Links.Single(), 0, new DateTime(2026, 11, 10, 21, 30, 0)));

        // and bedtime can be put back for tonight
        Assert.Equal("Bedtime", Child(Phone("""{"type":"update-child","childId":"kai","skipBedtimeTonight":false}"""))["status"]!.GetValue<string>());
        Assert.Equal("Bedtime", Window()["verdict"]!.GetValue<string>());
    }

    [Fact]
    public void AChangedWeeklyPlanAndADayWithOtherRulesCountAtTheNextQuestion()
    {
        _usage.Add(Kai, Day, 45 * 60);
        Assert.Equal("Allowed", Window()["verdict"]!.GetValue<string>());
        var rev = Child(Phone("""{"type":"get-state"}"""))["rulesRev"]!.GetValue<string>();

        // Monday gets 30 minutes: 45 are used
        var kai = Child(Phone($$$"""{"type":"update-child","childId":"kai","week":{"monday":{"limitMinutes":30}},"rulesRev":"{{{rev}}}"}"""));
        Assert.Equal("OutOfTime", kai["status"]!.GetValue<string>());
        Assert.Equal(120, kai["week"]!["tuesday"]!["limitMinutes"]!.GetValue<int>()); // the other days are as they were
        var monday = Window();
        Assert.Equal(("OutOfTime", 30), (monday["verdict"]!.GetValue<string>(), monday["limitMinutes"]!.GetValue<int>()));

        // a day with other rules for today wins over the weekly plan
        var next = kai["rulesRev"]!.GetValue<string>();
        kai = Child(Phone($$$"""{"type":"update-child","childId":"kai","rulesRev":"{{{next}}}","exceptions":[{"from":"2026-11-09","to":"2026-11-09","note":"Birthday","rule":{"limitMinutes":300,"bedtimeOn":false}}]}"""));
        Assert.Equal(("exception", "Birthday"), (kai["today"]!["source"]!.GetValue<string>(), kai["today"]!["note"]!.GetValue<string>()));
        var birthday = Window();
        Assert.Equal(("Allowed", 300), (birthday["verdict"]!.GetValue<string>(), birthday["limitMinutes"]!.GetValue<int>()));
        Assert.Null(birthday["bedtimeAt"]);

        // a save made on the plan as it was before is refused, so it cannot undo this one
        Assert.Equal("changed", Err(Phone($$$"""{"type":"update-child","childId":"kai","week":{"monday":{"limitMinutes":240}},"rulesRev":"{{{rev}}}"}""")));
    }

    [Fact]
    public void WebsiteRulesAreWrittenForTheChildAtTheNextPassAndTheChildIsToldWhatIsSet()
    {
        Pass();
        _host.WebCalls.Clear();
        Phone("""{"type":"update-child","childId":"kai","web":{"on":true,"blocked":["https://www.TikTok.com/@someone"],"safeSearch":true,"noPrivateWindows":true}}""");
        Pass();
        var written = Assert.Single(_host.WebCalls);
        Assert.Equal(Kai, written.Sid);
        Assert.Equal(new[] { "tiktok.com" }, written.Web!.Blocked!);
        var web = Window()["web"]!;
        Assert.Equal((true, "block", true, true), (web["on"]!.GetValue<bool>(), web["mode"]!.GetValue<string>(), web["safeSearch"]!.GetValue<bool>(), web["noPrivate"]!.GetValue<bool>()));
        Assert.Contains(Txt.S("Some websites are blocked", "Einige Webseiten sind gesperrt"), ChildRules.WebLines(web));

        // only these sites
        Phone("""{"type":"update-child","childId":"kai","web":{"onlyAllowed":["wikipedia.org"]}}""");
        Pass();
        Assert.Equal(new[] { "wikipedia.org" }, _host.WebCalls[^1].Web!.OnlyAllowed!);
        Assert.Equal("only", Window()["web"]!["mode"]!.GetValue<string>());

        // a browser the rules do not cover: the phones hear of it once, and the day's report names the minutes
        for (var i = 0; i < 13; i++) Pass("Firefox");
        var told = Assert.Single(Told(), a => a.Kind == AlertKinds.OtherBrowser);
        Assert.Equal((Kai, "Firefox"), (told.ChildSid, told.Detail));
        var today = Phone("""{"type":"get-report","childId":"kai","days":1}""")["days"]![0]!;
        Assert.Equal(1, today["events"]![ActivityEvents.OtherBrowser]!.GetValue<int>());
    }

    [Fact]
    public void TheParentHearsWhenTheNoticeIsGotAroundAndTheReportSaysIt()
    {
        _usage.Add(Kai, Day, 120 * 60);
        Pass(); // the time is up: the notice goes up
        Assert.True(_noticeUp);
        // the child ends GuardianGate's window: no word from it any more
        for (var i = 0; i < 4; i++) { _host.Now = _host.Now.AddSeconds(5); _worker.RunTick(5); }
        Assert.Equal(new[] { Session }, _host.Disconnected); // to the sign-in screen
        var told = Told();
        Assert.Single(told, a => a.Kind == AlertKinds.TimeUp);
        Assert.Single(told, a => a.Kind == AlertKinds.GotAround && a.ChildSid == Kai);
        var today = Phone("""{"type":"get-report","childId":"kai","days":1}""")["days"]![0]!;
        Assert.Equal(1, today["events"]![ActivityEvents.ScreenClosed]!.GetValue<int>());
        Assert.Equal(120, today["usedMinutes"]!.GetValue<int>()); // no more time was had
    }

    [Fact]
    public void ARequestForMoreTimeGoesToThePhoneAndTheAnswerComesBack()
    {
        _host.Now = DateTime.Now; // a request is kept by the PC's own clock
        Pass();
        Told();
        var day = DateOnly.FromDateTime(_host.Now);
        var limit = RuleEngine.LimitMinutes(_store.Load().Links.Single(), day);
        Assert.Equal("ok", _window.Handle(Kai, Session, JsonNode.Parse("""{"type":"ask","minutes":30,"reason":"homework","note":"maths"}""")!.AsObject())["type"]!.GetValue<string>());
        var alert = Assert.Single(Told(), a => a.Kind == AlertKinds.Ask);
        Assert.Equal((Kai, "30|homework|maths"), (alert.ChildSid, alert.Detail));

        // the app asks for the state after the alert and shows the request
        var ask = Child(Phone("""{"type":"get-state"}"""))["ask"]!;
        Assert.Equal(("pending", 30, "homework", "maths"), (ask["status"]!.GetValue<string>(), ask["minutes"]!.GetValue<int>(), ask["reason"]!.GetValue<string>(), ask["note"]!.GetValue<string>()));
        Assert.Equal("pending", Window()["ask"]!["status"]!.GetValue<string>());

        var kai = Child(Phone("""{"type":"answer-ask","childId":"kai","minutes":30}"""));
        Assert.Equal(("approved", 30), (kai["ask"]!["status"]!.GetValue<string>(), kai["extraTodayMinutes"]!.GetValue<int>()));
        var answered = Window();
        Assert.Equal(("approved", 30), (answered["ask"]!["status"]!.GetValue<string>(), answered["ask"]!["given"]!.GetValue<int>())); // the window shows "30 more minutes"
        Assert.Equal(limit + 30, answered["limitMinutes"]!.GetValue<int>());
        Assert.Equal("no request waiting", Err(Phone("""{"type":"answer-ask","childId":"kai","minutes":15}"""))); // answered once
    }

    [Fact]
    public void OptionsFromAPhoneNeedTheParentPinAndThenCount()
    {
        const string fiveMinutes = """{"type":"set-options","signOutAfterMinutes":5}""";
        Assert.Equal("needs-pin", Err(Phone(fiveMinutes))); // no parent PIN on the PC: only the settings window can
        _store.Update(s => s with { ParentPin = ParentPin.Hash(Pin) });
        Assert.Equal("pin-required", Err(Phone(fiveMinutes)));
        Assert.Equal("wrong-pin", Err(Phone("""{"type":"set-options","signOutAfterMinutes":5,"pin":"111111"}""")));
        Assert.Null(_store.Load().SignOutAfterMinutes);
        Assert.Equal(5, Phone($$"""{"type":"set-options","signOutAfterMinutes":5,"pin":"{{Pin}}"}""")["signOutAfterMinutes"]!.GetValue<int>());
        Assert.Equal(5, Window()["signOutAfterMinutes"]!.GetValue<int>()); // the notice tells the child how long the programs stay open

        // behind the sign-in screen with the time used up, the child is really signed out after those 5 minutes
        _usage.Add(Kai, Day, 120 * 60);
        _host.SessionList[0] = _host.SessionList[0] with { Active = false };
        _worker.RunTick(5);
        _host.Now = T0.AddMinutes(4.9);
        _worker.RunTick(5);
        Assert.Empty(_host.LoggedOff);
        _host.Now = T0.AddMinutes(5);
        _worker.RunTick(5);
        Assert.Equal(new[] { Session }, _host.LoggedOff);

        // the filter for the whole PC: stronger without the PIN, off only with it; removing the child needs it too
        Assert.Null(Err(Phone("""{"type":"set-dns","level":"family"}""")));
        Assert.Equal("pin-required", Err(Phone("""{"type":"set-dns","level":"off"}""")));
        Assert.Equal("pin-required", Err(Phone("""{"type":"unlink","childId":"kai"}""")));
        Assert.Equal("pin-required", Err(Phone("""{"type":"set-options","showAppNow":false}""")));
        Assert.Equal("family", _store.Load().DnsFilter);
        Assert.Single(_store.Load().Links);
        Assert.Null(_store.Load().ShowAppNow);

        // the typed PIN is in no file of the PC: only its salted hash is in the settings
        foreach (var file in Directory.GetFiles(_dir)) Assert.DoesNotContain(Pin, File.ReadAllText(file));
    }
}
