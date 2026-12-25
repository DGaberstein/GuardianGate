namespace GuardianGate.Service;

// When the child's window shows a "time left" note: 10 and 5 minutes, 1 minute and 30 seconds before the end.
// Only the lowest step that applies is shown, so a child who signs in with 3 minutes left gets one note, not
// three at once. When the time left grows past the last note (a parent gave more time), the notes start again
// from there, without a note at that moment.
public static class Warnings
{
    public static readonly int[] Steps = { 600, 300, 60, 30 };

    // Show: the step to note now (null: none). Last: the step to remember for the next call.
    public record Result(int? Show, int? Last);

    public static Result Next(int secondsLeft, int? lastStep)
    {
        if (secondsLeft <= 0) return new(null, lastStep);
        if (lastStep is int last && secondsLeft > last)
        {
            // More time: remember the lowest step still above the time left, as if its note had been shown.
            var above = Steps.Where(s => s >= secondsLeft).ToList();
            return new(null, above.Count == 0 ? null : above.Min());
        }
        var applies = Steps.Where(s => secondsLeft <= s && (lastStep == null || s < lastStep)).ToList();
        if (applies.Count == 0) return new(null, lastStep);
        var step = applies.Min();
        return new(step, step);
    }
}
