using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

// The parent screens hold no rules of their own: loading a child into the editor and reading it back changes nothing.
public class RulesEditorTests
{
    [Fact]
    public void LoadThenApplyKeepsEverything()
    {
        var week = Presets.Week(Presets.All[2]);
        var link = WeekModel.ToLink(new ChildLink("kai", "Kai", "S-1-5-21-5", 120, Web: new WebFilterSettings(Blocked: new() { "tiktok.com" }, NoPrivateWindows: false)), week)
            with { Exceptions = new() { new DayException(new DateOnly(2099, 12, 24), new DateOnly(2099, 12, 26), new DayRule(300, false), "Christmas") }, Locked = true };
        using var editor = new RulesEditor();
        editor.Load(link);
        var back = editor.Apply(link);
        Assert.Equal(week, WeekModel.FromLink(back));
        Assert.Equal("tiktok.com", back.Web!.Blocked!.Single());
        Assert.False(back.Web.NoPrivateWindows);
        Assert.Equal("Christmas", back.Exceptions!.Single().Note);
        Assert.True(back.Locked);
        Assert.Equal("Kai", back.ChildName);
    }

    [Fact]
    public void ExceptionsStayInAddedOrderSoTheLastAddedCounts()
    {
        var holiday = new DayException(new DateOnly(2099, 12, 20), new DateOnly(2099, 12, 31), new DayRule(240, false), "Holiday");
        var exam = new DayException(new DateOnly(2099, 12, 22), new DateOnly(2099, 12, 22), new DayRule(30, true), "Exam");
        var list = RulesEditor.Added(new() { exam }, holiday); // the holiday was added after the exam day
        Assert.Equal(new[] { exam, holiday }, list);
        var link = new ChildLink("kai", "Kai", "S-1-5-21-5", 120) with { Exceptions = list };
        Assert.Equal(240, RuleEngine.RuleFor(link, new DateOnly(2099, 12, 22)).LimitMinutes);
        Assert.Equal(new[] { RulesEditor.ExceptionStanding.Replaced, RulesEditor.ExceptionStanding.Counts }, RulesEditor.Standings(list));

        using var editor = new RulesEditor();
        editor.Load(link);
        Assert.Equal(new[] { exam, holiday }, editor.Apply(link).Exceptions);
    }

    [Fact]
    public void APartlyCoveredExceptionIsMarked()
    {
        var a = new DayException(new DateOnly(2099, 12, 20), new DateOnly(2099, 12, 24), new DayRule(240, false));
        var b = new DayException(new DateOnly(2099, 12, 23), new DateOnly(2099, 12, 27), new DayRule(60, false));
        var c = new DayException(new DateOnly(2099, 11, 1), new DateOnly(2099, 11, 1), new DayRule(60, false));
        Assert.Equal(new[] { RulesEditor.ExceptionStanding.PartlyReplaced, RulesEditor.ExceptionStanding.Counts, RulesEditor.ExceptionStanding.Alone },
            RulesEditor.Standings(new[] { a, b, c }));
    }
    [Fact]
    public void AllowOnlyModeIsKept()
    {
        var link = new ChildLink("kai", "Kai", "S-1-5-21-5", 120, Web: new WebFilterSettings(Blocked: new() { "tiktok.com" }, OnlyAllowed: new() { "school.edu", "wikipedia.org" }));
        using var editor = new RulesEditor();
        editor.Load(link);
        var back = editor.Apply(link);
        Assert.Equal(new[] { "school.edu", "wikipedia.org" }, back.Web!.OnlyAllowed);
        Assert.Equal(new[] { "tiktok.com" }, back.Web.Blocked); // kept for when the parent switches back
        Assert.Equal(new[] { "*" }, WebFilterPolicy.Build(back.Web)!.Blocklist);
    }

    [Fact]
    public void WizardAndSettingsWindowsCanBeBuilt()
    {
        using var dialog = new ExceptionDialog(new DayRule(120));
        using var account = new NewAccountDialog();
        Assert.NotNull(dialog.Text);
        Assert.NotNull(account.Text);
    }
}