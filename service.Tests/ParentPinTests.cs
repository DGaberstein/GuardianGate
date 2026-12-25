using System.Text.Json.Nodes;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class ParentPinHashTests
{
    [Fact]
    public void HashAndVerify()
    {
        var h = ParentPin.Hash("482916");
        Assert.Equal(200_000, h.Iterations);
        Assert.Equal(16, Convert.FromBase64String(h.Salt).Length);
        Assert.True(ParentPin.Verify(h, "482916"));
        Assert.False(ParentPin.Verify(h, "482917"));
        Assert.False(ParentPin.Verify(null, "482916"));
        Assert.NotEqual(h.Salt, ParentPin.Hash("482916").Salt);
    }

    [Theory]
    [InlineData("123456", true)]
    [InlineData("123456789012", true)]
    [InlineData("12345", false)]
    [InlineData("1234567890123", false)]
    [InlineData("12a456", false)]
    [InlineData("12 456", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void PinIsSixToTwelveDigits(string? pin, bool ok) => Assert.Equal(ok, ParentPin.IsValid(pin));
}

// The parent PIN on the child's screen: with a PIN set the Windows password is not accepted there, the PIN can only
// unlock, give more time or skip bedtime, wrong tries are kept on disk and the phone clears them.
[Collection("data-dir")]
public class ParentPinTests : IDisposable
{
    private const string Kai = "S-1-5-21-5", Parent = "S-1-5-21-1", Pin = "482916";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-pin-" + Guid.NewGuid().ToString("N"));
    private sealed class Passwords : IPasswordCheck { public string? Check(string u, string p) => p == "right" ? Parent : null; }
    private DateTime _now = new(2026, 11, 9, 16, 0, 0);
    private readonly SettingsStore _store = new();
    private readonly List<(string Sid, string Kind, string? Detail)> _alerts = new();
    private readonly List<string> _audit = new();

    public ParentPinTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 60) }));
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private void SetPin() => _store.Update(s => s with { ParentPin = ParentPin.Hash(Pin) });

    private ChildRequests Requests() => new(_store, (_, _) => 3600, () => new() { new("Admin", Parent, true), new("Kai", Kai, false) },
        new Passwords(), new ChildSessions(), () => _now, _audit.Add, alert: (s, k, d) => _alerts.Add((s, k, d)));

    private static JsonObject Msg(string json) => JsonNode.Parse(json)!.AsObject();
    private static JsonObject PinLogin(string pin) => new() { ["type"] = "parent-login", ["pin"] = pin };
    private static readonly JsonObject PasswordLogin = Msg("""{"type":"parent-login","user":"Admin","password":"right"}""");

    [Fact]
    public void WithAPinOnlyThePinWorks()
    {
        SetPin();
        var r = Requests();
        var refused = r.Handle(Kai, 2, PasswordLogin.DeepClone().AsObject());
        Assert.False(refused["ok"]!.GetValue<bool>());
        Assert.Equal("pin", refused["error"]!.GetValue<string>());

        var wrong = r.Handle(Kai, 2, PinLogin("111111"));
        Assert.Equal("wrong", wrong["error"]!.GetValue<string>());

        var ok = r.Handle(Kai, 2, PinLogin(Pin));
        Assert.True(ok["ok"]!.GetValue<bool>());
        Assert.Equal((Kai, AlertKinds.ParentUsed, (string?)"PIN"), _alerts[^1]);
    }

    [Fact]
    public void WithoutAPinTheWindowsPasswordWorks()
    {
        var r = Requests();
        Assert.True(r.Handle(Kai, 2, PasswordLogin.DeepClone().AsObject())["ok"]!.GetValue<bool>());
        Assert.False(r.Handle(Kai, 2, PinLogin(Pin))["ok"]!.GetValue<bool>());
    }

    [Fact]
    public void StatusSaysHowAParentSignsIn()
    {
        var r = Requests();
        var before = r.Handle(Kai, 2, Msg("""{"type":"status"}"""));
        Assert.Equal("password", before["auth"]!.GetValue<string>());
        Assert.Single(before["parents"]!.AsArray());

        SetPin();
        var after = r.Handle(Kai, 2, Msg("""{"type":"status"}"""));
        Assert.Equal("pin", after["auth"]!.GetValue<string>());
        Assert.Empty(after["parents"]!.AsArray());
    }

    [Fact]
    public void APinSignInCanOnlyUnlockGiveTimeOrSkipBedtime()
    {
        SetPin();
        var r = Requests();
        var token = r.Handle(Kai, 2, PinLogin(Pin))["token"]!.GetValue<string>();
        JsonObject Act(string action, int minutes = 0) =>
            r.Handle(Kai, 2, new JsonObject { ["type"] = "parent-action", ["token"] = token, ["action"] = action, ["minutes"] = minutes });

        var before = _store.Load();
        foreach (var other in new[] { "lock", "unlink", "set-pin", "clear-pin", "update-child", "set-protection" })
            Assert.NotEqual(true, Act(other)["ok"]?.GetValue<bool>());
        Assert.Equal(before.Links.Single(), _store.Load().Links.Single());
        Assert.NotNull(_store.Load().ParentPin);

        Assert.True(Act("extra", 15)["ok"]!.GetValue<bool>());
        Assert.True(Act("unlock")["ok"]!.GetValue<bool>());
        Assert.True(Act("skip-bedtime")["ok"]!.GetValue<bool>());
        Assert.Equal(15, _store.Load().Links.Single().ExtraMinutes);
    }

    [Fact]
    public void WrongTriesSurviveANewChildRequests()
    {
        SetPin();
        var r = Requests();
        for (var i = 0; i < ChildRequests.MaxFailures; i++) r.Handle(Kai, 2, PinLogin("111111"));

        var again = Requests().Handle(Kai, 2, PinLogin(Pin));
        Assert.False(again["ok"]!.GetValue<bool>());
        Assert.Equal("wait", again["error"]!.GetValue<string>());
    }

    [Fact]
    public void MoreTimeFromThePhoneClearsTheWrongTries()
    {
        SetPin();
        var r = Requests();
        for (var i = 0; i < ChildRequests.MaxFailures; i++) r.Handle(Kai, 2, PinLogin("111111"));
        Assert.Equal("wait", r.Handle(Kai, 2, PinLogin(Pin))["error"]!.GetValue<string>());

        var phone = new CommandHandler(_store, () => new() { new("Kai", Kai, false) }, (_, _) => 0, () => _now);
        Assert.Equal("state", phone.Handle("""{"type":"extra-time","childId":"kai","minutes":15}""")["type"]!.GetValue<string>());

        Assert.True(Requests().Handle(Kai, 2, PinLogin(Pin))["ok"]!.GetValue<bool>());
    }

    [Fact]
    public void NoAlertOrAuditContainsTypedText()
    {
        SetPin();
        var r = Requests();
        for (var i = 0; i < 6; i++)
        {
            r.Handle(Kai, 2, PinLogin("777333"));
            r.Handle(Kai, 2, Msg("""{"type":"parent-login","user":"secret-typed","password":"secret-pass"}"""));
            _now = _now.AddMinutes(31);
        }
        r.Handle(Kai, 2, PinLogin(Pin));
        Assert.NotEmpty(_audit);
        Assert.NotEmpty(_alerts);
        foreach (var typed in new[] { "777333", Pin, "secret-typed", "secret-pass" })
        {
            Assert.DoesNotContain(_audit, a => a.Contains(typed));
            Assert.DoesNotContain(_alerts, a => a.Detail != null && a.Detail.Contains(typed));
        }
        Assert.DoesNotContain(Pin, File.ReadAllText(Path.Combine(_dir, "settings.json")));
    }

    [Fact]
    public void SettingsWithAPinRoundTripAndAnOldFileLoads()
    {
        SetPin();
        var loaded = new SettingsStore().Load();
        Assert.True(ParentPin.Verify(loaded.ParentPin, Pin));

        File.WriteAllText(Path.Combine(_dir, "settings.json"),
            """{"Links":[{"ChildId":"kai","ChildName":"Kai","Sid":"S-1-5-21-5","DailyLimitMinutes":60}],"Version":2}""");
        File.Delete(Path.Combine(_dir, "settings.json.bak"));
        var old = new SettingsStore().Load();
        Assert.Null(old.ParentPin);
        Assert.Single(old.Links);
    }
}
