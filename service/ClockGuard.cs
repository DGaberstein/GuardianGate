namespace GuardianGate.Service;

// A clock set back (in the BIOS/UEFI, or by an administrator) must not start a new day with fresh time.
// The service keeps the last known local time (clock.json) and moves it on with the real time that passes.
// When the clock is more than 10 minutes behind it, the day of the last known time is used.
// Compared in UTC, so the hour that repeats when summer time ends is not taken for a clock set back.
// now: local time; lastKnown: as returned by Next (UTC).
public static class ClockGuard
{
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(10); // Windows time sync moves less than this

    public static bool WentBack(DateTime now, DateTime? lastKnown) =>
        lastKnown != null && now.ToUniversalTime() < lastKnown.Value.ToUniversalTime() - Tolerance;

    public static DateOnly Day(DateTime now, DateTime? lastKnown) =>
        DateOnly.FromDateTime(WentBack(now, lastKnown) ? lastKnown!.Value.ToLocalTime() : now);

    // The new last known time (UTC): the clock, or the old one plus the seconds that really passed, whichever is later.
    public static DateTime Next(DateTime now, DateTime? lastKnown, int elapsedSeconds)
    {
        var clock = now.ToUniversalTime();
        if (lastKnown == null) return clock;
        var moved = lastKnown.Value.ToUniversalTime().AddSeconds(Math.Max(0, elapsedSeconds));
        return clock > moved ? clock : moved;
    }
}
