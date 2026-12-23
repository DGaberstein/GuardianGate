using GuardianGate.Service;
using Xunit;

public class RuleEngineTests
{
    private static ChildLink Link(int limit = 120, bool locked = false, bool bedtime = true, int extra = 0, DateOnly? extraDate = null) =>
        new("mia", "Mia", "S-1-5-21-1", limit, bedtime, null, null, locked, extra, extraDate);

    private static DateTime At(int h, int m = 0) => new(2026, 11, 9, h, m, 0);

    [Fact] public void Allows_use_inside_limit_and_outside_bedtime() =>
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(Link(), 60 * 60, At(15)));

    [Fact] public void Ends_session_when_limit_reached() =>
        Assert.Equal(Verdict.OutOfTime, RuleEngine.Evaluate(Link(120), 120 * 60, At(15)));

    [Fact] public void Blocks_during_bedtime_evening() =>
        Assert.Equal(Verdict.Bedtime, RuleEngine.Evaluate(Link(), 0, At(21, 30)));

    [Fact] public void Blocks_during_bedtime_after_midnight() =>
        Assert.Equal(Verdict.Bedtime, RuleEngine.Evaluate(Link(), 0, At(6, 59)));

    [Fact] public void Allows_right_after_bedtime_ends() =>
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(Link(), 0, At(7)));

    [Fact] public void Bedtime_can_be_switched_off() =>
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(Link(bedtime: false), 0, At(22)));

    [Fact] public void Lock_now_wins_over_everything() =>
        Assert.Equal(Verdict.Locked, RuleEngine.Evaluate(Link(locked: true), 0, At(15)));

    [Fact] public void Extra_minutes_count_only_on_their_day()
    {
        var today = DateOnly.FromDateTime(At(15));
        Assert.Equal(Verdict.Allowed, RuleEngine.Evaluate(Link(120, extra: 30, extraDate: today), 130 * 60, At(15)));
        Assert.Equal(Verdict.OutOfTime, RuleEngine.Evaluate(Link(120, extra: 30, extraDate: today.AddDays(-1)), 130 * 60, At(15)));
    }

    [Fact] public void Minutes_left_never_goes_negative() =>
        Assert.Equal(0, RuleEngine.MinutesLeft(Link(60), 90 * 60, At(15)));
}
