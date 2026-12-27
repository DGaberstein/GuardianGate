using System.Text.Json.Nodes;
using GuardianGate.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GuardianGate.Service.Tests;

// The 7-day report names what otherwise only comes as a notification: another browser was used while the website
// rules were on, and the PC's clock was set back.
[Collection("data-dir")]
public class ReportNotesTests : IDisposable
{
    private const string Kai = "S-1-5-21-5", Mia = "S-1-5-21-6";
    private const int Session = 3;
    private static readonly DateTime T0 = new(2026, 11, 9, 16, 0, 0); // Monday afternoon
    private static DateOnly Day => DateOnly.FromDateTime(T0);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-notes-" + Guid.NewGuid().ToString("N"));
    private readonly FakePcHost _host = new() { Now = T0 };
    private readonly SettingsStore _store = new();
    private readonly UsageStore _usage;
    private readonly ActivityStore _activity;
    private readonly Alerts _alerts = new();
    private readonly RulesWorker _worker;

    public ReportNotesTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _store.Save(new FamilySettings(new()
        {
            new ChildLink("kai", "Kai", Kai, 120, BedtimeOn: false, Web: new WebFilterSettings()),          // website rules on
            new ChildLink("mia", "Mia", Mia, 120, BedtimeOn: false, Web: new WebFilterSettings(On: false)), // and off
        }));
        _usage = new UsageStore();
        _activity = new ActivityStore();
        _host.AccountList.Add(new WinAccount("Kai", Kai, false));
        _host.AccountList.Add(new WinAccount("Mia", Mia, false));
        _host.SessionList.Add(new UserSession(Session, "Kai", "PC", Kai, Active: true));
        _worker = new RulesWorker(NullLogger<RulesWorker>.Instance, _host, _store, _usage, new ChildSessions(), _activity, _alerts);
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    // The events of one day in the report a phone or the settings window gets.
    private JsonObject Events(string childId, DateOnly day)
    {
        var handler = new CommandHandler(_store, () => _host.AccountList, _usage.Get, () => T0, _activity.Get);
        var report = handler.Handle($$"""{"type":"get-report","childId":"{{childId}}","days":7}""");
        Assert.Equal("report", report["type"]!.GetValue<string>());
        return report["days"]!.AsArray().Single(d => d!["date"]!.GetValue<string>() == day.ToString("yyyy-MM-dd"))!["events"]!.AsObject();
    }

    private int ClockBack(string sid) => _activity.Get(sid, Day)?.Events.GetValueOrDefault(ActivityEvents.ClockBack) ?? 0;
    private void TickAt(DateTime at) { _host.Now = at; _worker.RunTick(5); }

    [Fact]
    public void TheDaySaysHowLongABrowserWithoutTheWebsiteRulesWasUsed()
    {
        _activity.AddApp(Kai, Day, "Firefox", 900);
        _activity.AddApp(Kai, Day, "Brave Browser", 150);
        _activity.AddApp(Kai, Day, "Microsoft Edge", 600); // the rules work there
        _activity.AddApp(Kai, Day, "Minecraft", 3000);
        _activity.AddEvent(Kai, Day, ActivityEvents.TimeUp);
        _activity.AddApp(Kai, Day.AddDays(-1), "Opera Internet Browser", 59); // under a minute: not worth a line

        var today = Events("kai", Day);
        Assert.Equal(17, today[ActivityEvents.OtherBrowser]!.GetValue<int>()); // 15 minutes and 2.5 minutes
        Assert.Equal(1, today[ActivityEvents.TimeUp]!.GetValue<int>());         // the other events stay
        Assert.False(Events("kai", Day.AddDays(-1)).ContainsKey(ActivityEvents.OtherBrowser));
        Assert.False(Events("kai", Day.AddDays(-2)).ContainsKey(ActivityEvents.OtherBrowser));
        Assert.Equal("other-browser", ActivityEvents.OtherBrowser);
        Assert.Equal(AlertKinds.OtherBrowser, ActivityEvents.OtherBrowser); // the alert and the row have one name
    }

    [Fact]
    public void WithoutWebsiteRulesAnotherBrowserIsNotNamed()
    {
        _activity.AddApp(Mia, Day, "Firefox", 900);
        Assert.False(Events("mia", Day).ContainsKey(ActivityEvents.OtherBrowser));

        // the row is there only while the rules are on
        _activity.AddApp(Kai, Day, "Firefox", 900);
        Assert.Equal(15, Events("kai", Day)[ActivityEvents.OtherBrowser]!.GetValue<int>());
        _store.Update(s => s with { Links = s.Links.Select(l => l with { Web = l.Web! with { On = false } }).ToList() });
        Assert.False(Events("kai", Day).ContainsKey(ActivityEvents.OtherBrowser));
        // a child that never had website rules
        _store.Update(s => s with { Links = s.Links.Select(l => l with { Web = null }).ToList() });
        Assert.False(Events("kai", Day).ContainsKey(ActivityEvents.OtherBrowser));
        // it is not kept in the file: it is made from the app times each time
        Assert.DoesNotContain(ActivityEvents.OtherBrowser, _activity.Get(Kai, Day)!.Events.Keys);
    }

    [Fact]
    public void AClockSetBackIsInTheReportOfTheChildWhoWasSignedIn()
    {
        TickAt(T0);
        Assert.Equal(0, ClockBack(Kai));
        TickAt(T0.AddDays(-1)); // set back to yesterday
        _worker.RunTick(5);
        _worker.RunTick(5);
        Assert.Equal(1, ClockBack(Kai)); // once, not at every pass while the clock is wrong
        Assert.Equal(0, ClockBack(Mia)); // Mia was not signed in
        // on the day the rules keep, not on the day the clock shows
        Assert.Null(_activity.Get(Kai, Day.AddDays(-1)));
        Assert.Equal(1, Events("kai", Day)[ActivityEvents.ClockBack]!.GetValue<int>());
        Assert.False(Events("mia", Day).ContainsKey(ActivityEvents.ClockBack));
        Assert.Equal("clock-back", ActivityEvents.ClockBack);

        // the phones heard of it too, as before
        var told = new List<Alert>();
        while (_alerts.Reader.TryRead(out var a)) told.Add(a);
        Assert.Single(told, a => a.Kind == AlertKinds.Problem && a.Detail == ProblemDetails.Clock);

        // put right and set back once more: a second time
        TickAt(T0.AddMinutes(5));
        TickAt(T0.AddDays(-2));
        Assert.Equal(2, ClockBack(Kai));
    }

    [Fact]
    public void WithNobodySignedInTheReportOfEveryChildSaysIt()
    {
        _host.SessionList.Clear(); // the clock can be set back from the parent's account, or before anyone signs in
        TickAt(T0);
        TickAt(T0.AddDays(-1));
        Assert.Equal(1, ClockBack(Kai));
        Assert.Equal(1, ClockBack(Mia));
    }

    [Fact]
    public void TheOlderSettingsWindowNamesBothToo()
    {
        var window = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "SettingsUi.cs"));
        Assert.Contains("if (E(ActivityEvents.OtherBrowser) > 0) notes.Add(", window);
        Assert.Contains("if (E(ActivityEvents.ClockBack) > 0) notes.Add(", window);
    }
}
