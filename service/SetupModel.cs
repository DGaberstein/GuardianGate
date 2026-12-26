namespace GuardianGate.Service;

// Starting rules for the setup and settings screens. Every value can be changed afterwards.
public static class Presets
{
    public record Preset(string Id, string English, string German, int SchoolDayMinutes, int FreeDayMinutes,
        TimeOnly SchoolNightStart, TimeOnly SchoolNightEnd, TimeOnly FreeNightStart, TimeOnly FreeNightEnd);

    public static readonly Preset[] All =
    {
        new("young", "Age 6 to 9", "6 bis 9 Jahre", 90, 150, new(19, 30), new(7, 0), new(20, 0), new(8, 0)),
        new("mid", "Age 10 to 13", "10 bis 13 Jahre", 120, 180, new(20, 30), new(7, 0), new(21, 30), new(8, 0)),
        new("teen", "Age 14 to 17", "14 bis 17 Jahre", 180, 270, new(22, 0), new(6, 30), new(23, 0), new(8, 0)),
    };

    // Monday to Sunday. Friday has a school day's time but a free night (no school next morning);
    // Sunday has a free day's time but a school night.
    public static DayRule[] Week(Preset p)
    {
        DayRule Rule(int minutes, bool freeNight) => new(minutes, true,
            freeNight ? p.FreeNightStart : p.SchoolNightStart, freeNight ? p.FreeNightEnd : p.SchoolNightEnd);
        return new[]
        {
            Rule(p.SchoolDayMinutes, false), Rule(p.SchoolDayMinutes, false), Rule(p.SchoolDayMinutes, false), Rule(p.SchoolDayMinutes, false),
            Rule(p.SchoolDayMinutes, true), Rule(p.FreeDayMinutes, true), Rule(p.FreeDayMinutes, false),
        };
    }
}

// The weekly grid on screen (Monday to Sunday) and how it is stored on a child link.
public static class WeekModel
{
    // Choices for "time a day": 0 to 12 hours in 15-minute steps, and "no limit".
    public static readonly int[] MinuteChoices = Enumerable.Range(0, 49).Select(i => i * 15).Append(24 * 60).ToArray();

    public static string Format(int minutes, bool german) => minutes switch
    {
        >= 24 * 60 => german ? "Unbegrenzt" : "No limit",
        0 => german ? "0:00 (kein PC)" : "0:00 (no PC)",
        _ => $"{minutes / 60}:{minutes % 60:00} h",
    };

    public static int Nearest(int minutes) => MinuteChoices.OrderBy(c => Math.Abs(c - minutes)).First();

    // The choices with a stored value between the steps added (100 stays 100 instead of turning into 105).
    public static int[] ChoicesWith(int stored) =>
        stored is >= 0 and < 24 * 60 && !MinuteChoices.Contains(stored) ? MinuteChoices.Append(stored).Order().ToArray() : MinuteChoices;

    public static DayRule[] FromLink(ChildLink l)
    {
        var everyday = Normal(new DayRule(l.DailyLimitMinutes, l.BedtimeOn, l.BedtimeStart, l.BedtimeEnd));
        return ScheduleText.WeekOrder.Select(d => l.Week != null && l.Week.TryGetValue(d, out var r) ? Normal(r) : everyday).ToArray();
    }

    // Seven equal days are stored as everyday rules (simple, and what older versions understand).
    // Otherwise every day is stored, and Monday is kept as the everyday rule for older phone apps.
    public static ChildLink ToLink(ChildLink l, DayRule[] days)
    {
        if (days.Length != 7) throw new ArgumentException("need 7 days", nameof(days));
        var normal = days.Select(Normal).ToArray();
        var monday = normal[0];
        l = l with { DailyLimitMinutes = monday.LimitMinutes, BedtimeOn = monday.BedtimeOn, BedtimeStart = monday.Start, BedtimeEnd = monday.End };
        if (normal.All(d => d == monday)) return l with { Week = null };
        return l with { Week = ScheduleText.WeekOrder.Select((d, i) => (d, normal[i])).ToDictionary(x => x.d, x => x.Item2) };
    }

    // Spells out the default bedtime, so equal days compare equal however they were written.
    private static DayRule Normal(DayRule r) => r with { BedtimeStart = r.Start, BedtimeEnd = r.End };
}

// The order setup works in. Protection is installed and running before any account is changed, so a failed
// install never leaves an administrator made standard with no service there to apply the rules.
public static class SetupOrder
{
    public const string Install = "install";            // copy the program, set up and start the service
    public const string SaveRules = "save-rules";       // the children and their rules
    public const string MakeStandard = "make-standard"; // the administrator accounts the parent picked

    public static string[] Steps(bool update) => update ? new[] { Install } : new[] { Install, SaveRules, MakeStandard };
}
