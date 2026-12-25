using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace GuardianGate.Service;

// One at a time across processes: the service (SYSTEM) and the settings window (an administrator) both change
// files in the protected folder. A named mutex that only SYSTEM and administrators may open.
public static class CrossProcessLock
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public static T Run<T>(string name, Func<T> work)
    {
        using var mutex = Open(name);
        bool owned;
        try { owned = mutex.WaitOne(Wait); }
        catch (AbandonedMutexException) { owned = true; } // the other process ended while holding it; the files are still whole (AtomicFile)
        if (!owned) throw new TimeoutException("GuardianGate lock " + name + " is busy");
        try { return work(); }
        finally { mutex.ReleaseMutex(); }
    }

    public static void Run(string name, Action work) => Run(name, () => { work(); return 0; });

    private static Mutex Open(string name)
    {
        // A trial or test folder (GUARDIANGATE_DATA) gets its own lock in this session with normal rights,
        // like ProtectedFolder.Ensure keeps normal permissions there.
        var custom = Environment.GetEnvironmentVariable("GUARDIANGATE_DATA");
        if (custom != null)
        {
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(custom).ToLowerInvariant())))[..16];
            return new Mutex(false, $@"Local\GuardianGate.{name}.{hash}");
        }
        var security = new MutexSecurity();
        foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
            security.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(sid, null), MutexRights.FullControl, AccessControlType.Allow));
        return MutexAcl.Create(false, $@"Global\GuardianGate.{name}", out _, security);
    }
}
