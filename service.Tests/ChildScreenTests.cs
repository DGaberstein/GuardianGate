using System.Text.Json.Nodes;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class ChildStateTests
{
    [Fact]
    public void BeforeTheFirstAnswerTheWindowSaysItIsStarting() =>
        Assert.Equal(Txt.S("GuardianGate is starting…", "GuardianGate startet …"), ChildState.Line(false, TimeSpan.FromSeconds(3)));

    [Fact]
    public void AfterTenSecondsOfSilenceItSaysSo()
    {
        var silent = Txt.S("GuardianGate is not answering", "GuardianGate antwortet nicht");
        Assert.Equal(silent, ChildState.Line(true, TimeSpan.FromSeconds(10)));
        Assert.Equal(silent, ChildState.Line(false, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void WhileItAnswersThereIsNoLine() => Assert.Null(ChildState.Line(true, TimeSpan.FromSeconds(4)));
}

public class SignOutDecisionTests
{
    private const string Kai = "S-1-5-21-5";
    private static readonly DateTime T0 = new(2026, 11, 9, 20, 0, 0);

    [Fact]
    public void ScreenGetsAMomentToAppear()
    {
        var c = new ChildSessions();
        Assert.True(c.KeepWhileBlocked(3, Kai, T0));                 // no window yet, first seconds
        Assert.True(c.KeepWhileBlocked(3, Kai, T0.AddSeconds(14)));
        Assert.False(c.KeepWhileBlocked(3, Kai, T0.AddSeconds(20))); // still no window: sign out
    }

    [Fact]
    public void ScreenUpAndInFrontKeepsTheSessionUntilTheParentWaitEnds()
    {
        var c = new ChildSessions();
        c.KeepWhileBlocked(3, Kai, T0);
        for (var s = 2; s < 170; s += 2) c.Report(3, Kai, overlayShown: true, overlayInFront: true, T0.AddSeconds(s));
        Assert.True(c.KeepWhileBlocked(3, Kai, T0.AddSeconds(170)));
        Assert.Equal(10, c.SecondsUntilSignOut(3, T0.AddSeconds(170)));
        c.Report(3, Kai, true, true, T0.AddSeconds(181));
        Assert.False(c.KeepWhileBlocked(3, Kai, T0.AddSeconds(181))); // 3 minutes are over
    }

    [Fact]
    public void KilledWindowSignsOut()
    {
        var c = new ChildSessions();
        c.KeepWhileBlocked(3, Kai, T0);
        c.Report(3, Kai, true, true, T0.AddSeconds(4));
        Assert.True(c.KeepWhileBlocked(3, Kai, T0.AddSeconds(15)));
        Assert.False(c.KeepWhileBlocked(3, Kai, T0.AddSeconds(30))); // no report for 26 s
    }

    [Fact]
    public void ScreenPushedBehindAnotherWindowSignsOut()
    {
        var c = new ChildSessions();
        c.KeepWhileBlocked(3, Kai, T0);
        c.Report(3, Kai, true, true, T0.AddSeconds(16));
        for (var s = 18; s <= 30; s += 2) c.Report(3, Kai, true, false, T0.AddSeconds(s));
        Assert.False(c.KeepWhileBlocked(3, Kai, T0.AddSeconds(30)));
    }

    [Fact]
    public void ScreenNotShownSignsOut()
    {
        var c = new ChildSessions();
        c.KeepWhileBlocked(3, Kai, T0);
        c.Report(3, Kai, overlayShown: false, overlayInFront: false, T0.AddSeconds(18));
        Assert.False(c.KeepWhileBlocked(3, Kai, T0.AddSeconds(20)));
    }

    [Fact]
    public void AnotherAccountCannotStandInForTheChild()
    {
        var c = new ChildSessions();
        c.KeepWhileBlocked(3, Kai, T0);
        c.Report(3, "S-1-5-21-other", true, true, T0.AddSeconds(18));
        Assert.False(c.KeepWhileBlocked(3, Kai, T0.AddSeconds(20)));
    }

    [Fact]
    public void UnblockingStartsAFreshWaitNextTime()
    {
        var c = new ChildSessions();
        c.KeepWhileBlocked(3, Kai, T0);
        c.Unblocked(3);
        Assert.True(c.KeepWhileBlocked(3, Kai, T0.AddMinutes(10)));
        Assert.Equal(180, c.SecondsUntilSignOut(3, T0.AddMinutes(10)));
    }
}

[Collection("data-dir")]
public class ChildRequestTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-child-" + Guid.NewGuid().ToString("N"));
    private const string KaiSid = "S-1-5-21-5", ParentSid = "S-1-5-21-1", OtherAdultSid = "S-1-5-21-2";
    private static readonly List<WinAccount> Accounts = new()
    {
        new("Admin", ParentSid, true), new("Kai", KaiSid, false), new("Guest", OtherAdultSid, false),
    };
    private DateTime _now = new(2026, 11, 9, 16, 0, 0); // Monday afternoon
    private readonly List<string> _audit = new();
    private readonly SettingsStore _store = new();

    private sealed class FakePasswords : IPasswordCheck
    {
        public string? Check(string user, string password) => (user, password) switch
        {
            ("Admin", "right") => ParentSid,
            ("Guest", "guest") => OtherAdultSid, // a real account, but not a parent
            _ => null,
        };
    }

    public ChildRequestTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", KaiSid, 60) }));
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private ChildRequests Make(int usedMinutes) =>
        new(_store, (_, _) => usedMinutes * 60, () => Accounts, new FakePasswords(), new ChildSessions(), () => _now, _audit.Add);

    private static JsonObject Msg(string json) => JsonNode.Parse(json)!.AsObject();

    [Fact]
    public void StatusSaysHowLongTheProgramsStayOpen()
    {
        var r = Make(70);
        Assert.Equal(10, r.Handle(KaiSid, 2, Msg("""{"type":"status"}"""))["signOutAfterMinutes"]!.GetValue<int>());
        _store.Update(s => s with { SignOutAfterMinutes = 0 });
        Assert.Equal(0, r.Handle(KaiSid, 2, Msg("""{"type":"status"}"""))["signOutAfterMinutes"]!.GetValue<int>());
        Assert.DoesNotContain("Save", BlockScreen.ProgramsText(0));
        Assert.Contains("30", BlockScreen.ProgramsText(30));
    }

    [Fact]
    public void StatusSaysWhichWebsiteRuleIsReallySet()
    {
        var r = Make(10);
        JsonNode Web() => r.Handle(KaiSid, 2, Msg("""{"type":"status"}"""))["web"]!;
        Assert.False(Web()["on"]!.GetValue<bool>());

        _store.Update(s => s with { Links = s.Links.Select(l => l with { Web = new WebFilterSettings(Blocked: new() { "game.com" }, SafeSearch: false, NoPrivateWindows: true) }).ToList() });
        var w = Web();
        Assert.True(w["on"]!.GetValue<bool>());
        Assert.Equal("block", w["mode"]!.GetValue<string>());
        Assert.False(w["safeSearch"]!.GetValue<bool>());
        Assert.True(w["noPrivate"]!.GetValue<bool>());
        Assert.Equal(new[] { Txt.S("Some websites are blocked", "Einige Webseiten sind gesperrt"), Txt.S("Private windows are off", "Private Fenster sind aus") },
            ChildRules.WebLines(w));

        _store.Update(s => s with { Links = s.Links.Select(l => l with { Web = new WebFilterSettings(OnlyAllowed: new() { "school.edu" }, NoPrivateWindows: false) }).ToList() });
        Assert.Equal(new[] { Txt.S("Only chosen websites work", "Nur ausgewählte Webseiten gehen"), Txt.S("Safe search is on", "Sichere Suche ist an") },
            ChildRules.WebLines(Web()));

        _store.Update(s => s with { Links = s.Links.Select(l => l with { Web = new WebFilterSettings(SafeSearch: true, NoPrivateWindows: false) }).ToList() });
        Assert.Equal("none", Web()["mode"]!.GetValue<string>()); // no list: nothing is said to be blocked
        Assert.Equal(new[] { Txt.S("Safe search is on", "Sichere Suche ist an") }, ChildRules.WebLines(Web()));
        Assert.Empty(ChildRules.WebLines(null));
        Assert.Empty(ChildRules.WebLines(JsonValue.Create(false)));
        Assert.DoesNotContain(Txt.S("Adult websites are blocked", "Seiten für Erwachsene sind gesperrt"), ChildRules.WebLines(JsonValue.Create(true)));
    }

    [Fact]
    public void StatusIsForTheCallerOnly()
    {
        var r = Make(70);
        var s = r.Handle(KaiSid, 2, Msg("""{"type":"status"}"""));
        Assert.True(s["linked"]!.GetValue<bool>());
        Assert.Equal("OutOfTime", s["verdict"]!.GetValue<string>());
        Assert.Equal("Admin", s["parents"]![0]!.GetValue<string>());
        Assert.Single(s["parents"]!.AsArray());
        Assert.False(r.Handle(ParentSid, 1, Msg("""{"type":"status"}"""))["linked"]!.GetValue<bool>());
    }

    [Fact]
    public void ParentGivesMoreTime()
    {
        var r = Make(70);
        var login = r.Handle(KaiSid, 2, Msg("""{"type":"parent-login","user":"Admin","password":"right"}"""));
        Assert.True(login["ok"]!.GetValue<bool>());
        var token = login["token"]!.GetValue<string>();
        var act = r.Handle(KaiSid, 2, Msg($$"""{"type":"parent-action","token":"{{token}}","action":"extra","minutes":30}"""));
        Assert.True(act["ok"]!.GetValue<bool>());
        Assert.Equal("Allowed", r.Handle(KaiSid, 2, Msg("""{"type":"status"}"""))["verdict"]!.GetValue<string>());
        Assert.Contains(_audit, a => a.Contains("Admin") && a.Contains("extra 30"));
    }

    [Fact]
    public void ParentUnlocksAndSkipsBedtime()
    {
        _store.Update(s => s with { Links = s.Links.Select(l => l with { Locked = true }).ToList() });
        _now = new DateTime(2026, 11, 9, 21, 30, 0);
        var r = Make(0);
        var token = r.Handle(KaiSid, 2, Msg("""{"type":"parent-login","user":"Admin","password":"right"}"""))["token"]!.GetValue<string>();
        r.Handle(KaiSid, 2, Msg($$"""{"type":"parent-action","token":"{{token}}","action":"unlock"}"""));
        Assert.Equal("Bedtime", r.Handle(KaiSid, 2, Msg("""{"type":"status"}"""))["verdict"]!.GetValue<string>());
        r.Handle(KaiSid, 2, Msg($$"""{"type":"parent-action","token":"{{token}}","action":"skip-bedtime"}"""));
        Assert.Equal("Allowed", r.Handle(KaiSid, 2, Msg("""{"type":"status"}"""))["verdict"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("Admin", "wrong")]
    [InlineData("Guest", "guest")] // correct password, but not an administrator
    [InlineData("Kai", "anything")]
    [InlineData("", "")]
    public void OnlyARealParentPasswordWorks(string user, string password)
    {
        var r = Make(70);
        var login = r.Handle(KaiSid, 2, new JsonObject { ["type"] = "parent-login", ["user"] = user, ["password"] = password });
        Assert.False(login["ok"]!.GetValue<bool>());
        Assert.Null(login["token"]);
    }

    [Fact]
    public void FiveWrongTriesMeanAWait()
    {
        var r = Make(70);
        for (var i = 0; i < 4; i++)
            Assert.Equal("wrong", r.Handle(KaiSid, 2, Msg("""{"type":"parent-login","user":"Admin","password":"x"}"""))["error"]!.GetValue<string>());
        var fifth = r.Handle(KaiSid, 2, Msg("""{"type":"parent-login","user":"Admin","password":"x"}"""));
        Assert.Equal("wait", fifth["error"]!.GetValue<string>());
        Assert.Equal(60, fifth["waitSeconds"]!.GetValue<int>());
        // Even the right password is refused during the wait.
        Assert.False(r.Handle(KaiSid, 2, Msg("""{"type":"parent-login","user":"Admin","password":"right"}"""))["ok"]!.GetValue<bool>());
        _now = _now.AddSeconds(61);
        Assert.True(r.Handle(KaiSid, 2, Msg("""{"type":"parent-login","user":"Admin","password":"right"}"""))["ok"]!.GetValue<bool>());
    }

    [Fact]
    public void TokensExpireAndStayInTheirSession()
    {
        var r = Make(70);
        var token = r.Handle(KaiSid, 2, Msg("""{"type":"parent-login","user":"Admin","password":"right"}"""))["token"]!.GetValue<string>();
        Assert.False(r.Handle(KaiSid, 5, Msg($$"""{"type":"parent-action","token":"{{token}}","action":"extra","minutes":30}"""))["ok"]!.GetValue<bool>());
        _now = _now.AddMinutes(3);
        Assert.False(r.Handle(KaiSid, 2, Msg($$"""{"type":"parent-action","token":"{{token}}","action":"extra","minutes":30}"""))["ok"]!.GetValue<bool>());
        Assert.False(r.Handle(KaiSid, 2, Msg("""{"type":"parent-action","token":"made-up","action":"unlock"}"""))["ok"]!.GetValue<bool>());
    }

    [Fact]
    public void UnknownActionIsRefused()
    {
        var r = Make(70);
        var token = r.Handle(KaiSid, 2, Msg("""{"type":"parent-login","user":"Admin","password":"right"}"""))["token"]!.GetValue<string>();
        Assert.Equal("error", r.Handle(KaiSid, 2, Msg($$"""{"type":"parent-action","token":"{{token}}","action":"uninstall"}"""))["type"]!.GetValue<string>());
        Assert.Equal("error", r.Handle(KaiSid, 2, Msg("""{"type":"format-disk"}"""))["type"]!.GetValue<string>());
    }
}
