using System.Text.Json;
using System.Text.Json.Nodes;
using GuardianGate.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GuardianGate.Service.Tests;

// "More time" counts once: a command id is done once, a recorded message is refused on any connection,
// and extra time per child and day stops at the cap.
[Collection("data-dir")]
public class CommandOnceTests : IDisposable
{
    private const string Family = "fabc";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-once-" + Guid.NewGuid().ToString("N"));
    private readonly string _kidSid = "S-1-5-21-" + Random.Shared.Next(100000, 999999);
    private readonly WinAccount _kid;
    private static readonly DateTime Now = new(2026, 11, 9, 15, 0, 0);
    private readonly byte[] _key = PhoneCrypto.NewKey();
    private PhoneKeyFile _file;
    private readonly SettingsStore _store = new();

    public CommandOnceTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _kid = new("kid", _kidSid, false);
        _file = new(new() { ["p1"] = PhoneCrypto.ToBase64Url(_key) }, new());
        _store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", _kidSid, 60) }));
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private CommandHandler Handler() => new(_store, () => new() { _kid }, (_, _) => 0, () => Now);
    private PhoneChannel Channel() => new(Family, () => _file, f => _file = f(_file));

    private string FromPhone(object body) =>
        new JsonObject { ["e"] = PhoneCrypto.Seal(_key, Family, PhoneCrypto.ToPc, JsonSerializer.Serialize(body)) }.ToJsonString();

    private static long Ms() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private JsonObject? Send(PhoneChannel ch, string raw)
    {
        var sealedReply = PhoneCommands.Answer(ch, Handler(), "p1", raw, NullLogger.Instance, new(), "test");
        if (sealedReply == null) return null;
        var e = JsonNode.Parse(sealedReply)!["e"]!.GetValue<string>();
        return JsonNode.Parse(PhoneCrypto.Open(_key, Family, PhoneCrypto.ToPhone, e)!)!.AsObject();
    }

    private ChildLink Kai => _store.Load().Links.Single();
    private int ExtraToday => RuleEngine.ExtraToday(Kai, DateOnly.FromDateTime(Now));

    [Fact]
    public void TheSameCommandIdTwiceAddsOnce()
    {
        var ch = Channel();
        var first = Send(ch, FromPhone(new { type = "extra-time", childId = "kai", minutes = 30, reqId = 1, ts = Ms(), id = "m1", cmdId = "c1" }));
        // "Try again" after a timeout: a new message (new id), the same command id.
        var again = Send(ch, FromPhone(new { type = "extra-time", childId = "kai", minutes = 30, reqId = 2, ts = Ms(), id = "m2", cmdId = "c1" }));
        Assert.Equal("state", first!["type"]!.GetValue<string>());
        Assert.Equal("state", again!["type"]!.GetValue<string>());
        Assert.Equal(2, again["reqId"]!.GetValue<int>());
        Assert.Equal(30, ExtraToday);
        // A new action gets a new id and counts.
        Send(ch, FromPhone(new { type = "extra-time", childId = "kai", minutes = 30, reqId = 3, ts = Ms(), id = "m3", cmdId = "c2" }));
        Assert.Equal(60, ExtraToday);
    }

    [Fact]
    public void AMessageSeenOnOneConnectionIsRefusedOnAnother()
    {
        var recorded = FromPhone(new { type = "extra-time", childId = "kai", minutes = 60, ts = Ms(), id = "rec" });
        Assert.NotNull(Send(Channel(), recorded));
        Assert.Null(Send(Channel(), recorded)); // a new connection (relay reconnect or the home link)
        Assert.Null(Channel().Open("p1", recorded, out var why));
        Assert.Equal("replayed", why);
        Assert.Equal(60, ExtraToday);
    }

    [Fact]
    public void PhoneExtraStopsAtTheCapAndThenSaysSo()
    {
        var h = Handler();
        h.Handle("""{"type":"extra-time","childId":"kai","minutes":120}""");
        var partly = h.Handle("""{"type":"extra-time","childId":"kai","minutes":120}""");
        Assert.Equal("state", partly["type"]!.GetValue<string>());
        Assert.Equal(180, ExtraToday);
        Assert.Equal(180, partly["children"]![0]!["extraTodayMinutes"]!.GetValue<int>());
        Assert.Equal(180, partly["children"]![0]!["extraCapMinutes"]!.GetValue<int>());
        var full = h.Handle("""{"type":"extra-time","childId":"kai","minutes":15,"reqId":4}""");
        Assert.Equal("error", full["type"]!.GetValue<string>());
        Assert.Equal("extra-cap", full["error"]!.GetValue<string>());
        Assert.Equal(4, full["reqId"]!.GetValue<int>());
        Assert.Equal(180, ExtraToday);
        // Taking time back still works at the cap.
        h.Handle("""{"type":"extra-time","childId":"kai","minutes":-30}""");
        Assert.Equal(150, ExtraToday);
    }

    [Fact]
    public void TheCapCanBeChangedPerChild()
    {
        var h = Handler();
        var s = h.Handle("""{"type":"update-child","childId":"kai","extraCapMinutes":30}""");
        Assert.Equal(30, s["children"]![0]!["extraCapMinutes"]!.GetValue<int>());
        h.Handle("""{"type":"extra-time","childId":"kai","minutes":60}""");
        Assert.Equal(30, ExtraToday);
    }

    [Fact]
    public void ASettingsFileWithoutTheCapGets180()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"),
            "{\"Links\":[{\"ChildId\":\"kai\",\"ChildName\":\"Kai\",\"Sid\":\"" + _kidSid + "\",\"DailyLimitMinutes\":60}],\"Version\":2}");
        File.Delete(Path.Combine(_dir, "settings.json.bak"));
        var link = new SettingsStore().Load().Links.Single();
        Assert.Null(link.ExtraCapMinutes);
        Assert.Equal(180, RuleEngine.ExtraCap(link));
    }

    [Fact]
    public void AnsweredRequestsUseTheSameCap()
    {
        var day = DateOnly.FromDateTime(Now);
        _store.Update(s => s with { Links = s.Links.Select(l => l with { ExtraMinutes = 170, ExtraDate = day }).ToList() });
        Assert.Null(AskBox.Send(_kidSid, 30, "homework", null, DateTime.Now));
        var s = Handler().Handle("""{"type":"answer-ask","childId":"kai","minutes":30}""");
        Assert.Equal("state", s["type"]!.GetValue<string>());
        Assert.Equal(180, ExtraToday);
        Assert.Equal(10, AskBox.For(_kidSid)!.Given);

        AskBox.Dismiss(_kidSid);
        Assert.Null(AskBox.Send(_kidSid, 15, "game", null, DateTime.Now));
        var full = Handler().Handle("""{"type":"answer-ask","childId":"kai","minutes":15}""");
        Assert.Equal("extra-cap", full["error"]!.GetValue<string>());
        Assert.Equal("pending", AskBox.For(_kidSid)!.Status); // still waiting: the parent can say no instead
        Assert.Equal(180, ExtraToday);
    }

    private sealed class Passwords : IPasswordCheck
    {
        public string? Check(string user, string password) => user == "Admin" && password == "right" ? "S-1-5-21-1" : null;
    }

    [Fact]
    public void TheChildScreenUsesTheSameCap()
    {
        var r = new ChildRequests(_store, (_, _) => 0, () => new() { new("Admin", "S-1-5-21-1", true), _kid }, new Passwords(), new ChildSessions(), () => Now);
        var token = r.Handle(_kidSid, 2, JsonNode.Parse("""{"type":"parent-login","user":"Admin","password":"right"}""")!.AsObject())["token"]!.GetValue<string>();
        JsonObject Extra(int m) => r.Handle(_kidSid, 2, JsonNode.Parse($$"""{"type":"parent-action","token":"{{token}}","action":"extra","minutes":{{m}}}""")!.AsObject());
        Assert.True(Extra(60)["ok"]!.GetValue<bool>());
        Assert.True(Extra(60)["ok"]!.GetValue<bool>());
        Assert.True(Extra(240)["ok"]!.GetValue<bool>());
        Assert.Equal(180, ExtraToday);
        var full = Extra(15);
        Assert.False(full["ok"]!.GetValue<bool>());
        Assert.Equal("extra-cap", full["error"]!.GetValue<string>());
        Assert.Equal(180, full["capMinutes"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(0, 30, 30, 30)]
    [InlineData(170, 30, 180, 10)]
    [InlineData(180, 30, 180, 0)]
    [InlineData(200, 15, 200, 0)]   // above a lowered cap: no more, but nothing taken away
    [InlineData(60, -90, 0, -60)]
    public void AddExtraClampsTheDay(int before, int minutes, int after, int added)
    {
        var day = new DateOnly(2026, 11, 9);
        var l = new ChildLink("k", "K", "S", 60, ExtraMinutes: before, ExtraDate: day);
        var next = RuleEngine.AddExtra(l, day, minutes, out var got);
        Assert.Equal(after, next.ExtraMinutes);
        Assert.Equal(added, got);
        Assert.Equal(30, RuleEngine.ExtraToday(RuleEngine.AddExtra(l, day.AddDays(1), 30, out _), day.AddDays(1))); // a new day starts at 0
    }
}
