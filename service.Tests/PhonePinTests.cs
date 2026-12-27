using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GuardianGate.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GuardianGate.Service.Tests;

// From a phone, the actions that take protection away (unlink, link, filter off, sign-out options) need the
// parent PIN. The settings window on the PC works as before.
[Collection("data-dir")]
public class PhonePinTests : IDisposable
{
    private const string Kai = "S-1-5-21-5", Pin = "482916";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-ppin-" + Guid.NewGuid().ToString("N"));
    private readonly SettingsStore _store = new();
    private DateTime _now = new(2026, 11, 9, 16, 0, 0);

    public PhonePinTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 60) }) { DnsFilter = "family" });
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private void SetPin() => _store.Update(s => s with { ParentPin = ParentPin.Hash(Pin) });
    private CommandHandler Phone() => new(_store, () => new() { new("Kai", Kai, false) }, (_, _) => 0, () => _now);
    private static string? Err(JsonObject r) => r["type"]!.GetValue<string>() == "error" ? r["error"]!.GetValue<string>() : null;

    [Fact]
    public void WithoutAParentPinAPhoneCannotUnlink()
    {
        var r = Phone().Handle("""{"type":"unlink","childId":"kai"}""", fromPhone: true, phoneId: "p1");
        Assert.Equal("needs-pin", Err(r));
        Assert.Single(_store.Load().Links);
    }

    [Fact]
    public void AWrongPinIsRefusedAndTheRightOneWorks()
    {
        SetPin();
        var h = Phone();
        Assert.Equal("pin-required", Err(h.Handle("""{"type":"unlink","childId":"kai"}""", true, "p1")));
        Assert.Equal("wrong-pin", Err(h.Handle("""{"type":"unlink","childId":"kai","pin":"111111"}""", true, "p1")));
        Assert.Single(_store.Load().Links);
        Assert.Null(Err(h.Handle("""{"type":"unlink","childId":"kai","pin":"482916"}""", true, "p1")));
        Assert.Empty(_store.Load().Links);
    }

    [Fact]
    public void AfterFiveWrongPinsThatPhoneWaitsAndOthersDoNot()
    {
        SetPin();
        var h = Phone();
        for (var i = 0; i < ChildRequests.MaxFailures; i++) h.Handle("""{"type":"set-dns","level":"off","pin":"111111"}""", true, "p1");
        var blocked = h.Handle("""{"type":"set-dns","level":"off","pin":"482916"}""", true, "p1");
        Assert.Equal("wrong-pin", Err(blocked));
        Assert.True(blocked["waitSeconds"]!.GetValue<int>() > 0);
        Assert.Equal("family", _store.Load().DnsFilter);

        Assert.Null(Err(h.Handle("""{"type":"set-dns","level":"off","pin":"482916"}""", true, "p2")));
        Assert.Equal("off", _store.Load().DnsFilter);

        _now = _now.AddMinutes(2);
        Assert.Null(Err(h.Handle("""{"type":"set-dns","level":"family","pin":"482916"}""", true, "p1")));
    }

    [Fact]
    public void AStrongerFilterNeedsNoPinButOffDoes()
    {
        SetPin();
        var h = Phone();
        Assert.Null(Err(h.Handle("""{"type":"set-dns","level":"malware"}""", true, "p1")));
        Assert.Equal("pin-required", Err(h.Handle("""{"type":"set-dns","level":"off"}""", true, "p1")));
        Assert.Equal("malware", _store.Load().DnsFilter);
    }

    [Fact]
    public void LinkAndSignOutOptionsFromAPhoneNeedThePin()
    {
        SetPin();
        var h = Phone();
        Assert.Equal("pin-required", Err(h.Handle("""{"type":"link","user":"kai"}""", true, "p1")));
        Assert.Equal("pin-required", Err(h.Handle("""{"type":"set-options","signOutAfterMinutes":0}""", true, "p1")));
        var ok = h.Handle("""{"type":"set-options","signOutAfterMinutes":30,"pin":"482916"}""", true, "p1");
        Assert.Equal(30, ok["signOutAfterMinutes"]!.GetValue<int>());
    }

    [Fact]
    public void NamingTheAppInFrontIsChangedFromAPhoneOnlyWithThePin()
    {
        // without a parent PIN on the PC a phone cannot change it at all
        Assert.Equal("needs-pin", Err(Phone().Handle("""{"type":"set-options","showAppNow":false}""", true, "p1")));
        SetPin();
        var h = Phone();
        Assert.Equal("pin-required", Err(h.Handle("""{"type":"set-options","showAppNow":false}""", true, "p1")));
        Assert.Equal("wrong-pin", Err(h.Handle("""{"type":"set-options","showAppNow":false,"pin":"111111"}""", true, "p1")));
        Assert.Null(_store.Load().ShowAppNow);
        var off = h.Handle("""{"type":"set-options","showAppNow":false,"pin":"482916"}""", true, "p1");
        Assert.False(off["showAppNow"]!.GetValue<bool>());
        Assert.False(_store.Load().ShowAppNow);
        // turning it on again is a change of the same option: the PIN again
        Assert.Equal("pin-required", Err(h.Handle("""{"type":"set-options","showAppNow":true}""", true, "p1")));
        Assert.False(_store.Load().ShowAppNow);
        Assert.Null(Err(h.Handle("""{"type":"set-options","showAppNow":true,"pin":"482916"}""", true, "p1")));
        Assert.True(_store.Load().ShowAppNow);
        Assert.True(CommandHandler.NeedsPin("set-options", JsonNode.Parse("""{"type":"set-options","showAppNow":true}""")!.AsObject()));
    }

    [Fact]
    public void TheSettingsWindowOnThePcNeedsNoPin()
    {
        SetPin();
        var pc = new CommandHandler(_store, () => new() { new("Kai", Kai, false) }, (_, _) => 0, () => _now, pcWindow: true);
        Assert.Null(Err(pc.Handle("""{"type":"set-dns","level":"off"}""")));
        Assert.Null(Err(pc.Handle("""{"type":"unlink","childId":"kai"}""")));
        Assert.Empty(_store.Load().Links);
    }

    [Fact]
    public void EverydayPhoneActionsNeedNoPin()
    {
        SetPin();
        var h = Phone();
        Assert.Null(Err(h.Handle("""{"type":"extra-time","childId":"kai","minutes":15}""", true, "p1")));
        Assert.Null(Err(h.Handle("""{"type":"update-child","childId":"kai","locked":true}""", true, "p1")));
    }

    // What only the PC itself does: the settings window's own commands (PcBridge) for the parent PIN, pairing and
    // removing phones, protection on and off, updates, the home link, adding a child with a Windows account and
    // uninstalling. None of them is a command a phone can send, with or without the PIN.
    [Fact]
    public void WhatOnlyThePcDoesIsNoCommandAPhoneCanSend()
    {
        SetPin();
        var h = Phone();
        var settings = Path.Combine(_dir, "settings.json");
        var before = File.ReadAllText(settings);
        var bridge = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "PcBridge.cs"));
        var pcOnly = Regex.Matches(bridge, @"case ""([a-z-]+)"":").Select(m => m.Groups[1].Value).Distinct().ToList();
        foreach (var name in new[] { "set-pin", "clear-pin", "pair-phone", "remove-phone", "set-protection", "set-auto-update", "set-local-link", "add-child", "open-uninstall" })
            Assert.Contains(name, pcOnly); // the commands of the bridge were found
        foreach (var name in pcOnly)
        {
            var r = h.Handle($$"""{"type":"{{name}}","pin":"{{Pin}}","on":false,"id":"p1","sid":"{{Kai}}","text":"x"}""", fromPhone: true, phoneId: "p1");
            Assert.Equal("unknown type", Err(r));
        }
        Assert.Equal(before, File.ReadAllText(settings)); // nothing was changed, the parent PIN included
        Assert.NotNull(_store.Load().ParentPin);
    }

    [Fact]
    public void MessagesThroughTheRelayCountAsFromAPhone()
    {
        var key = PhoneCrypto.NewKey();
        var file = new PhoneKeyFile(new() { ["p1"] = PhoneCrypto.ToBase64Url(key) }, new());
        var utc = DateTime.UtcNow;
        var ch = new PhoneChannel("fam", () => file, f => file = f(file), () => utc);
        var body = System.Text.Json.JsonSerializer.Serialize(new { type = "unlink", childId = "kai", ts = new DateTimeOffset(utc).ToUnixTimeMilliseconds(), id = "u1" });
        var raw = new JsonObject { ["e"] = PhoneCrypto.Seal(key, "fam", PhoneCrypto.ToPc, body) }.ToJsonString();
        var sealedReply = PhoneCommands.Answer(ch, Phone(), "p1", raw, NullLogger.Instance, new(), "test");
        var inner = JsonNode.Parse(PhoneCrypto.Open(key, "fam", PhoneCrypto.ToPhone, JsonNode.Parse(sealedReply!)!["e"]!.GetValue<string>())!)!.AsObject();
        Assert.Equal("needs-pin", Err(inner));
        Assert.Single(_store.Load().Links);
    }
}
