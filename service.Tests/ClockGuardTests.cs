using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class ClockGuardTests
{
    private static readonly DateTime Monday = new(2026, 11, 9, 21, 0, 0, DateTimeKind.Local);

    [Fact]
    public void NormallyTheDayIsToday()
    {
        Assert.Equal(DateOnly.FromDateTime(Monday), ClockGuard.Day(Monday, null));
        Assert.Equal(DateOnly.FromDateTime(Monday), ClockGuard.Day(Monday, Monday.AddMinutes(-1)));
        Assert.Equal(new DateOnly(2026, 11, 10), ClockGuard.Day(Monday.AddHours(4), Monday)); // midnight passed
    }

    [Fact]
    public void AClockSetBackKeepsTheLastKnownDay()
    {
        var setBack = Monday.AddDays(-1);
        Assert.True(ClockGuard.WentBack(setBack, Monday));
        Assert.Equal(DateOnly.FromDateTime(Monday), ClockGuard.Day(setBack, Monday));
    }

    [Fact]
    public void SmallCorrectionsAreNotTampering()
    {
        // Windows time sync moves the clock by seconds or a few minutes.
        Assert.False(ClockGuard.WentBack(Monday.AddMinutes(-9), Monday));
        Assert.Equal(DateOnly.FromDateTime(Monday), ClockGuard.Day(Monday.AddMinutes(-9), Monday));
        Assert.True(ClockGuard.WentBack(Monday.AddMinutes(-11), Monday));
    }

    [Fact]
    public void TheLastKnownTimeKeepsRunningWhileTheClockIsBack()
    {
        var known = Monday.AddHours(2.9); // 23:54 Monday
        var back = Monday.AddDays(-1);
        // 10 minutes of real time later: the last known time has moved on to Tuesday, the clock is still a day behind.
        for (var i = 0; i < 10; i++) { known = ClockGuard.Next(back, known, 60); back = back.AddMinutes(1); }
        Assert.Equal(new DateOnly(2026, 11, 10), ClockGuard.Day(back, known));
        Assert.Equal(Monday.AddMinutes(10).ToUniversalTime(), ClockGuard.Next(Monday.AddMinutes(10), Monday, 60)); // a normal clock wins
    }
}
