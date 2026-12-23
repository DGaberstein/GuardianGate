namespace GuardianGate.Service;

public enum Verdict { Allowed, OutOfTime, Bedtime, Locked }

// Pure decision logic with no Windows calls, so it can be unit tested.
public static class RuleEngine
{
    public static readonly TimeOnly DefaultBedStart = new(21, 0);
    public static readonly TimeOnly DefaultBedEnd = new(7, 0);

    public static Verdict Evaluate(ChildLink link, int usedSeconds, DateTime now)
    {
        if (link.Locked) return Verdict.Locked;

        var start = link.BedtimeStart ?? DefaultBedStart;
        var end = link.BedtimeEnd ?? DefaultBedEnd;
        if (link.BedtimeOn && InWindow(start, end, TimeOnly.FromDateTime(now))) return Verdict.Bedtime;

        var extra = link.ExtraDate == DateOnly.FromDateTime(now) ? link.ExtraMinutes : 0;
        if (usedSeconds >= (link.DailyLimitMinutes + extra) * 60) return Verdict.OutOfTime;

        return Verdict.Allowed;
    }

    // Time counts only while the session is on screen and not behind the lock screen.
    public static bool CountsAsUse(UserSession s) => s.Active && !s.Locked;

    // The window may cross midnight, for example 21:00 to 07:00.
    public static bool InWindow(TimeOnly start, TimeOnly end, TimeOnly t) =>
        start <= end ? t >= start && t < end : t >= start || t < end;

    public static int MinutesLeft(ChildLink link, int usedSeconds, DateTime now)
    {
        var extra = link.ExtraDate == DateOnly.FromDateTime(now) ? link.ExtraMinutes : 0;
        return Math.Max(0, (link.DailyLimitMinutes + extra) * 60 - usedSeconds) / 60;
    }
}
