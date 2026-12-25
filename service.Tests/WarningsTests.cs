using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class WarningsTests
{
    // Runs the child window's polling (every 2 seconds) over a stretch of time left and lists the notes shown.
    private static List<int> Notes(IEnumerable<int> secondsLeft, ref int? last)
    {
        var shown = new List<int>();
        foreach (var s in secondsLeft)
        {
            var r = Warnings.Next(s, last);
            last = r.Last;
            if (r.Show is int step) shown.Add(step);
        }
        return shown;
    }

    private static IEnumerable<int> Down(int from, int to) { for (var s = from; s >= to; s -= 2) yield return s; }

    [Fact]
    public void AFullCountdownGivesEachNoteOnce()
    {
        int? last = null;
        Assert.Equal(new[] { 600, 300, 60, 30 }, Notes(Down(900, 0), ref last));
    }

    [Fact]
    public void StartingAtThreeMinutesGivesOneNoteThenTheLastOnes()
    {
        int? last = null;
        Assert.Equal(new[] { 300 }, Notes(Down(180, 62), ref last)); // one note, not the 10- and 5-minute ones together
        Assert.Equal(new[] { 60, 30 }, Notes(Down(60, 0), ref last));
    }

    [Fact]
    public void StartingAtOneMinuteGivesOneNote()
    {
        int? last = null;
        Assert.Equal(new[] { 60 }, Notes(Down(60, 32), ref last));
    }

    [Fact]
    public void MoreTimeAfterTheLastNoteBringsTheFiveMinuteNoteBack()
    {
        int? last = null;
        Assert.Equal(new[] { 600, 300, 60 }, Notes(Down(700, 50), ref last));
        // A parent gives 8 more minutes: no note at once, then the 5-minute note again.
        Assert.Equal(new[] { 300, 60, 30 }, Notes(Down(530, 0), ref last));
    }

    [Fact]
    public void ThirtySecondsLeftHasItsOwnNote()
    {
        int? last = 60;
        var r = Warnings.Next(30, last);
        Assert.Equal(30, r.Show);
        Assert.Null(Warnings.Next(28, r.Last).Show);
        Assert.Null(Warnings.Next(0, r.Last).Show);
    }

    [Fact]
    public void SecondsLeftFollowTheLimitAndBedtime()
    {
        var now = new DateTime(2026, 11, 9, 19, 58, 30);
        var link = new ChildLink("kai", "Kai", "S-1", 60, BedtimeOn: true, BedtimeStart: new TimeOnly(20, 0));
        Assert.Equal(90, RuleEngine.SecondsLeft(link, 0, now)); // bedtime comes first
        Assert.Equal(15, RuleEngine.SecondsLeft(link with { BedtimeOn = false }, 3585, now));
        Assert.Equal(0, RuleEngine.SecondsLeft(link with { Locked = true }, 0, now));
    }
}
