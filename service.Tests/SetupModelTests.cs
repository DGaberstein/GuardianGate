using System.Windows.Forms;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class SetupModelTests
{
    private static ChildLink Kai() => new("kai", "Kai", "S-1-5-21-5", 120, true, null, null, Web: new WebFilterSettings());

    [Fact]
    public void SetupInstallsBeforeItChangesAccounts()
    {
        var steps = SetupOrder.Steps(update: false);
        Assert.Equal(new[] { SetupOrder.Install, SetupOrder.SaveRules, SetupOrder.MakeStandard }, steps);
        Assert.Equal(new[] { SetupOrder.Install }, SetupOrder.Steps(update: true)); // an update changes no rules or accounts
    }

    [Theory]
    [InlineData(true, false, ParentApp.Window.Web)]
    [InlineData(true, true, ParentApp.Window.Older)]   // WebView2 is there but did not start
    [InlineData(false, false, ParentApp.Window.Older)]
    [InlineData(false, true, ParentApp.Window.Older)]
    public void TheOlderSettingsWindowOpensWhenTheNewOneCannot(bool webAvailable, bool webFailed, ParentApp.Window expected) =>
        Assert.Equal(expected, ParentApp.SettingsKind(webAvailable, webFailed));

    [Fact]
    public void PresetFridayHasAFreeNightAndSundayASchoolNight()
    {
        var week = Presets.Week(Presets.All[1]); // 10 to 13
        Assert.Equal(120, week[4].LimitMinutes);            // Friday: school day time
        Assert.Equal(new TimeOnly(21, 30), week[4].Start);  // but a free night
        Assert.Equal(180, week[6].LimitMinutes);            // Sunday: free day time
        Assert.Equal(new TimeOnly(20, 30), week[6].Start);  // but a school night
    }

    [Fact]
    public void SevenEqualDaysAreStoredAsEverydayRules()
    {
        var day = new DayRule(90, true, new TimeOnly(20, 0), new TimeOnly(7, 0));
        var link = WeekModel.ToLink(Kai(), Enumerable.Repeat(day, 7).ToArray());
        Assert.Null(link.Week);
        Assert.Equal(90, link.DailyLimitMinutes);
        Assert.Equal(new TimeOnly(20, 0), link.BedtimeStart);
    }

    [Fact]
    public void DefaultBedtimeWrittenEitherWayCountsAsEqual()
    {
        var days = Enumerable.Repeat(new DayRule(120), 6).Append(new DayRule(120, true, RuleEngine.DefaultBedStart, RuleEngine.DefaultBedEnd)).ToArray();
        Assert.Null(WeekModel.ToLink(Kai(), days).Week);
    }

    [Fact]
    public void DifferentDaysRoundTrip()
    {
        var week = Presets.Week(Presets.All[2]);
        var link = WeekModel.ToLink(Kai(), week);
        Assert.NotNull(link.Week);
        Assert.Equal(7, link.Week!.Count);
        Assert.Equal(week, WeekModel.FromLink(link));
        // The rules engine sees the same thing the grid showed.
        Assert.Equal(270, RuleEngine.LimitMinutes(link, new DateOnly(2026, 11, 14))); // a Saturday
    }

    [Fact]
    public void OldEverydayLinkFillsTheWholeGrid()
    {
        var old = new ChildLink("a", "Kai", "S-1-5-21-5", 180, true, new TimeOnly(21, 0), new TimeOnly(7, 0));
        Assert.All(WeekModel.FromLink(old), d => Assert.Equal(new DayRule(180, true, new TimeOnly(21, 0), new TimeOnly(7, 0)), d));
    }

    [Fact]
    public void KeepsWhatTheGridDoesNotShow()
    {
        var link = Kai() with { Locked = true, ExtraMinutes = 30, ExtraDate = new DateOnly(2026, 11, 9) };
        var after = WeekModel.ToLink(link, Presets.Week(Presets.All[0]));
        Assert.True(after.Locked);
        Assert.Equal(30, after.ExtraMinutes);
        Assert.Equal("kai", after.ChildId);
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(7, 0)] [InlineData(8, 15)] [InlineData(100, 105)] [InlineData(5000, 1440)]
    public void NearestChoice(int minutes, int expected) => Assert.Equal(expected, WeekModel.Nearest(minutes));

    [Theory]
    [InlineData(100)] [InlineData(5)] [InlineData(1)] [InlineData(735)]
    public void AStoredValueIsAddedToTheChoicesInOrder(int stored)
    {
        var list = WeekModel.ChoicesWith(stored);
        Assert.Contains(stored, list);
        Assert.Equal(list.OrderBy(x => x).ToArray(), list);
        Assert.Equal(WeekModel.MinuteChoices.Length + 1, list.Length);
        Assert.Equal(WeekModel.MinuteChoices, WeekModel.ChoicesWith(120));
        Assert.Equal(WeekModel.MinuteChoices, WeekModel.ChoicesWith(-5)); // nothing odd is added
        Assert.Equal(WeekModel.MinuteChoices, WeekModel.ChoicesWith(5000));
    }

    [Fact]
    public void Labels()
    {
        Assert.Equal("1:30 h", WeekModel.Format(90, german: false));
        Assert.Equal("No limit", WeekModel.Format(1440, german: false));
        Assert.Equal("Unbegrenzt", WeekModel.Format(1440, german: true));
    }

    [Theory]
    [InlineData(true, System.Windows.Forms.CloseReason.UserClosing, false)]
    [InlineData(false, System.Windows.Forms.CloseReason.UserClosing, true)]
    [InlineData(true, System.Windows.Forms.CloseReason.WindowsShutDown, true)]
    [InlineData(true, System.Windows.Forms.CloseReason.TaskManagerClosing, true)]
    public void SetupCannotBeClosedByTheUserWhileItWorks(bool busy, System.Windows.Forms.CloseReason reason, bool allowed) =>
        Assert.Equal(allowed, ParentWindow.CloseAllowed(busy, reason));

    [Fact]
    public void TheSafeAnswerIsTheDefaultInQuestions()
    {
        Assert.Equal(DialogResult.No, InApp.DefaultFor(MessageBoxButtons.YesNo, DialogResult.No));
        Assert.Equal(DialogResult.Cancel, InApp.DefaultFor(MessageBoxButtons.YesNoCancel, DialogResult.Cancel));
        Assert.Equal(DialogResult.Yes, InApp.DefaultFor(MessageBoxButtons.YesNo, null));        // no safe answer given: main button
        Assert.Equal(DialogResult.OK, InApp.DefaultFor(MessageBoxButtons.OK, DialogResult.No)); // not one of the buttons
    }

    [Fact]
    public void UninstallEndTextSaysWhatStays()
    {
        var dir = @"C:\ProgramData\GuardianGate";
        var kept = UninstallText.Done(keptData: true, failed: 0, dir);
        var gone = UninstallText.Done(keptData: false, failed: 0, dir);
        Assert.Contains(dir, kept);           // with "keep" ticked the folder with the rules stays
        Assert.DoesNotContain(dir, gone);
        Assert.NotEqual(kept, gone);
        Assert.Contains("--cleanup", UninstallText.Done(keptData: true, failed: 2, dir));
    }

    [Fact]
    public void UninstallIntroNamesEverythingItRemoves()
    {
        var intro = UninstallText.Intro();
        Assert.Contains("DNS", intro);
        Assert.Contains("gg", intro);
        Assert.Contains("PATH", intro);
    }

    [Fact]
    public void PreviewAccountsAreSamplesOnly()
    {
        // The product pictures are made in the preview; they must never show the real account name.
        Assert.DoesNotContain(Preview.Accounts, a => a.Name.Equals(Environment.UserName, StringComparison.OrdinalIgnoreCase));
        Assert.NotEqual(Environment.UserName, Preview.ParentName, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(Preview.Accounts, a => a.Sid == Preview.ParentSid && a.IsAdministrator);
    }

    [Fact]
    public void ThePreviewPicturesShowOneSampleFamily()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var kai = Preview.SampleKai(today);
        // the same bedtime on every day and in every picture
        foreach (var day in WeekModel.FromLink(kai))
        {
            Assert.True(day.BedtimeOn);
            Assert.Equal(Preview.BedStart, day.Start);
            Assert.Equal(Preview.BedEnd, day.End);
        }
        var rule = RuleEngine.RuleFor(kai, today);
        foreach (var verdict in new[] { "Allowed", "OutOfTime", "Bedtime" })
        {
            var s = Preview.ChildStatus(verdict);
            Assert.Equal(rule.LimitMinutes, s["limitMinutes"]!.GetValue<int>());
            Assert.Equal(Preview.UsedToday, s["usedMinutes"]!.GetValue<int>());
            if (verdict == "Allowed")
            {
                Assert.Equal(rule.LimitMinutes - Preview.UsedToday, s["minutesLeft"]!.GetValue<int>());
                Assert.Equal(Preview.BedStart.ToString("HH:mm"), s["bedtimeAt"]!.GetValue<string>());
            }
            if (verdict == "Bedtime") Assert.Equal(Preview.BedEnd.ToString("HH:mm"), s["freeAt"]!.GetValue<string>());
        }
        // the parent's own account is never offered as a child
        Assert.DoesNotContain(Preview.ChildCandidates, a => a.Sid == Preview.ParentSid);
        Assert.Contains("!Preview.Shooting", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "ChildWindow.cs")));
    }

    private const string Me = "S-1-5-21-1001";
    private static List<WinAccount> Accounts() => new()
    {
        new("Parent", Me, true), new("Kai", "S-1-5-21-5", false), new("Anna", "S-1-5-21-6", false),
        new("Guest", "S-1-5-21-501", false), new("Tom", "S-1-5-21-7", true),
    };

    [Fact]
    public void EveryStandardAccountWithoutRulesIsAWarning()
    {
        var rows = ProtectionChecks.AccountRows(Accounts(), new() { Kai() }, Me);
        Assert.Contains(rows, r => r.Ok && r.Text.StartsWith("Kai"));
        Assert.Contains(rows, r => !r.Ok && r.Text == Txt.S("Anna can use this PC without any limits", "Anna kann diesen PC ohne Grenzen nutzen"));
        Assert.Contains(rows, r => !r.Ok && r.Text.StartsWith("Guest"));
        Assert.DoesNotContain(rows, r => r.Text.StartsWith("Parent") || r.Text.StartsWith("Tom")); // other administrators: not children
    }

    [Fact]
    public void AnAdministratorChildIsNeverOk()
    {
        var tom = new ChildLink("tom", "Tom", "S-1-5-21-7", 60);
        var rows = ProtectionChecks.AccountRows(Accounts(), new() { Kai(), tom }, Me);
        Assert.Contains(rows, r => !r.Ok && r.Text.StartsWith("Tom"));
        Assert.False(rows.All(r => r.Ok));
    }

    [Fact]
    public void AGoneAccountIsShown()
    {
        var rows = ProtectionChecks.AccountRows(new() { new("Parent", Me, true) }, new() { Kai() }, Me);
        Assert.Single(rows); Assert.False(rows[0].Ok); Assert.StartsWith("Kai", rows[0].Text);
    }
}
// The windows fit the usable screen (without the taskbar), also on 1366 x 768 or at 150 % scaling.
public class WindowSizeTests
{
    [Fact]
    public void ABigScreenGetsTheFullSize() =>
        Assert.Equal(new System.Drawing.Size(920, 720), ParentWindow.FitSize(new(920, 720), new(0, 0, 1920, 1040)));

    [Fact]
    public void ASmallScreenGetsWhatFitsWithAMargin()
    {
        // 1366 x 768 with a 40 px taskbar: 728 px usable
        var size = ParentWindow.FitSize(new(920, 720), new(0, 0, 1366, 728));
        Assert.Equal(920, size.Width);
        Assert.True(size.Height <= 728 - 2 * ParentWindow.ScreenMargin);
        // 1920 x 1080 at 150 % (Windows scales the window): about 1280 x 693 usable
        size = ParentWindow.FitSize(new(920, 720), new(0, 0, 1280, 693));
        Assert.True(size.Height <= 693 - 2 * ParentWindow.ScreenMargin);
    }

    [Fact]
    public void TheMinimumNeverExceedsTheScreen()
    {
        var min = ParentWindow.FitSize(new(800, 560), new(0, 0, 1024, 520));
        Assert.True(min.Height <= 520 && min.Width <= 1024);
    }
}
