using System.Text.Json.Nodes;
using System.Windows.Forms;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

// "Less time today": a parent takes time away for one day. The weekly plan stays, the child keeps the time
// already used and a few minutes to finish up, extra time goes first, and more time gives it back.
[Collection("data-dir")]
public class LessTimeTests : IDisposable
{
    private const string Kai = "S-1-5-21-5", Pin = "482916";
    private static readonly DateTime Now = new(2026, 11, 9, 15, 0, 0); // a Monday afternoon
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-less-" + Guid.NewGuid().ToString("N"));
    private readonly SettingsStore _store = new();
    private int _usedSeconds;

    public LessTimeTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 120, BedtimeOn: false) }));
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private CommandHandler Handler(bool pcWindow = false) => new(_store, () => new() { new("Kai", Kai, false) }, (_, _) => _usedSeconds, () => Now, pcWindow: pcWindow);
    private ChildLink Link => _store.Load().Links.Single();
    private static JsonNode Child(JsonObject state) => state["children"]![0]!;
    private static string? Err(JsonObject r) => r["type"]!.GetValue<string>() == "error" ? r["error"]!.GetValue<string>() : null;
    private static string Extra(int minutes) => $$"""{"type":"extra-time","childId":"kai","minutes":{{minutes}}}""";
    private static string Source(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", file));

    [Fact]
    public void TakingTimeAwayLowersTodayAlsoBelowThePlan()
    {
        var state = Handler().Handle(Extra(-30));
        Assert.Null(Err(state));
        var kai = Child(state);
        Assert.Equal(90, kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>());
        Assert.Equal(90, kai["minutesLeft"]!.GetValue<int>());
        Assert.Equal(30, kai["lessTodayMinutes"]!.GetValue<int>());
        Assert.Equal(0, kai["extraTodayMinutes"]!.GetValue<int>());

        // today only: the plan is as it was, and so is tomorrow
        Assert.Equal(120, kai["limitMinutes"]!.GetValue<int>());
        Assert.Equal(120, kai["today"]!["limitMinutes"]!.GetValue<int>());
        Assert.Equal(120, kai["week"]!["monday"]!["limitMinutes"]!.GetValue<int>());
        Assert.Equal((120, 30, Today), (Link.DailyLimitMinutes, Link.LessMinutes, Link.LessDate!.Value));
        Assert.Equal(90, RuleEngine.LimitMinutes(Link, Today));
        Assert.Equal(120, RuleEngine.LimitMinutes(Link, Today.AddDays(1)));
        Assert.Equal(120, RuleEngine.LimitMinutes(Link, Today.AddDays(7)));
    }

    [Fact]
    public void TheChildKeepsTheTimeUsedAndFiveMinutesToFinishUp()
    {
        _usedSeconds = 100 * 60;
        var h = Handler();
        var kai = Child(h.Handle(Extra(-30))); // only 15 of the 30 can go
        Assert.Equal(105, kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>());
        Assert.Equal(15, kai["lessTodayMinutes"]!.GetValue<int>());
        Assert.Equal(5, kai["minutesLeft"]!.GetValue<int>());
        Assert.Equal("Allowed", kai["status"]!.GetValue<string>());

        // nothing more can go: the PC says what the child keeps and what is left, and changes nothing
        var again = h.Handle("""{"type":"extra-time","childId":"kai","minutes":-15,"reqId":7}""");
        Assert.Equal("less-floor", Err(again));
        Assert.Equal(5, again["keepMinutes"]!.GetValue<int>());
        Assert.Equal(5, again["leftMinutes"]!.GetValue<int>());
        Assert.Equal(7, again["reqId"]!.GetValue<int>());
        Assert.Equal(15, Link.LessMinutes);

        // the child's window hears the lower limit, and the notes at 5 minutes, 1 minute and 30 seconds still come
        var window = new ChildRequests(_store, (_, _) => _usedSeconds, () => new(), new NoPasswords(), new ChildSessions(), () => Now);
        var status = window.Handle(Kai, 2, JsonNode.Parse("""{"type":"status"}""")!.AsObject());
        Assert.Equal(105, status["limitMinutes"]!.GetValue<int>());
        Assert.Equal(300, status["secondsLeft"]!.GetValue<int>());
        Assert.Equal(15, LimitChange.Taken(new DayLimit(Today, 120), new DayLimit(Today, status["limitMinutes"]!.GetValue<int>())));
        Assert.Equal(300, Warnings.Next(status["secondsLeft"]!.GetValue<int>(), null).Last);
    }

    private sealed class NoPasswords : IPasswordCheck { public string? Check(string user, string password) => null; }

    [Theory]
    [InlineData(null, 5, 100 * 60, 105)]      // older settings: 5 minutes
    [InlineData(5, 5, 100 * 60, 105)]
    [InlineData(1, 1, 100 * 60, 101)]
    [InlineData(0, 0, 100 * 60, 100)]         // the parent chose "nothing": the time can end at once
    [InlineData(5, 5, 100 * 60 + 20, 106)]    // a minute that has begun counts as used
    [InlineData(1, 1, 100 * 60 + 59, 102)]
    public void TheParentChoosesWhatTheChildKeeps(int? setting, int keeps, int usedSeconds, int limitAfter)
    {
        var h = Handler();
        if (setting != null) Assert.Null(Err(h.Handle($$"""{"type":"update-child","childId":"kai","wrapUpMinutes":{{setting}}}""")));
        Assert.Equal(setting, Link.WrapUpMinutes);
        Assert.Equal(keeps, Child(h.State())["wrapUpMinutes"]!.GetValue<int>());

        _usedSeconds = usedSeconds;
        var kai = Child(h.Handle(Extra(-60)));
        Assert.Equal(limitAfter, kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>());
        // never under the time used plus the time to finish up
        Assert.True(RuleEngine.SecondsLeft(Link, usedSeconds, Now) >= keeps * 60);
        Assert.Equal(keeps == 0 ? "OutOfTime" : "Allowed", kai["status"]!.GetValue<string>());
    }

    [Fact]
    public void TheTimeToFinishUpIsFiveOneOrNothing()
    {
        var h = Handler();
        foreach (var bad in new[] { 3, -1, 10, 60 })
            Assert.Equal("invalid value", Err(h.Handle($$"""{"type":"update-child","childId":"kai","wrapUpMinutes":{{bad}}}""")));
        Assert.Null(Link.WrapUpMinutes);
        Assert.Equal(new[] { 0, 1, 5 }, RuleEngine.WrapUpChoices);
        // a value written by hand into the file counts as the 5 minutes
        Assert.Equal(5, RuleEngine.WrapUp(Link with { WrapUpMinutes = 42 }));
    }

    [Fact]
    public void ExtraTimeGivenTodayIsTakenBackFirst()
    {
        var h = Handler();
        h.Handle(Extra(30));
        var kai = Child(h.Handle(Extra(-15)));
        Assert.Equal((15, 0, 135), (kai["extraTodayMinutes"]!.GetValue<int>(), kai["lessTodayMinutes"]!.GetValue<int>(), kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>()));
        kai = Child(h.Handle(Extra(-30))); // the rest of the extra time, then 15 minutes of the day's own time
        Assert.Equal((0, 15, 105), (kai["extraTodayMinutes"]!.GetValue<int>(), kai["lessTodayMinutes"]!.GetValue<int>(), kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>()));
    }

    [Fact]
    public void MoreTimeGivesBackWhatWasTakenFirst()
    {
        var h = Handler();
        h.Handle(Extra(-30));
        var kai = Child(h.Handle(Extra(15)));
        Assert.Equal((0, 15, 105), (kai["extraTodayMinutes"]!.GetValue<int>(), kai["lessTodayMinutes"]!.GetValue<int>(), kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>()));
        kai = Child(h.Handle(Extra(30))); // 15 given back, 15 as extra time
        Assert.Equal((15, 0, 135), (kai["extraTodayMinutes"]!.GetValue<int>(), kai["lessTodayMinutes"]!.GetValue<int>(), kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>()));
    }

    [Fact]
    public void GivingBackDoesNotCountAgainstTheCapOfExtraTime()
    {
        var h = Handler();
        h.Handle("""{"type":"update-child","childId":"kai","extraCapMinutes":0}""");
        h.Handle(Extra(-30));
        Assert.Null(Err(h.Handle(Extra(15))));          // given back, though no extra time is allowed
        var kai = Child(h.Handle(Extra(60)));           // the other 15 come back; the rest would be extra time
        Assert.Equal((0, 0, 120), (kai["extraTodayMinutes"]!.GetValue<int>(), kai["lessTodayMinutes"]!.GetValue<int>(), kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>()));
        Assert.Equal("extra-cap", Err(h.Handle(Extra(15)))); // now it is extra time, and the cap says no
    }

    [Fact]
    public void OnADayWithoutALimitThereIsNothingToTake()
    {
        _store.Update(s => s with { Links = s.Links.Select(l => l with { DailyLimitMinutes = 24 * 60 }).ToList() });
        var reply = Handler().Handle(Extra(-30));
        Assert.Equal("no-limit", Err(reply));
        Assert.Null(reply["keepMinutes"]);
        Assert.Equal(0, Link.LessMinutes);
        Assert.Null(Link.LessDate);
        Assert.Equal(24 * 60, RuleEngine.LimitMinutes(Link, Today));
    }

    // Time is taken away, and later the same day the parent gives the day no limit. The day then has no limit: the
    // 30 minutes do not make a day of 23 and a half hours, and the app does not say "30 min less than planned".
    [Fact]
    public void ADayThatGetsNoLimitAfterTimeWasTakenAwayHasNoLimit()
    {
        var h = Handler();
        Assert.Null(Err(h.Handle(Extra(-30))));
        Assert.Equal((90, 30), (RuleEngine.LimitMinutes(Link, Today), RuleEngine.LessToday(Link, Today)));

        // in the weekly plan (the everyday limit) ...
        _store.Update(s => s with { Links = s.Links.Select(l => l with { DailyLimitMinutes = 24 * 60 }).ToList() });
        Assert.Equal((24 * 60, 0), (RuleEngine.LimitMinutes(Link, Today), RuleEngine.LessToday(Link, Today)));
        var kai = Child(h.State());
        Assert.Equal((24 * 60, 0, "Allowed"), (kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>(), kai["lessTodayMinutes"]!.GetValue<int>(), kai["status"]!.GetValue<string>()));
        Assert.Equal(24 * 60, kai["minutesLeft"]!.GetValue<int>());
        // the answer to a second take-away and what the page shows agree: the day has no limit
        Assert.Equal("no-limit", Err(h.Handle(Extra(-15))));

        // ... or by a day with other rules
        _store.Update(s => s with { Links = s.Links.Select(l => l with { DailyLimitMinutes = 120, Exceptions = new() { new DayException(Today, Today, new DayRule(24 * 60, false), "Holiday") } }).ToList() });
        Assert.Equal((24 * 60, 0), (RuleEngine.LimitMinutes(Link, Today), RuleEngine.LessToday(Link, Today)));
        Assert.Equal(0, Child(h.State())["lessTodayMinutes"]!.GetValue<int>());

        // when the day has a limit again, what was taken away today counts again; tomorrow it never does
        _store.Update(s => s with { Links = s.Links.Select(l => l with { Exceptions = null }).ToList() });
        Assert.Equal((90, 30), (RuleEngine.LimitMinutes(Link, Today), RuleEngine.LessToday(Link, Today)));
        Assert.Equal(120, RuleEngine.LimitMinutes(Link, Today.AddDays(1)));
    }

    [Fact]
    public void WhenTheTimeIsUsedUpNothingIsTaken()
    {
        _usedSeconds = 120 * 60;
        var reply = Handler().Handle(Extra(-15));
        Assert.Equal("less-floor", Err(reply));
        Assert.Equal(0, reply["leftMinutes"]!.GetValue<int>());
        Assert.Equal(0, Link.LessMinutes);
    }

    [Fact]
    public void TheSettingsWindowKeepsAMinuteMoreBecauseItsUsedTimeCanBeBehind()
    {
        // the window reads the used time from the service's file, which is written every 30 seconds
        _usedSeconds = 100 * 60;
        var kai = Child(Handler(pcWindow: true).Handle(Extra(-60)));
        Assert.Equal(106, kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>());
        Assert.True(UsageStore.FileLagSeconds >= 30);
        Assert.Contains("_usedSeconds(l.Sid, today) + (_pcWindow ? UsageStore.FileLagSeconds : 0)", Source("CommandHandler.cs"));
        Assert.Contains("new UsageStore().Get(sid, today) + UsageStore.FileLagSeconds", Source("Cli.cs")); // gg reads the file too
    }

    [Fact]
    public void FromAPhoneTakingTimeAwayNeedsNoParentPin()
    {
        // it takes no protection away; the PIN stays for what does (PhonePinTests)
        _store.Update(s => s with { ParentPin = ParentPin.Hash(Pin) });
        var h = Handler();
        Assert.Null(Err(h.Handle(Extra(-15), fromPhone: true, phoneId: "p1")));
        Assert.Null(Err(h.Handle("""{"type":"update-child","childId":"kai","wrapUpMinutes":1}""", fromPhone: true, phoneId: "p1")));
        Assert.Equal((15, 1), (Link.LessMinutes, Link.WrapUpMinutes));
        Assert.False(CommandHandler.NeedsPin("extra-time", JsonNode.Parse(Extra(-240))!.AsObject()));
    }

    [Fact]
    public void ASettingsFileWithoutTheNewFieldsLoadsAsBeforeAndIsSavedWithThem()
    {
        File.WriteAllText(Path.Combine(_dir, "settings.json"),
            "{\"Links\":[{\"ChildId\":\"kai\",\"ChildName\":\"Kai\",\"Sid\":\"" + Kai + "\",\"DailyLimitMinutes\":90,\"ExtraMinutes\":15,\"ExtraDate\":\"2026-11-09\"}],\"Version\":2}");
        File.Delete(Path.Combine(_dir, "settings.json.bak"));
        var store = new SettingsStore();
        var old = store.Load().Links.Single();
        Assert.Equal(0, old.LessMinutes);
        Assert.Null(old.LessDate);
        Assert.Null(old.WrapUpMinutes);
        Assert.Equal(0, RuleEngine.LessToday(old, Today));
        Assert.Equal(5, RuleEngine.WrapUp(old));
        Assert.Equal(105, RuleEngine.LimitMinutes(old, Today)); // the plan and today's extra time, as before
        Assert.Equal(90, RuleEngine.LimitMinutes(old, Today.AddDays(1)));

        store.Update(s => s with { Links = s.Links.Select(l => RuleEngine.TakeAway(l, Today, 20, 0, out _)).ToList() });
        var saved = JsonNode.Parse(File.ReadAllText(Path.Combine(_dir, "settings.json")))!["Links"]![0]!.AsObject();
        Assert.Equal(0, saved["ExtraMinutes"]!.GetValue<int>());
        Assert.Equal(5, saved["LessMinutes"]!.GetValue<int>());
        Assert.Equal("2026-11-09", saved["LessDate"]!.GetValue<string>());
        Assert.True(saved.ContainsKey("WrapUpMinutes"));
        var again = new SettingsStore().Load().Links.Single();
        Assert.Equal((5, Today, 85), (again.LessMinutes, again.LessDate!.Value, RuleEngine.LimitMinutes(again, Today)));
    }

    [Fact]
    public void TheStateSentToAnOlderAppOnlyGainsFields()
    {
        var kai = Child(Handler().State()).AsObject();
        foreach (var key in new[] { "childId", "name", "limitMinutes", "usedMinutes", "minutesLeft", "locked", "bedtimeOn", "bedtimeStart", "bedtimeEnd",
                     "status", "web", "today", "ask", "extraCapMinutes", "extraTodayMinutes", "bedtimeSkipped", "week", "rulesRev", "exceptions" })
            Assert.True(kai.ContainsKey(key), key);
        Assert.Equal(120, kai["limitMinutes"]!.GetValue<int>());
        Assert.Equal(120, kai["today"]!["limitWithExtraMinutes"]!.GetValue<int>());
        // new, and saying "as before" while nothing was taken away
        Assert.Equal(0, kai["lessTodayMinutes"]!.GetValue<int>());
        Assert.Equal(5, kai["wrapUpMinutes"]!.GetValue<int>());
    }

    [Theory]
    //          plan extra less  used  keep ask | taken extra less
    [InlineData(120, 0, 0, 0, 5, 30, 30, 0, 30)]
    [InlineData(120, 30, 0, 0, 5, 15, 15, 15, 0)]
    [InlineData(120, 30, 0, 0, 5, 45, 45, 0, 15)]
    [InlineData(120, 0, 30, 0, 5, 30, 30, 0, 60)]         // a second time on one day adds up
    [InlineData(120, 0, 0, 115 * 60, 5, 30, 0, 0, 0)]      // exactly the time to finish up is left: nothing goes
    [InlineData(120, 0, 0, 110 * 60, 5, 30, 5, 0, 5)]
    [InlineData(120, 0, 0, 110 * 60, 0, 30, 10, 0, 10)]
    [InlineData(120, 0, 0, 0, 5, 240, 115, 0, 115)]        // never the whole day: 5 minutes stay
    [InlineData(1440, 0, 0, 0, 5, 30, 0, 0, 0)]            // a day without a limit
    [InlineData(1380, 120, 0, 0, 5, 30, 30, 30, 0)]        // extra time past the 24 hours of a day counted for nothing
    [InlineData(0, 0, 0, 0, 5, 30, 0, 0, 0)]               // a day without any time
    [InlineData(120, 0, 0, 0, 5, 0, 0, 0, 0)]
    [InlineData(120, 0, 0, 0, 5, -15, 0, 0, 0)]
    public void TakeAway(int plan, int extra, int less, int usedSeconds, int keep, int ask, int taken, int extraAfter, int lessAfter)
    {
        var link = new ChildLink("k", "K", "S", plan, ExtraMinutes: extra, ExtraDate: Today, LessMinutes: less, LessDate: Today, WrapUpMinutes: keep);
        var before = RuleEngine.LimitMinutes(link, Today);
        var next = RuleEngine.TakeAway(link, Today, ask, usedSeconds, out var got);
        Assert.Equal(taken, got);
        Assert.Equal(before - taken, RuleEngine.LimitMinutes(next, Today)); // the day's time drops by exactly what was taken
        if (taken == 0) { Assert.Same(link, next); return; }
        Assert.Equal((extraAfter, lessAfter), (RuleEngine.ExtraToday(next, Today), RuleEngine.LessToday(next, Today)));
        Assert.True(RuleEngine.LimitMinutes(next, Today) * 60 >= usedSeconds + keep * 60);
    }

    [Fact]
    public void WhatWasTakenCountsForThatDayOnly()
    {
        var yesterday = new ChildLink("k", "K", "S", 120, LessMinutes: 45, LessDate: Today.AddDays(-1));
        Assert.Equal(0, RuleEngine.LessToday(yesterday, Today));
        Assert.Equal(120, RuleEngine.LimitMinutes(yesterday, Today));
        Assert.Equal(75, RuleEngine.LimitMinutes(yesterday, Today.AddDays(-1)));
        // a new day starts at nothing taken
        var today = RuleEngine.TakeAway(yesterday, Today, 15, 0, out var taken);
        Assert.Equal((15, 15, Today), (taken, today.LessMinutes, today.LessDate!.Value));
        Assert.Same(yesterday, RuleEngine.GiveBack(yesterday, Today, 30, out var given));
        Assert.Equal(0, given);
    }

    // The child's window: the day's time dropped, so a parent took time away.
    [Fact]
    public void TheChildsWindowSeesThatTimeWasTaken()
    {
        var now = new DayLimit(Today, 105);
        Assert.Equal(15, LimitChange.Taken(new DayLimit(Today, 120), now));
        Assert.Equal(0, LimitChange.Taken(null, now));                               // the first status
        Assert.Equal(0, LimitChange.Taken(new DayLimit(Today, 105), now));           // nothing changed
        Assert.Equal(0, LimitChange.Taken(new DayLimit(Today, 90), now));            // more time: no "less" note
        Assert.Equal(0, LimitChange.Taken(new DayLimit(Today.AddDays(-1), 180), now)); // yesterday had more: a new day, not a parent
        Assert.Equal(0, LimitChange.Taken(new DayLimit(Today, 24 * 60), now));       // the day had no limit before: the usual notes do

        // the note comes in place of the step's note of that look, the step is remembered, and the sound plays
        var window = Source("ChildWindow.cs");
        var show = window[window.IndexOf("private void Show(JsonObject s, DateOnly asked)", StringComparison.Ordinal)..window.IndexOf("// When a parent answers \"Ask for more time\"", StringComparison.Ordinal)];
        Assert.Contains("taken = LimitChange.Taken(_dayLimit, now);", show);
        Assert.Contains("if (asked == today && s[\"limitMinutes\"]?.GetValue<int>() is int limit)", show);
        Assert.True(show.IndexOf("_lastWarning = note.Last;", StringComparison.Ordinal) < show.IndexOf("WarningToast.LessTime(taken, left)", StringComparison.Ordinal));
        Assert.Contains("var toast = taken > 0 ? WarningToast.LessTime(taken, left) : note.Show is int step ? WarningToast.ForStep(step, seconds) : null;", show);
        // only while the PC may be used: when the time ran out at once, the notice is what the child sees
        Assert.True(show.IndexOf("if (verdict == \"Allowed\")", StringComparison.Ordinal) < show.IndexOf("WarningToast.LessTime", StringComparison.Ordinal));
        Assert.True(show.IndexOf("WarningToast.LessTime", StringComparison.Ordinal) < show.IndexOf("_block.Show(s);", StringComparison.Ordinal));
    }

    [Fact]
    public void TheNoteSaysHowMuchWasTakenAndWhatIsLeft()
    {
        using var note = WarningToast.LessTime(15, 25);
        Assert.Equal(Txt.S("15 minutes less today. 25 minutes left.", "Heute 15 Minuten weniger. Noch 25 Minuten."), note.AccessibleName);
        Assert.Equal(AccessibleRole.Alert, note.AccessibleRole);
        Assert.Equal(Ui.Warm, note.Number);
        Assert.Equal(Ui.Raised, note.BackColor);
        Assert.InRange(note.Width, 180, 460);
        Assert.InRange(note.Height, 75, 130);

        using var one = WarningToast.LessTime(1, 1);
        Assert.Equal(Txt.S("1 minute less today. 1 minute left.", "Heute 1 Minute weniger. Noch 1 Minute."), one.AccessibleName);
        using var hours = WarningToast.LessTime(60, 105);
        Assert.Equal(Txt.S("60 minutes less today. 1 h 45 min left.", "Heute 60 Minuten weniger. Noch 1 h 45 min."), hours.AccessibleName);
    }
}
