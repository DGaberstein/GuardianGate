using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace GuardianGate.Service;

public enum FolderVerdict { Missing, Ours, NotOurs }
public enum DataStep { None, SetAside, TakeBack }

// Written when the data folder had to be taken back from another owner. The service tells the parent for a week,
// because whoever owned the folder could have changed the paired phones or the parent PIN. No account name is kept.
// PhonesUnpaired: every phone pairing was ended (PhoneKeys.UnpairAll), because the other account could have put a
// phone of its own in phonekeys.json. Until it is true, the next setup and the service try again.
public record FolderNote(DateTime AtUtc, string How, bool BundleCleared, bool PhonesUnpaired = false)
{
    public static readonly TimeSpan TellFor = TimeSpan.FromDays(7);
    public static string FilePath => Path.Combine(ProtectedFolder.Dir, "folder-note.json");

    public static FolderNote? Read() => AtomicFile.ReadJson<FolderNote>(FilePath);
    public static void Write(FolderNote note) => AtomicFile.Write(FilePath, JsonSerializer.Serialize(note));
    public bool Fresh(DateTime nowUtc) => nowUtc - AtUtc < TellFor;

    // After the folder was taken back: the note first, so a failed unpairing is tried again, then the phones.
    public static FolderNote TakenBack(bool bundleCleared)
    {
        var note = new FolderNote(DateTime.UtcNow, "taken-back", bundleCleared);
        Write(note);
        return UnpairPhones(note);
    }

    public static FolderNote UnpairPhones(FolderNote note)
    {
        try { PhoneKeys.UnpairAll(DateTime.Now); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return note; } // still open somewhere: tried again
        var done = note with { PhonesUnpaired = true };
        Write(done);
        return done;
    }

    // A taken-back note whose phones are not unpaired yet: unpaired now.
    public static void UnpairIfStillDue()
    {
        if (Read() is { How: "taken-back", PhonesUnpaired: false } note) UnpairPhones(note);
    }

    // The settings window warns for a week after the phones were unpaired, until a phone is paired again.
    public static bool PhonesNeedPairing(DateTime nowUtc) =>
        Read() is { How: "taken-back", PhonesUnpaired: true } note && note.Fresh(nowUtc) && PhoneKeys.Load().Bound.Count == 0;
}

// Who owns the data folder and what rights it has. Only SYSTEM and the Administrators group may own it: an elevated
// setup and the service always make it so. A standard account could make C:\ProgramData\GuardianGate before the
// first install (every user may make folders in ProgramData) and, as its owner, change its rights at any time.
public static class FolderRights
{
    private static readonly SecurityIdentifier SystemSid = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private const InheritanceFlags Both = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    public static bool Trusted(SecurityIdentifier? owner) => owner != null && (owner == SystemSid || owner == Admins);

    // Owner Administrators, nothing inherited, and full control for SYSTEM and Administrators only.
    public static DirectorySecurity Wanted()
    {
        var s = new DirectorySecurity();
        s.SetOwner(Admins);
        s.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { SystemSid, Admins })
            s.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, Both, PropagationFlags.None, AccessControlType.Allow));
        return s;
    }

    public static bool IsAsWanted(DirectorySecurity security)
    {
        if (!Trusted(security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier)) return false;
        if (!security.AreAccessRulesProtected) return false;
        var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
        if (rules.Count != 2 || rules.Any(r => r.IsInherited)) return false;
        bool Full(SecurityIdentifier sid) => rules.Any(r => (SecurityIdentifier)r.IdentityReference == sid
            && r.AccessControlType == AccessControlType.Allow && r.FileSystemRights.HasFlag(FileSystemRights.FullControl)
            && r.InheritanceFlags == Both && r.PropagationFlags == PropagationFlags.None);
        return Full(SystemSid) && Full(Admins);
    }

    // The owner as Windows has it on disk. A folder whose owner cannot even be read is not ours.
    public static FolderVerdict Judge(string dir)
    {
        if (!Directory.Exists(dir) && !File.Exists(dir)) return FolderVerdict.Missing;
        try
        {
            var owner = new DirectoryInfo(dir).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            return Trusted(owner) ? FolderVerdict.Ours : FolderVerdict.NotOurs;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PrivilegeNotHeldException) { return FolderVerdict.NotOurs; }
    }

    // Before the first install nothing in the folder was written by GuardianGate: it is moved aside, kept and never
    // read. Once GuardianGate is installed the parent's settings, phone keys and used time are in it: it is taken back.
    public static DataStep DataFolderStep(bool wasInstalled, FolderVerdict v) =>
        v != FolderVerdict.NotOurs ? DataStep.None : wasInstalled ? DataStep.TakeBack : DataStep.SetAside;

    // Renames the folder to <dir>.not-ours-<yyyyMMdd-HHmmss> (then -2, -3 ... when taken) and returns the new path.
    public static string SetAside(string dir, DateTime now)
    {
        var from = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
        var name = from + ".not-ours-" + now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var to = name;
        for (var n = 2; Directory.Exists(to) || File.Exists(to); n++) to = name + "-" + n;
        Directory.Move(from, to);
        return to;
    }

    // Makes the folder ours in place and keeps every file of the parent's. Owner and rights of the folder first, then
    // each entry in it gets the same owner and only the rights it inherits. Links in it are removed without following
    // them, so nothing outside the folder is changed. In bundle (files the service unpacks again) whatever can be
    // deleted is deleted. Needs administrator rights.
    public static void TakeBack(string dir)
    {
        using var privileges = new Privileges("SeTakeOwnershipPrivilege", "SeRestorePrivilege");
        var info = new DirectoryInfo(dir);
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            Directory.Delete(dir); // a link where the folder should be: removed, a real folder is made instead
            FileSystemAclExtensions.Create(info, Wanted());
            return;
        }
        var owner = new DirectorySecurity();
        owner.SetOwner(Admins);
        info.SetAccessControl(owner);   // the owner first: it may change the rights then
        info.SetAccessControl(Wanted());
        Walk(info);
        var bundle = SetupActions.BundleDir(dir);
        if (Directory.Exists(bundle)) ClearInside(new DirectoryInfo(bundle));
    }

    private static void Walk(DirectoryInfo dir)
    {
        foreach (var entry in dir.EnumerateFileSystemInfos())
        {
            try
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    if (entry is DirectoryInfo link) link.Delete(); else entry.Delete(); // the link only, never what it points at
                    continue;
                }
                if (entry is DirectoryInfo sub)
                {
                    sub.SetAccessControl(Inheriting(new DirectorySecurity()));
                    Walk(sub);
                }
                else ((FileInfo)entry).SetAccessControl(Inheriting(new FileSecurity()));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // in use: the next Ensure tries again
        }
    }

    // Owner Administrators, no rights of its own, the folder's rights inherited.
    private static T Inheriting<T>(T s) where T : FileSystemSecurity
    {
        s.SetOwner(Admins);
        s.SetAccessRuleProtection(false, false);
        return s;
    }

    private static void ClearInside(DirectoryInfo dir)
    {
        foreach (var entry in dir.EnumerateFileSystemInfos())
        {
            try
            {
                if (entry is DirectoryInfo sub && !sub.Attributes.HasFlag(FileAttributes.ReparsePoint)) sub.Delete(recursive: true);
                else entry.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // a running program has it open
        }
    }

    // Turns privileges on for this process while it lives and back to what they were afterwards.
    private sealed class Privileges : IDisposable
    {
        private readonly IntPtr _token;
        private readonly List<(Luid Id, uint Before)> _changed = new();

        public Privileges(params string[] names)
        {
            if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out _token)) throw new Win32Exception();
            foreach (var name in names)
            {
                if (!LookupPrivilegeValue(null, name, out var id)) continue;
                var want = new TokenPrivileges { Count = 1, Id = id, Attributes = PrivilegeEnabled };
                if (AdjustTokenPrivileges(_token, false, ref want, (uint)Marshal.SizeOf<TokenPrivileges>(), out var before, out _)
                    && Marshal.GetLastWin32Error() == 0)
                    _changed.Add((id, before.Count == 1 ? before.Attributes : PrivilegeEnabled));
                // ERROR_NOT_ALL_ASSIGNED: this account does not have it; the call below fails with access denied then.
            }
        }

        public void Dispose()
        {
            foreach (var (id, before) in _changed)
            {
                var back = new TokenPrivileges { Count = 1, Id = id, Attributes = before };
                AdjustTokenPrivileges(_token, false, ref back, (uint)Marshal.SizeOf<TokenPrivileges>(), out _, out _);
            }
            CloseHandle(_token);
        }

        private const uint TokenAdjustPrivileges = 0x0020, TokenQuery = 0x0008, PrivilegeEnabled = 0x00000002;

        [StructLayout(LayoutKind.Sequential)] private struct Luid { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] private struct TokenPrivileges { public uint Count; public Luid Id; public uint Attributes; }

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValue(string? system, string name, out Luid id);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivileges state, uint length, out TokenPrivileges before, out uint returned);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
