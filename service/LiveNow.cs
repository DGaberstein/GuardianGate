using System.Text.Json;

namespace GuardianGate.Service;

// What a child does at the PC right now, for the parent's Today page: signed in or not, at the PC or away (behind
// the lock screen or the sign-in screen), and the name of the app in front. The name only, the one the report
// keeps too: never a window title, a page or a picture of the screen. A parent can turn the app name off
// (FamilySettings.ShowAppNow), and the child's window says that parents see which apps are used.
public record LiveChild(bool SignedIn, bool AtPc, string? App);

// live.json in the protected folder: the same for the settings window, which is a program of its own.
public record LiveNote(DateTime At, Dictionary<string, LiveChild> Children);

// In the service's memory, filled by every pass of the rules (RulesWorker). The phones are answered from here.
public class LiveNow
{
    // The file is written when its content changed, and at least this often. So a file that is older says that
    // the service is not running, and the settings window shows nothing instead of something old.
    public static readonly TimeSpan WriteEvery = TimeSpan.FromSeconds(30);
    internal static string FilePath => Path.Combine(ProtectedFolder.Dir, "live.json");

    private readonly object _gate = new();
    private Dictionary<string, LiveChild> _children = new();
    private string? _written; // the children as the file has them
    private DateTime _writtenAt = DateTime.MinValue;

    public LiveChild? For(string sid) { lock (_gate) return _children.GetValueOrDefault(sid); }

    // Every linked child at once, so a child that is no longer linked goes. utcNow: the moment of this pass.
    public void Set(Dictionary<string, LiveChild> children, DateTime utcNow)
    {
        lock (_gate)
        {
            _children = children;
            var text = JsonSerializer.Serialize(children);
            if (text == _written && utcNow >= _writtenAt && utcNow - _writtenAt < WriteEvery) return;
            try
            {
                ProtectedFolder.Ensure();
                AtomicFile.Write(FilePath, JsonSerializer.Serialize(new LiveNote(utcNow, children)));
                _written = text;
                _writtenAt = utcNow;
            }
            // Whatever goes wrong with the file: the phones are still answered from memory, and the pass of the rules
            // that called this goes on. The next pass tries again.
            catch (Exception) { }
        }
    }
}

// For a program that is not the service (the settings window): the same, read from live.json.
public static class LiveFile
{
    // Older than this, the file says nothing about now.
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(90);
    private static readonly FreshFile<LiveNote> OnDisk = new(() => LiveNow.FilePath);

    public static LiveChild? For(string sid) => For(sid, DateTime.UtcNow);

    internal static LiveChild? For(string sid, DateTime utcNow) =>
        OnDisk.Read() is { Children: { } children } note && (utcNow - note.At.ToUniversalTime()).Duration() <= MaxAge
            ? children.GetValueOrDefault(sid)
            : null;
}
