namespace GuardianGate.Service;

public enum Verdict { Allowed, OutOfTime, Bedtime, Locked }

// Pure decision logic with no Windows calls, so it can be unit tested.
public static class RuleEngine
{
    public static readonly TimeOnly DefaultBedStart = new(21, 0);
    public static readonly TimeOnly DefaultBedEnd = new(7, 0);

    public enum RuleSource { Default, Week, Exception }

    // Which rules apply on a date: an exception for that date, else that weekday's plan, else the everyday rules.
    // When exceptions overlap, the one added last wins.
    public static DayRule RuleFor(ChildLink link, DateOnly date) => RuleFor(link, date, out _, out _);

    public static DayRule RuleFor(ChildLink link, DateOnly date, out RuleSource source, out string? note)
    {
        note = null;
        var ex = link.Exceptions?.LastOrDefault(e => e.From <= date && date <= e.To);
        if (ex != null) { source = RuleSource.Exception; note = ex.Note; return ex.Rule; }
        if (link.Week != null && link.Week.TryGetValue(date.DayOfWeek, out var day)) { source = RuleSource.Week; return day; }
        source = RuleSource.Default;
        return new DayRule(link.DailyLimitMinutes, link.BedtimeOn, link.BedtimeStart, link.BedtimeEnd);
    }

    public static Verdict Evaluate(ChildLink link, int usedSeconds, DateTime now)
    {
        if (link.Locked) return Verdict.Locked;
        if (InBedtime(link, now)) return Verdict.Bedtime;
        if (usedSeconds >= LimitSeconds(link, DateOnly.FromDateTime(now))) return Verdict.OutOfTime;
        return Verdict.Allowed;
    }

    public static int LimitMinutes(ChildLink link, DateOnly day)
    {
        var extra = link.ExtraDate == day ? link.ExtraMinutes : 0;
        return Math.Min(RuleFor(link, day).LimitMinutes + extra, 24 * 60);
    }

    private static int LimitSeconds(ChildLink link, DateOnly day) => LimitMinutes(link, day) * 60;

    // Extra time a child can get on one day, from the phone, the child's screen and answered requests together.
    public const int DefaultExtraCapMinutes = 180;
    public static int ExtraCap(ChildLink link) => Math.Clamp(link.ExtraCapMinutes ?? DefaultExtraCapMinutes, 0, 24 * 60);
    public static int ExtraToday(ChildLink link, DateOnly today) => link.ExtraDate == today ? link.ExtraMinutes : 0;

    // Adds (or with negative minutes takes back) extra time for today, never above the day's cap and never below 0.
    // added: the minutes that really changed (0 when the cap was already reached).
    public static ChildLink AddExtra(ChildLink link, DateOnly today, int minutes, out int added)
    {
        var current = ExtraToday(link, today);
        var next = minutes >= 0
            ? Math.Max(current, Math.Min(current + minutes, ExtraCap(link)))
            : Math.Max(0, current + minutes);
        added = next - current;
        return link with { ExtraMinutes = next, ExtraDate = today };
    }

    // The evening part of a night belongs to the day it starts on, the morning part to the day before.
    // So on Saturday at 01:00 Friday's bedtime decides, and "no bedtime tonight" covers the whole night.
    public static bool InBedtime(ChildLink link, DateTime now) => NightNow(link, now) != null;

    // The date the current bedtime night started on, or null when it is not bedtime.
    public static DateOnly? NightNow(ChildLink link, DateTime now)
    {
        var day = DateOnly.FromDateTime(now);
        var t = TimeOnly.FromDateTime(now);

        var today = RuleFor(link, day);
        if (today.BedtimeOn && link.BedtimeSkipDate != day)
        {
            if (today.CrossesMidnight ? t >= today.Start : t >= today.Start && t < today.End) return day;
        }
        var yesterday = day.AddDays(-1);
        var before = RuleFor(link, yesterday);
        if (before.BedtimeOn && before.CrossesMidnight && t < before.End && link.BedtimeSkipDate != yesterday) return yesterday;
        return null;
    }

    // "No bedtime tonight": during bedtime it means the night that is running, otherwise the coming evening.
    public static DateOnly TonightDate(ChildLink link, DateTime now)
    {
        var running = NightNow(link with { BedtimeSkipDate = null }, now);
        return running ?? DateOnly.FromDateTime(now);
    }

    // Time counts only while the session is on screen and not behind the lock screen.
    public static bool CountsAsUse(UserSession s) => s.Active && !s.Locked;

    // The window may cross midnight, for example 21:00 to 07:00.
    public static bool InWindow(TimeOnly start, TimeOnly end, TimeOnly t) =>
        start <= end ? t >= start && t < end : t >= start || t < end;

    // Minutes until the PC is blocked: whichever comes first, the daily limit or today's bedtime.
    public static int MinutesLeft(ChildLink link, int usedSeconds, DateTime now)
    {
        if (link.Locked || InBedtime(link, now)) return 0;
        var byLimit = Math.Max(0, LimitSeconds(link, DateOnly.FromDateTime(now)) - usedSeconds) / 60;
        var toBed = MinutesUntilBedtime(link, now);
        return toBed is int m ? Math.Min(byLimit, m) : byLimit;
    }

    // The same in seconds, for the child window's notes (Warnings): 1 minute and 30 seconds before the end.
    public static int SecondsLeft(ChildLink link, int usedSeconds, DateTime now)
    {
        if (link.Locked || InBedtime(link, now)) return 0;
        var byLimit = Math.Max(0, LimitSeconds(link, DateOnly.FromDateTime(now)) - usedSeconds);
        var day = DateOnly.FromDateTime(now);
        var rule = RuleFor(link, day);
        var t = TimeOnly.FromDateTime(now);
        if (!rule.BedtimeOn || link.BedtimeSkipDate == day || rule.Start <= t) return byLimit;
        return Math.Min(byLimit, (int)(rule.Start - t).TotalSeconds);
    }

    // Minutes until today's bedtime starts, or null when there is none later today.
    public static int? MinutesUntilBedtime(ChildLink link, DateTime now)
    {
        var day = DateOnly.FromDateTime(now);
        var rule = RuleFor(link, day);
        if (!rule.BedtimeOn || link.BedtimeSkipDate == day) return null;
        var t = TimeOnly.FromDateTime(now);
        if (rule.Start <= t) return null;
        return (int)(rule.Start - t).TotalMinutes;
    }
}
