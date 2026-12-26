using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuardianGate.Service;

// The rules for one day: how many minutes, and the bedtime window.
// A bedtime window that crosses midnight (21:00-07:00) belongs to the evening it starts on.
public record DayRule(int LimitMinutes, bool BedtimeOn = true, TimeOnly? BedtimeStart = null, TimeOnly? BedtimeEnd = null)
{
    public TimeOnly Start => BedtimeStart ?? RuleEngine.DefaultBedStart;
    public TimeOnly End => BedtimeEnd ?? RuleEngine.DefaultBedEnd;
    public bool CrossesMidnight => Start > End;
    // Fields written by a newer version are kept as they are (like ChildLink.Extra).
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; }
}

// Replaces the normal day for every date from From to To (both included), for example holidays or an exam day.
public record DayException(DateOnly From, DateOnly To, DayRule Rule, string? Note = null)
{
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; }
}

// Parsing for the gg commands and the phone protocol. English and German day names are accepted.
public static class ScheduleText
{
    public const int MaxExceptions = 60;
    public const int MaxExceptionDays = 366;

    // A bedtime from 21:00 to 21:00 would never apply; it is refused wherever a rule is entered.
    public static bool EqualBedtime(DayRule r) => r.BedtimeOn && r.Start == r.End;

    private static readonly Dictionary<string, DayOfWeek[]> DayNames = BuildDayNames();

    private static Dictionary<string, DayOfWeek[]> BuildDayNames()
    {
        var d = new Dictionary<string, DayOfWeek[]>(StringComparer.OrdinalIgnoreCase);
        void Add(DayOfWeek day, params string[] names) { foreach (var n in names) d[n] = new[] { day }; }
        Add(DayOfWeek.Monday, "mon", "monday", "mo", "montag");
        Add(DayOfWeek.Tuesday, "tue", "tuesday", "di", "dienstag");
        Add(DayOfWeek.Wednesday, "wed", "wednesday", "mi", "mittwoch");
        Add(DayOfWeek.Thursday, "thu", "thursday", "do", "donnerstag");
        Add(DayOfWeek.Friday, "fri", "friday", "fr", "freitag");
        Add(DayOfWeek.Saturday, "sat", "saturday", "sa", "samstag");
        Add(DayOfWeek.Sunday, "sun", "sunday", "so", "sonntag");
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        var weekend = new[] { DayOfWeek.Saturday, DayOfWeek.Sunday };
        foreach (var n in new[] { "weekdays", "werktags" }) d[n] = weekdays;
        foreach (var n in new[] { "weekend", "wochenende" }) d[n] = weekend;
        foreach (var n in new[] { "all", "alle", "every", "jeden" }) d[n] = weekdays.Concat(weekend).ToArray();
        return d;
    }

    public static readonly DayOfWeek[] WeekOrder =
        { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };

    // "fri", "mon-thu", "sat,sun", "weekend", "mo-fr". Returns null if any part is unknown.
    public static List<DayOfWeek>? ParseDays(string text)
    {
        var result = new List<DayOfWeek>();
        foreach (var raw in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var range = raw.Split('-', StringSplitOptions.TrimEntries);
            if (range.Length == 1)
            {
                if (!DayNames.TryGetValue(range[0], out var days)) return null;
                result.AddRange(days);
            }
            else if (range.Length == 2 && DayNames.TryGetValue(range[0], out var a) && DayNames.TryGetValue(range[1], out var b) && a.Length == 1 && b.Length == 1)
            {
                var i = Array.IndexOf(WeekOrder, a[0]);
                var j = Array.IndexOf(WeekOrder, b[0]);
                for (var k = i; ; k = (k + 1) % 7) { result.Add(WeekOrder[k]); if (k == j) break; } // fri-mon wraps over the weekend
            }
            else return null;
        }
        return result.Count == 0 ? null : result.Distinct().OrderBy(x => Array.IndexOf(WeekOrder, x)).ToList();
    }

    public static DayOfWeek? ParseDay(string text) => ParseDays(text) is { Count: 1 } one ? one[0] : null;

    // 2026-12-24 or 24.12.2026
    public static DateOnly? ParseDate(string text) =>
        DateOnly.TryParseExact(text.Trim(), new[] { "yyyy-MM-dd", "d.M.yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    // "21:00-07:00" gives on with that window, "off" gives off. Returns false when the text is not usable.
    public static bool TryParseBedtime(string text, out bool on, out TimeOnly? start, out TimeOnly? end)
    {
        on = false; start = null; end = null;
        if (text.Trim().Equals("off", StringComparison.OrdinalIgnoreCase) || text.Trim().Equals("aus", StringComparison.OrdinalIgnoreCase)) return true;
        var parts = text.Split('-', StringSplitOptions.TrimEntries);
        if (parts.Length != 2) return false;
        if (!TimeOnly.TryParseExact(parts[0], new[] { "H:mm", "HH:mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var s)) return false;
        if (!TimeOnly.TryParseExact(parts[1], new[] { "H:mm", "HH:mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var e)) return false;
        on = true; start = s; end = e;
        return true;
    }

    public static string Describe(DayRule r) =>
        $"{FormatMinutes(r.LimitMinutes)}, " + (r.BedtimeOn ? $"bedtime {r.Start:HH\\:mm}-{r.End:HH\\:mm}" : "no bedtime");

    public static string FormatMinutes(int minutes) =>
        minutes >= 24 * 60 ? "no limit" : minutes == 0 ? "no time" : minutes % 60 == 0 ? $"{minutes / 60} h" : minutes >= 60 ? $"{minutes / 60} h {minutes % 60} min" : $"{minutes} min";

    // Keeps the list small: past exceptions are dropped, newest added last wins when they overlap.
    public static List<DayException> Tidy(IEnumerable<DayException> list, DateOnly today) =>
        list.Where(e => e.To >= today.AddDays(-1)).TakeLast(MaxExceptions).ToList();
}
