using System.Text.Json;
using System.Text.Json.Nodes;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class ScheduleRuleTests
{
    [Fact]
    public void ABedtimeThatStartsWhenItEndsIsNotValid()
    {
        Assert.True(ScheduleText.EqualBedtime(new DayRule(120, true, new TimeOnly(21, 0), new TimeOnly(21, 0))));
        Assert.False(ScheduleText.EqualBedtime(new DayRule(120, false, new TimeOnly(21, 0), new TimeOnly(21, 0))));
        Assert.False(ScheduleText.EqualBedtime(new DayRule(120, true, new TimeOnly(21, 0), new TimeOnly(7, 0))));
    }

    // 2026-11-09 is a Monday, so 13 is a Friday and 14 a Saturday.
    private static DateTime At(int day, int h, int m = 0) => new(2026, 11, day, h, m, 0);
    private static DateOnly D(int day) => new(2026, 11, day);

    private static ChildLink Kai(Dictionary<DayOfWeek, DayRule>? week = null, List<DayException>? ex = null, DateOnly? skip = null) =>
        new("kai", "Kai", "S-1-5-21-1", 120, true, null, null, Week: week, Exceptions: ex, BedtimeSkipDate: skip);

    private static readonly Dictionary<DayOfWeek, DayRule> FridayLonger = new()
    {
        [DayOfWeek.Friday] = new DayRule(180, true, new TimeOnly(23, 0), new TimeOnly(9, 0)),
    };

    [Fact]
    public void FridayHasItsOwnLimitOtherDaysUseEverydayRules()
    {
        Assert.Equal(180, RuleEngine.LimitMinutes(Kai(FridayLonger), D(13)));
        Assert.Equal(120, RuleEngine.LimitMinutes(Kai(FridayLonger), D(12)));
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(Kai(FridayLonger), 150 * 60, At(13, 15)));
        Assert.Equal(Verdict.OutOfTime, RuleEngine.Evaluate(Kai(FridayLonger), 150 * 60, At(12, 15)));
    }

    [Fact]
    public void FridayNightBedtimeDecidesSaturdayMorning()
    {
        // Friday's night runs 23:00-09:00, so Saturday 08:00 is still bedtime even though Saturday's own window ends at 07:00.
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(Kai(FridayLonger), 0, At(13, 22)));
        Assert.Equal(Verdict.Bedtime, RuleEngine.Evaluate(Kai(FridayLonger), 0, At(14, 8)));
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(Kai(FridayLonger), 0, At(14, 9)));
        // And Friday 07:30 is free, because Thursday's night ended at 07:00.
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(Kai(FridayLonger), 0, At(13, 7, 30)));
    }

    [Fact]
    public void ExceptionReplacesTheDayAndTheLastOneWins()
    {
        var ex = new List<DayException>
        {
            new(D(12), D(14), new DayRule(300, false), "Long weekend"),
            new(D(13), D(13), new DayRule(0), "Grounded"),
        };
        var kai = Kai(FridayLonger, ex);
        Assert.Equal(300, RuleEngine.LimitMinutes(kai, D(12)));
        Assert.Equal(0, RuleEngine.LimitMinutes(kai, D(13)));
        Assert.Equal(Verdict.OutOfTime, RuleEngine.Evaluate(kai, 0, At(13, 10)));
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(kai, 0, At(12, 23))); // bedtime off in the exception
        RuleEngine.RuleFor(kai, D(12), out var source, out var note);
        Assert.Equal(RuleEngine.RuleSource.Exception, source);
        Assert.Equal("Long weekend", note);
    }

    [Fact]
    public void NoBedtimeTonightCoversEveningAndNextMorning()
    {
        var kai = Kai(skip: D(9));
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(kai, 0, At(9, 22)));
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(kai, 0, At(10, 6)));
        Assert.Equal(Verdict.Bedtime, RuleEngine.Evaluate(kai, 0, At(10, 22))); // the next night is normal again
    }

    [Fact]
    public void TonightMeansTheRunningNightAfterMidnight()
    {
        Assert.Equal(D(9), RuleEngine.TonightDate(Kai(), At(10, 2)));   // 02:00 belongs to Monday night
        Assert.Equal(D(10), RuleEngine.TonightDate(Kai(), At(10, 15))); // in the afternoon it means this evening
        // Still true while the skip is set, so the answer does not flip.
        Assert.Equal(D(9), RuleEngine.TonightDate(Kai(skip: D(9)), At(10, 2)));
    }

    [Fact]
    public void MinutesLeftStopsAtBedtime()
    {
        Assert.Equal(30, RuleEngine.MinutesLeft(Kai(), 0, At(9, 20, 30)));      // 120 min left by limit, bedtime in 30
        Assert.Equal(120, RuleEngine.MinutesLeft(Kai(skip: D(9)), 0, At(9, 20, 30)));
        Assert.Equal(0, RuleEngine.MinutesLeft(Kai(), 0, At(9, 22)));
    }

    [Fact]
    public void OldLinkWithoutPlanBehavesAsBefore()
    {
        var old = new ChildLink("a", "Kai", "S-1-5-21-1", 90, true, new TimeOnly(20, 0), new TimeOnly(6, 30));
        Assert.Equal(90, RuleEngine.LimitMinutes(old, D(13)));
        Assert.Equal(Verdict.Bedtime, RuleEngine.Evaluate(old, 0, At(13, 20)));
        Assert.Equal(Verdict.Bedtime, RuleEngine.Evaluate(old, 0, At(14, 6)));
    }
}

public class ScheduleTextTests
{
    [Theory]
    [InlineData("fri", "Friday")]
    [InlineData("fr", "Friday")]
    [InlineData("mon-thu", "Monday,Tuesday,Wednesday,Thursday")]
    [InlineData("mo-do", "Monday,Tuesday,Wednesday,Thursday")]
    [InlineData("sat,sun", "Saturday,Sunday")]
    [InlineData("weekend", "Saturday,Sunday")]
    [InlineData("fri-mon", "Monday,Friday,Saturday,Sunday")]
    [InlineData("Freitag", "Friday")]
    public void ParsesDays(string text, string expected) =>
        Assert.Equal(expected, string.Join(",", ScheduleText.ParseDays(text)!));

    [Theory] [InlineData("")] [InlineData("funday")] [InlineData("mon-weekend")]
    public void RejectsUnknownDays(string text) => Assert.Null(ScheduleText.ParseDays(text));

    [Theory] [InlineData("2026-12-24")] [InlineData("24.12.2026")]
    public void ParsesBothDateStyles(string text) => Assert.Equal(new DateOnly(2026, 12, 24), ScheduleText.ParseDate(text));

    [Fact]
    public void ParsesBedtime()
    {
        Assert.True(ScheduleText.TryParseBedtime("22:00-8:00", out var on, out var s, out var e));
        Assert.True(on); Assert.Equal(new TimeOnly(22, 0), s); Assert.Equal(new TimeOnly(8, 0), e);
        Assert.True(ScheduleText.TryParseBedtime("off", out on, out _, out _));
        Assert.False(on);
        Assert.False(ScheduleText.TryParseBedtime("late", out _, out _, out _));
    }

    [Fact]
    public void TidyDropsPastExceptions()
    {
        var today = new DateOnly(2026, 11, 9);
        var list = new List<DayException>
        {
            new(today.AddDays(-10), today.AddDays(-5), new DayRule(0)),
            new(today.AddDays(-1), today.AddDays(-1), new DayRule(0)),
            new(today.AddDays(3), today.AddDays(4), new DayRule(0)),
        };
        Assert.Equal(2, ScheduleText.Tidy(list, today).Count);
    }
}

[Collection("data-dir")]
public class SchedulePhoneCommandTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-sched-" + Guid.NewGuid().ToString("N"));
    private static readonly WinAccount Kid = new("kai", "S-1-5-21-1", false);
    private static readonly DateTime Monday15 = new(2026, 11, 9, 15, 0, 0);

    public SchedulePhoneCommandTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private CommandHandler Make() => new(new SettingsStore(), () => new() { Kid }, (_, _) => 0, () => Monday15);
    private static JsonNode Child(JsonObject s) => s["children"]![0]!;

    [Fact]
    public void WeekExceptionsAndSkipRoundTrip()
    {
        var h = Make();
        var id = Child(h.Handle("""{"type":"link","user":"kai","limitMinutes":120}"""))["childId"]!.GetValue<string>();

        var s = h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","week":{"monday":{"limitMinutes":60},"fri":{"limitMinutes":180,"bedtimeStart":"23:00"}}}""");
        var c = Child(s);
        Assert.Equal(60, c["today"]!["limitMinutes"]!.GetValue<int>());
        Assert.Equal("week", c["today"]!["source"]!.GetValue<string>());
        Assert.Equal(180, c["week"]!["friday"]!["limitMinutes"]!.GetValue<int>());
        Assert.Equal("23:00", c["week"]!["friday"]!["bedtimeStart"]!.GetValue<string>());
        Assert.False(c["week"]!["tuesday"]!["custom"]!.GetValue<bool>());

        s = h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","exceptions":[{"from":"2026-11-09","note":"Birthday","rule":{"limitMinutes":300,"bedtimeOn":false}}]}""");
        c = Child(s);
        Assert.Equal(300, c["today"]!["limitMinutes"]!.GetValue<int>());
        Assert.Equal("Birthday", c["today"]!["note"]!.GetValue<string>());

        s = h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","week":{"monday":null},"exceptions":[],"skipBedtimeTonight":true}""");
        c = Child(s);
        Assert.Equal(120, c["today"]!["limitMinutes"]!.GetValue<int>());
        Assert.True(c["bedtimeSkipped"]!.GetValue<bool>());
    }

    [Fact]
    public void RelinkKeepsThePlan()
    {
        var h = Make();
        var id = Child(h.Handle("""{"type":"link","user":"kai"}"""))["childId"]!.GetValue<string>();
        h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","week":{"fri":{"limitMinutes":200}}}""");
        var c = Child(h.Handle("""{"type":"link","user":"kai","limitMinutes":90}"""));
        Assert.Equal(id, c["childId"]!.GetValue<string>());
        Assert.Equal(200, c["week"]!["friday"]!["limitMinutes"]!.GetValue<int>());
        Assert.Equal(90, c["week"]!["thursday"]!["limitMinutes"]!.GetValue<int>());
    }

    [Fact]
    public void AWeekSavedOnAnOutdatedPlanIsRefused()
    {
        var h = Make();
        var c = Child(h.Handle("""{"type":"link","user":"kai"}"""));
        var id = c["childId"]!.GetValue<string>();
        var rev = c["rulesRev"]!.GetValue<string>();
        Assert.Matches("^[0-9a-f]{16}$", rev);
        // Another phone saves Friday first.
        h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","week":{"fri":{"limitMinutes":200}}}""");
        var r = h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","rulesRev":"{{{{rev}}}}","week":{"mon":{"limitMinutes":30}}}""");
        Assert.Equal("changed", r["error"]!.GetValue<string>());
        var now = Child(h.Handle("""{"type":"get-state"}"""));
        Assert.Equal(120, now["week"]!["monday"]!["limitMinutes"]!.GetValue<int>());
        Assert.Equal(200, now["week"]!["friday"]!["limitMinutes"]!.GetValue<int>());
        // The same for the exceptions list.
        r = h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","rulesRev":"{{{{rev}}}}","exceptions":[]}""");
        Assert.Equal("changed", r["error"]!.GetValue<string>());
    }

    [Fact]
    public void AWeekSavedOnTheCurrentPlanChangesOnlyTheSentDays()
    {
        var h = Make();
        var id = Child(h.Handle("""{"type":"link","user":"kai"}"""))["childId"]!.GetValue<string>();
        var rev = Child(h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","week":{"fri":{"limitMinutes":200}}}"""))["rulesRev"]!.GetValue<string>();
        var c = Child(h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","rulesRev":"{{{{rev}}}}","week":{"mon":{"limitMinutes":30}}}"""));
        Assert.Equal(30, c["week"]!["monday"]!["limitMinutes"]!.GetValue<int>());
        Assert.Equal(200, c["week"]!["friday"]!["limitMinutes"]!.GetValue<int>());
        Assert.False(c["week"]!["tuesday"]!["custom"]!.GetValue<bool>());
        Assert.NotEqual(rev, c["rulesRev"]!.GetValue<string>());
        // Changes outside the week and exceptions do not make the plan outdated.
        var rev2 = c["rulesRev"]!.GetValue<string>();
        h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","locked":true}""");
        c = Child(h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","rulesRev":"{{{{rev2}}}}","week":{"tue":{"limitMinutes":45}}}"""));
        Assert.Equal(45, c["week"]!["tuesday"]!["limitMinutes"]!.GetValue<int>());
    }

    [Fact]
    public void AnOlderAppWithoutARulesRevIsStillAccepted()
    {
        var h = Make();
        var id = Child(h.Handle("""{"type":"link","user":"kai"}"""))["childId"]!.GetValue<string>();
        h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","week":{"fri":{"limitMinutes":200}}}""");
        var c = Child(h.Handle($$$$"""{"type":"update-child","childId":"{{{{id}}}}","week":{"mon":{"limitMinutes":30}}}"""));
        Assert.Equal(30, c["week"]!["monday"]!["limitMinutes"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("""{"week":{"funday":{"limitMinutes":1}}}""")]
    [InlineData("""{"week":{"fri":5}}""")]
    [InlineData("""{"exceptions":[{"from":"2026-11-10","to":"2026-11-01"}]}""")]
    [InlineData("""{"exceptions":[{"from":"tomorrow"}]}""")]
    [InlineData("""{"exceptions":[null]}""")]
    [InlineData("""{"exceptions":[{"from":"2026-11-10","rule":{"bedtimeStart":"banana"}}]}""")]
    [InlineData("""{"week":{"fri":{"bedtimeOn":true,"bedtimeStart":"22:00","bedtimeEnd":"22:00"}}}""")]
    [InlineData("""{"exceptions":[{"from":"2026-11-10","rule":{"bedtimeOn":true,"bedtimeStart":"21:30","bedtimeEnd":"21:30"}}]}""")]
    [InlineData("""{"bedtimeOn":true,"bedtimeStart":"21:00","bedtimeEnd":"21:00"}""")]
    public void BadPlanValuesGiveAnError(string part)
    {
        var h = Make();
        var id = Child(h.Handle("""{"type":"link","user":"kai"}"""))["childId"]!.GetValue<string>();
        var msg = JsonNode.Parse(part)!.AsObject();
        msg["type"] = "update-child"; msg["childId"] = id;
        Assert.Equal("error", h.Handle(msg.ToJsonString())["type"]!.GetValue<string>());
    }
}

// Installing a new version over an old one must keep every setting, and a newer file must survive an older version.
[Collection("data-dir")]
public class SettingsUpgradeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-upgrade-" + Guid.NewGuid().ToString("N"));
    private string File_(string name) => Path.Combine(_dir, name);

    public SettingsUpgradeTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        Directory.CreateDirectory(_dir);
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    // Exactly what the version before the weekly plan wrote.
    private const string VersionZeroFile = """
        {"Links":[{"ChildId":"ab12cd34","ChildName":"Kai","Sid":"S-1-5-21-9","DailyLimitMinutes":180,"BedtimeOn":true,
        "BedtimeStart":"21:00:00","BedtimeEnd":"07:00:00","Locked":false,"ExtraMinutes":0,"ExtraDate":null,
        "Web":{"On":true,"Blocked":["tiktok.com"],"OnlyAllowed":null,"SafeSearch":true,"NoPrivateWindows":true}}]}
        """;

    [Fact]
    public void OldSettingsLoadUnchangedAndAreSavedInTheNewFormat()
    {
        File.WriteAllText(File_("settings.json"), VersionZeroFile);
        var store = new SettingsStore();
        var kai = store.Load().Links.Single();
        Assert.Equal(("ab12cd34", "Kai", 180, true), (kai.ChildId, kai.ChildName, kai.DailyLimitMinutes, kai.BedtimeOn));
        Assert.Equal(new TimeOnly(21, 0), kai.BedtimeStart);
        Assert.Equal("tiktok.com", kai.Web!.Blocked![0]);
        Assert.Null(kai.Week);
        Assert.Null(kai.Web.Extra); // nothing unknown in an old file
        Assert.True(File.Exists(File_("settings.v0.json"))); // copy of the old file

        store.Update(s => s with { Links = s.Links.Select(l => l with { Week = new() { [DayOfWeek.Friday] = new DayRule(240) } }).ToList() });
        var saved = JsonNode.Parse(File.ReadAllText(File_("settings.json")))!;
        Assert.Equal(FamilySettings.CurrentVersion, saved["Version"]!.GetValue<int>());
        var again = new SettingsStore().Load().Links.Single();
        Assert.Equal(240, again.Week![DayOfWeek.Friday].LimitMinutes);
        Assert.Equal(180, again.DailyLimitMinutes);
    }

    [Fact]
    public void FieldsFromANewerVersionAreKept()
    {
        File.WriteAllText(File_("settings.json"), """
            {"Version":7,"FamilyColour":"green","Links":[{"ChildId":"a","ChildName":"Kai","Sid":"S-1-5-21-9","DailyLimitMinutes":60,"AppLimits":{"roblox":30}}]}
            """);
        var store = new SettingsStore();
        store.Update(s => s with { Links = s.Links.Select(l => l with { DailyLimitMinutes = 90 }).ToList() });
        var saved = JsonNode.Parse(File.ReadAllText(File_("settings.json")))!;
        Assert.Equal(7, saved["Version"]!.GetValue<int>());
        Assert.Equal("green", saved["FamilyColour"]!.GetValue<string>());
        Assert.Equal(30, saved["Links"]![0]!["AppLimits"]!["roblox"]!.GetValue<int>());
        Assert.Equal(90, saved["Links"]![0]!["DailyLimitMinutes"]!.GetValue<int>());
    }

    [Fact]
    public void FieldsFromANewerVersionInsideDaysExceptionsAndWebRulesAreKept()
    {
        File.WriteAllText(File_("settings.json"), """
            {"Version":7,"Links":[{"ChildId":"a","ChildName":"Kai","Sid":"S-1-5-21-9","DailyLimitMinutes":60,
            "Week":{"Monday":{"LimitMinutes":90,"Apps":{"roblox":30}}},
            "Exceptions":[{"From":"2026-12-20","To":"2026-12-31","Rule":{"LimitMinutes":240,"Colour":"green"},"Note":"Holidays","Repeat":"yearly"}],
            "Web":{"On":true,"Categories":["games"]}}]}
            """);
        new SettingsStore().Update(s => s with { Links = s.Links.Select(l => l with { DailyLimitMinutes = 90 }).ToList() });
        var link = JsonNode.Parse(File.ReadAllText(File_("settings.json")))!["Links"]![0]!;
        Assert.Equal(90, link["DailyLimitMinutes"]!.GetValue<int>());
        Assert.Equal(30, link["Week"]!["Monday"]!["Apps"]!["roblox"]!.GetValue<int>());
        Assert.Equal("green", link["Exceptions"]![0]!["Rule"]!["Colour"]!.GetValue<string>());
        Assert.Equal("yearly", link["Exceptions"]![0]!["Repeat"]!.GetValue<string>());
        Assert.Equal("games", link["Web"]!["Categories"]![0]!.GetValue<string>());

        // Only the unknown field is kept aside; the rule itself still reads as before.
        var again = new SettingsStore().Load().Links.Single();
        Assert.Equal(new[] { "Apps" }, again.Week![DayOfWeek.Monday].Extra!.Keys);
        Assert.Equal(90, again.Week[DayOfWeek.Monday].LimitMinutes);
        Assert.Equal(240, again.Exceptions![0].Rule.LimitMinutes);
        Assert.Equal(new[] { "Categories" }, again.Web!.Extra!.Keys);
    }

    [Fact]
    public void OlderRelayFileIsConverted()
    {
        File.WriteAllText(File_("relay.json"), """{"RelayUrl":"https://relay.example","FamilyId":"fabc","AgentToken":"secret1"}""");
        var c = RelayConfigStore.Load()!;
        Assert.Equal("secret1", c.PcToken);
        Assert.Equal("secret1", JsonNode.Parse(File.ReadAllText(File_("relay.json")))!["PcToken"]!.GetValue<string>());
    }
}
