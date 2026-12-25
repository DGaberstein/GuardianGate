using System.Drawing;

namespace GuardianGate.Service;

// One window of the "time is up" notice, as Windows sees it right now.
public record NoticeWindowState(bool Visible, bool Minimized, bool CoversScreen, bool OnCurrentDesktop);

// Is the notice really in front of everything? The child window answers the service with this. No Windows calls
// here: BlockScreen gathers the facts, these rules decide.
public static class NoticeCheck
{
    // Every notice window must be shown, not minimised, still cover the screen it was made for and be on the
    // virtual desktop in use. Then the window with the keyboard must be ours, or a normal one lying underneath.
    // Another always-on-top window (a full-screen game, the Start menu) is in front of the notice.
    public static bool InFront(IReadOnlyList<NoticeWindowState> windows, bool foregroundIsOurs, bool foregroundTopmost)
    {
        if (windows.Count == 0) return false;
        if (windows.Any(w => !w.Visible || w.Minimized || !w.CoversScreen || !w.OnCurrentDesktop)) return false;
        return foregroundIsOurs || !foregroundTopmost;
    }

    public static bool Covers(Rectangle window, Rectangle screen) => window.Contains(screen);

    // True when the screens are not the ones the notice was made for (a screen added or removed, Win+P, a new resolution).
    public static bool ScreensChanged(IReadOnlyList<Rectangle> builtFor, IReadOnlyList<Rectangle> now)
    {
        if (builtFor.Count != now.Count) return true;
        static string Key(Rectangle r) => $"{r.X},{r.Y},{r.Width},{r.Height}";
        return !builtFor.Select(Key).OrderBy(k => k, StringComparer.Ordinal)
            .SequenceEqual(now.Select(Key).OrderBy(k => k, StringComparer.Ordinal));
    }
}
