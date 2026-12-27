using System.Collections.Concurrent;
using System.Diagnostics;

namespace GuardianGate.Service;

// One at a time across processes: the service (SYSTEM) and the settings window (an administrator) both change
// files in the protected folder. The lock is a file in that folder (locks\<name>.lock) opened for this process alone.
// The child's programs cannot open a file there, so none of them can take the lock first and hold it, which a named
// object in the session allowed. A process that ends lets go of its file by itself.
public static class CrossProcessLock
{
    internal static TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Retry = TimeSpan.FromMilliseconds(15);
    // Threads of one program wait in turn here first, so they do not all try the file every 15 ms.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> InProcess = new(StringComparer.OrdinalIgnoreCase);
    // The locks this thread holds: a nested Run of the same name goes straight in.
    [ThreadStatic] private static HashSet<string>? _held;

    public static T Run<T>(string name, Func<T> work)
    {
        var held = _held ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var path = LockPath(name);
        if (held.Contains(path)) return work();
        var since = Stopwatch.StartNew();
        var gate = InProcess.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
        if (!gate.Wait(Wait)) throw Busy(name);
        try
        {
            using var file = Open(path, name, since);
            held.Add(path);
            try { return work(); }
            finally { held.Remove(path); }
        }
        finally { gate.Release(); }
    }

    public static void Run(string name, Action work) => Run(name, () => { work(); return 0; });

    private static string LockPath(string name) => Path.Combine(ProtectedFolder.Dir, "locks", name + ".lock");

    private static FileStream Open(string path, string name, Stopwatch since)
    {
        if (!Directory.Exists(ProtectedFolder.Dir)) ProtectedFolder.Ensure();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); // inherits the protected folder's rights
        while (true)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException)
            {
                if (since.Elapsed >= Wait) throw Busy(name);
                Thread.Sleep(Retry); // the other program has it
            }
        }
    }

    private static TimeoutException Busy(string name) => new("GuardianGate lock " + name + " is busy");
}
