using System.Text.Json.Nodes;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class AlertQueueTests
{
    private static List<Alert> Drain(Alerts a)
    {
        var list = new List<Alert>();
        while (a.Reader.TryRead(out var x)) list.Add(x);
        return list;
    }

    [Fact]
    public void TimeUpIsSentOncePerChildAndDay()
    {
        var a = new Alerts();
        a.Raise(AlertKinds.TimeUp, "kai");
        a.Raise(AlertKinds.TimeUp, "kai");
        a.Raise(AlertKinds.TimeUp, "mia");
        a.Raise(AlertKinds.Bedtime, "kai");
        Assert.Equal(3, Drain(a).Count);
    }

    [Fact]
    public void ANewLimitAfterMoreTimeGivesANewTimeUpAlert()
    {
        var a = new Alerts();
        a.Raise(AlertKinds.TimeUp, "kai", onceKey: "60");
        a.Raise(AlertKinds.TimeUp, "kai", onceKey: "60");
        a.Raise(AlertKinds.TimeUp, "kai", onceKey: "75"); // 15 minutes more were given and are used up
        Assert.Equal(2, Drain(a).Count);
        var link = new ChildLink("kai", "Kai", "S-1", 60);
        var day = new DateOnly(2026, 11, 9);
        var more = RuleEngine.AddExtra(link, day, 15, out _);
        Assert.NotEqual(RulesWorker.AlertKey(link, day), RulesWorker.AlertKey(more, day));
    }
    [Fact]
    public void ParentPasswordUseIsAlwaysSent()
    {
        var a = new Alerts();
        a.Raise(AlertKinds.ParentUsed, "kai", "Admin", oncePerDay: false);
        a.Raise(AlertKinds.ParentUsed, "kai", "Admin", oncePerDay: false);
        var list = Drain(a);
        Assert.Equal(2, list.Count);
        Assert.Equal("Admin", list[0].Detail);
    }

    [Fact]
    public void QueueKeepsTheNewestWhenFull()
    {
        var a = new Alerts();
        for (var i = 0; i < 80; i++) a.Raise(AlertKinds.ParentUsed, "kai", i.ToString(), oncePerDay: false);
        var list = Drain(a);
        Assert.Equal(50, list.Count);
        Assert.Equal("79", list[^1].Detail);
    }
}

[Collection("data-dir")]
public class AlertChoiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-alerts-" + Guid.NewGuid().ToString("N"));
    public AlertChoiceTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void PhonesGetEverythingUntilTheyChoose()
    {
        Assert.Equal(AlertKinds.All, AlertChoices.For("p1"));
        Assert.Equal(new[] { AlertKinds.GotAround }, AlertChoices.Set("p1", new[] { AlertKinds.GotAround, "made-up", AlertKinds.GotAround }));
        Assert.Equal(new[] { AlertKinds.GotAround }, AlertChoices.For("p1"));
        Assert.Equal(AlertKinds.All, AlertChoices.For("p2"));
    }
}

[Collection("data-dir")]
public class ChildScreenAlertTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-childalert-" + Guid.NewGuid().ToString("N"));
    private const string Kai = "S-1-5-21-5", Parent = "S-1-5-21-1";
    private sealed class Passwords : IPasswordCheck { public string? Check(string u, string p) => p == "right" ? Parent : null; }

    public ChildScreenAlertTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void FifthWrongPasswordAndParentSignInRaiseAlerts()
    {
        var store = new SettingsStore();
        store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 60) }));
        var raised = new List<(string Sid, string Kind, string? Detail)>();
        var now = new DateTime(2026, 11, 9, 16, 0, 0);
        var r = new ChildRequests(store, (_, _) => 3600, () => new() { new("Admin", Parent, true), new("Kai", Kai, false) },
            new Passwords(), new ChildSessions(), () => now, alert: (s, k, d) => raised.Add((s, k, d)));
        for (var i = 0; i < 4; i++) r.Handle(Kai, 2, JsonNode.Parse("""{"type":"parent-login","user":"Admin","password":"x"}""")!.AsObject());
        Assert.Empty(raised);
        r.Handle(Kai, 2, JsonNode.Parse("""{"type":"parent-login","user":"Admin","password":"x"}""")!.AsObject());
        Assert.Equal((Kai, AlertKinds.WrongPassword, (string?)null), raised.Single()); // the typed name is never sent
        now = now.AddMinutes(2);
        r.Handle(Kai, 2, JsonNode.Parse("""{"type":"parent-login","user":"Admin","password":"right"}""")!.AsObject());
        Assert.Equal((Kai, AlertKinds.ParentUsed, "Admin"), raised[^1]);
    }

    [Fact]
    public void TheTypedAccountNameIsNeverSentOrLogged()
    {
        // A child may type a password into the name field by mistake; it must not reach the phone or the log.
        var store = new SettingsStore();
        store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 60) }));
        var raised = new List<(string Sid, string Kind, string? Detail)>();
        var audit = new List<string>();
        var now = new DateTime(2026, 11, 9, 16, 0, 0);
        var r = new ChildRequests(store, (_, _) => 3600, () => new() { new("Admin", Parent, true), new("Kai", Kai, false) },
            new Passwords(), new ChildSessions(), () => now, audit.Add, alert: (s, k, d) => raised.Add((s, k, d)));
        for (var i = 0; i < 6; i++)
        {
            r.Handle(Kai, 2, JsonNode.Parse("""{"type":"parent-login","user":"secret-typed","password":"x"}""")!.AsObject());
            now = now.AddMinutes(31); // past any wait, so every try is counted
        }
        Assert.NotEmpty(raised);
        Assert.NotEmpty(audit);
        Assert.DoesNotContain(raised, a => a.Detail != null && a.Detail.Contains("secret-typed"));
        Assert.DoesNotContain(audit, a => a.Contains("secret-typed"));
    }
}

public class NotifyEnvelopeTests
{
    [Fact]
    public void AlertsAreMarkedForPushRepliesAreNot()
    {
        var key = PhoneCrypto.NewKey();
        var file = new PhoneKeyFile(new() { ["p1"] = PhoneCrypto.ToBase64Url(key) }, new());
        var ch = new PhoneChannel("fabc", () => file, _ => { });
        Assert.Null(JsonNode.Parse(ch.Seal("p1", new JsonObject { ["type"] = "state" })!)!["notify"]);
        Assert.True(JsonNode.Parse(ch.Seal("p1", new JsonObject { ["type"] = "notify" }, notify: true)!)!["notify"]!.GetValue<bool>());
    }
}
