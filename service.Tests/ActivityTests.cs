using System.Text.Json.Nodes;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

[Collection("data-dir")]
public class ActivityTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-activity-" + Guid.NewGuid().ToString("N"));
    private const string Kai = "S-1-5-21-5";
    private static readonly DateOnly Monday = new(2026, 11, 9);

    public ActivityTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void CountsAppsAndEventsPerDay()
    {
        var a = new ActivityStore();
        a.AddApp(Kai, Monday, "Minecraft", 300);
        a.AddApp(Kai, Monday, "Minecraft", 5);
        a.AddApp(Kai, Monday, "Microsoft Edge", 120);
        a.AddEvent(Kai, Monday, ActivityEvents.ParentUnlock);
        a.AddEvent(Kai, Monday, ActivityEvents.ExtraMinutes, 30);
        var d = a.Get(Kai, Monday)!;
        Assert.Equal(305, d.AppSeconds["Minecraft"]);
        Assert.Equal(30, d.Events[ActivityEvents.ExtraMinutes]);
        Assert.Null(a.Get(Kai, Monday.AddDays(1)));
    }

    [Fact]
    public void SurvivesARestart()
    {
        var a = new ActivityStore();
        a.AddApp(Kai, Monday, "Roblox", 600);
        a.Flush();
        Assert.Equal(600, new ActivityStore().Get(Kai, Monday)!.AppSeconds["Roblox"]);
    }

    [Fact]
    public void LongTailGoesToOther()
    {
        var a = new ActivityStore();
        for (var i = 0; i < ActivityStore.MaxAppsPerDay + 5; i++) a.AddApp(Kai, Monday, "App" + i, 10);
        var d = a.Get(Kai, Monday)!;
        Assert.Equal(ActivityStore.MaxAppsPerDay + 1, d.AppSeconds.Count);
        Assert.Equal(50, d.AppSeconds[ActivityStore.Other]);
    }

    [Theory]
    [InlineData(null, "Windows")]
    [InlineData("  Minecraft\u0007 ", "Minecraft")]
    [InlineData("A very long name that somebody typed into a program file description", "A very long name that somebody typed into a prog")]
    public void CleansNames(string? raw, string expected) => Assert.Equal(expected, ActivityStore.Clean(raw));

    [Fact]
    public void ReportListsDaysOldestFirstWithAppsLargestFirst()
    {
        var store = new SettingsStore();
        store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 120) }));
        var a = new ActivityStore();
        a.AddApp(Kai, Monday, "Microsoft Edge", 900);
        a.AddApp(Kai, Monday, "Minecraft", 3000);
        a.AddApp(Kai, Monday, "Calculator", 20); // under a minute: left out
        a.AddEvent(Kai, Monday, ActivityEvents.TimeUp);
        var h = new CommandHandler(store, () => new() { new("kai", Kai, false) }, (_, d) => d == Monday ? 65 * 60 : 0,
            () => new DateTime(2026, 11, 9, 18, 0, 0), a.Get);

        var r = h.Handle("""{"type":"get-report","childId":"kai","days":3,"reqId":4}""");
        Assert.Equal("report", r["type"]!.GetValue<string>());
        var days = r["days"]!.AsArray();
        Assert.Equal(3, days.Count);
        Assert.Equal("2026-11-07", days[0]!["date"]!.GetValue<string>());
        var today = days[2]!;
        Assert.Equal(65, today["usedMinutes"]!.GetValue<int>());
        Assert.Equal(120, today["limitMinutes"]!.GetValue<int>());
        Assert.Equal("Minecraft", today["apps"]![0]!["app"]!.GetValue<string>());
        Assert.Equal(2, today["apps"]!.AsArray().Count);
        Assert.Equal(1, today["events"]![ActivityEvents.TimeUp]!.GetValue<int>());
        Assert.Equal("error", h.Handle("""{"type":"get-report","childId":"nobody"}""")["type"]!.GetValue<string>());
    }
}

public class SignOutReasonTests
{
    private const string Kai = "S-1-5-21-5";
    private static readonly DateTime T0 = new(2026, 11, 9, 20, 0, 0);

    [Fact]
    public void WaitOverIsTimeUpAndAGapIsScreenClosed()
    {
        var c = new ChildSessions();
        c.KeepWhileBlocked(3, Kai, T0);
        Assert.Equal(ActivityEvents.ScreenClosed, c.SignOutReason(3, Kai, T0.AddSeconds(30)));
        Assert.Equal(ActivityEvents.TimeUp, c.SignOutReason(3, Kai, T0.AddMinutes(4)));
    }

    [Fact]
    public void CurrentAppComesFromTheLiveWindowOnly()
    {
        var c = new ChildSessions();
        c.Report(3, Kai, false, false, T0, "Minecraft");
        Assert.Equal("Minecraft", c.CurrentApp(3, Kai, T0.AddSeconds(5)));
        Assert.Null(c.CurrentApp(3, Kai, T0.AddMinutes(1)));     // window silent: unknown
        Assert.Null(c.CurrentApp(3, "S-1-5-21-9", T0.AddSeconds(5)));
    }
}

[Collection("data-dir")]
public class ChildEventRecordTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-childev-" + Guid.NewGuid().ToString("N"));
    private const string Kai = "S-1-5-21-5", Parent = "S-1-5-21-1";

    private sealed class Passwords : IPasswordCheck { public string? Check(string u, string p) => p == "right" ? Parent : null; }

    public ChildEventRecordTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void ParentActionsAndWrongPasswordsAreRecorded()
    {
        var store = new SettingsStore();
        store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 60) }));
        var recorded = new List<(string Sid, string Kind, int Count)>();
        var r = new ChildRequests(store, (_, _) => 3600, () => new() { new("Admin", Parent, true), new("Kai", Kai, false) },
            new Passwords(), new ChildSessions(), () => new DateTime(2026, 11, 9, 16, 0, 0), record: (s, k, n) => recorded.Add((s, k, n)));
        r.Handle(Kai, 2, JsonNode.Parse("""{"type":"parent-login","user":"Admin","password":"wrong"}""")!.AsObject());
        var token = r.Handle(Kai, 2, JsonNode.Parse("""{"type":"parent-login","user":"Admin","password":"right"}""")!.AsObject())["token"]!.GetValue<string>();
        r.Handle(Kai, 2, JsonNode.Parse($$"""{"type":"parent-action","token":"{{token}}","action":"extra","minutes":15}""")!.AsObject());
        Assert.Contains((Kai, ActivityEvents.WrongPassword, 1), recorded);
        Assert.Contains((Kai, ActivityEvents.ExtraMinutes, 15), recorded);
    }
}
