using System.Globalization;
using Xunit;

namespace GuardianGate.Service.Tests;

// Plurals, dates by the Windows region and an example that matches the weekly plan.
public class TxtTests
{
    [Theory]
    [InlineData(1, false, "1 day")] [InlineData(2, false, "2 days")] [InlineData(0, false, "0 days")]
    [InlineData(1, true, "1 Tag")] [InlineData(3, true, "3 Tagen")]
    public void DaysHaveTheirPlural(int n, bool german, string expected) => Assert.Equal(expected, Txt.Days(n, german));

    [Fact]
    public void DatesFollowTheRegion()
    {
        var day = new DateOnly(2026, 12, 25);
        Assert.Equal("Fri 12/25/2026", Txt.Date(day, CultureInfo.GetCultureInfo("en-US")));
        Assert.Matches(@"^Fr\.? 25\.12\.2026$", Txt.Date(day, CultureInfo.GetCultureInfo("de-DE"))); // "Fr" or "Fr." by Windows version
        Assert.Equal("Fri 25/12/2026", Txt.Date(day, CultureInfo.GetCultureInfo("en-GB")));
        Assert.Equal("Fri 12/25/2026 \u2013 Sat 12/26/2026", Txt.DateRange(day, day.AddDays(1), CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal("Fri 12/25/2026", Txt.DateRange(day, day, CultureInfo.GetCultureInfo("en-US")));
    }

    [Fact]
    public void NoFixedDateFormatIsLeftInTheWindows()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service");
        foreach (var file in Directory.GetFiles(dir, "*.cs"))
            Assert.DoesNotContain("dd.MM", File.ReadAllText(file));
        Assert.DoesNotContain("day(s)", File.ReadAllText(Path.Combine(dir, "SettingsUi.cs")));
    }

    [Fact]
    public void TheMidnightExampleComesFromThePlan()
    {
        var week = Enumerable.Range(0, 7).Select(i => new DayRule(120, true, new TimeOnly(20, 0), new TimeOnly(21, 0))).ToArray();
        Assert.Null(RulesEditor.MidnightExample(week, german: false)); // no bedtime past midnight
        week[4] = new DayRule(120, true, new TimeOnly(22, 30), new TimeOnly(8, 0));
        Assert.Equal("Friday 22:30 to 08:00 also covers Saturday morning.", RulesEditor.MidnightExample(week, german: false));
        week[6] = new DayRule(120, true, new TimeOnly(21, 0), new TimeOnly(7, 0));
        week[4] = week[4] with { BedtimeOn = false };
        Assert.Equal("Sonntag 21:00 bis 07:00 gilt auch Montagmorgen.", RulesEditor.MidnightExample(week, german: true));
    }
}
