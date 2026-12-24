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