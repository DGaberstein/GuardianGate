using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace GuardianGate.Service;

// Closes two ways around the rules that need no admin rights:
//  1. Safe Mode: Shift+Restart on the sign-in screen boots Safe Mode, where normal services do not start.
//     Listing the service under SafeBoot\Minimal and SafeBoot\Network makes Windows start it there too.
//  2. Time zone: by default every standard user may change the time zone, which moves the clock the
//     rules see (skips bedtime, starts a new day). Removing that right from the Users group stops it.
//     The change applies from the child's next sign-in.
// The service applies both on start and every 10 minutes, so they are restored if someone undoes them.
// Whether the Users group had the time-zone right before is noted once (hardening-before.json), so uninstalling
// gives it back only if it was there.
public static class SystemHardening
{
    private const string ServiceName = "GuardianGate";
    private static readonly string[] SafeBootModes = { "Minimal", "Network" };
    private const string TimeZoneRight = "SeTimeZonePrivilege";
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    public record Status(bool SafeModeProtected, bool UsersCanChangeTimeZone);

    public static Status Check() => new(SafeModeRegistered(), Lsa.HasRight(Users, TimeZoneRight));

    public record Before(bool UsersHadTimeZoneRight);
    private static string BeforePath => Path.Combine(ProtectedFolder.Dir, "hardening-before.json");
    private static bool? _beforeAtUndo; // read before the data folder may be removed

    // No note (an older version hardened this PC first): given back, as before.
    public static bool ShouldGiveBack(bool? usersHadRight) => usersHadRight != false;

    public static void Apply()
    {
        // The first time on this PC (nothing hardened yet): note what Users had.
        if (!File.Exists(BeforePath) && !SafeModeRegistered())
        {
            ProtectedFolder.Ensure();
            AtomicFile.Write(BeforePath, System.Text.Json.JsonSerializer.Serialize(new Before(Lsa.HasRight(Users, TimeZoneRight))));
        }
        foreach (var mode in SafeBootModes)
        {
            using var key = Registry.LocalMachine.CreateSubKey($@"SYSTEM\CurrentControlSet\Control\SafeBoot\{mode}\{ServiceName}");
            key.SetValue("", "Service");
        }
        Lsa.RemoveRight(Users, TimeZoneRight);
    }

    // Used by the uninstaller: gives Windows back its defaults.
    public static void Undo()
    {
        foreach (var mode in SafeBootModes)
            Registry.LocalMachine.DeleteSubKeyTree($@"SYSTEM\CurrentControlSet\Control\SafeBoot\{mode}\{ServiceName}", throwOnMissingSubKey: false);
        _beforeAtUndo ??= ReadBefore();
        if (ShouldGiveBack(_beforeAtUndo)) Lsa.AddRight(Users, TimeZoneRight);
    }

    private static bool? ReadBefore()
    {
        try { return AtomicFile.ReadJson<Before>(BeforePath)?.UsersHadTimeZoneRight; }
        catch (Exception) { return null; }
    }

    // For the leftover check: the right is missing although Users had it before.
    public static bool TimeZoneRightToGiveBack() => ShouldGiveBack(_beforeAtUndo ?? ReadBefore()) && !Lsa.HasRight(Users, TimeZoneRight);

    private static bool SafeModeRegistered() => SafeBootModes.All(mode =>
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\SafeBoot\{mode}\{ServiceName}");
        return key?.GetValue("") as string == "Service";
    });

    // Local Security Authority calls for account rights (the same list as secpol.msc, User Rights Assignment).
    private static class Lsa
    {
        private const int PolicyAllAccess = 0x00F0FFF;
        private const uint StatusObjectNameNotFound = 0xC0000034;

        [StructLayout(LayoutKind.Sequential)]
        private struct LSA_OBJECT_ATTRIBUTES
        {
            public int Length; public IntPtr RootDirectory; public IntPtr ObjectName;
            public uint Attributes; public IntPtr SecurityDescriptor; public IntPtr SecurityQualityOfService;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LSA_UNICODE_STRING { public ushort Length; public ushort MaximumLength; public IntPtr Buffer; }

        [DllImport("advapi32.dll")] private static extern uint LsaOpenPolicy(IntPtr systemName, ref LSA_OBJECT_ATTRIBUTES attributes, int access, out IntPtr policy);
        [DllImport("advapi32.dll")] private static extern uint LsaClose(IntPtr policy);
        [DllImport("advapi32.dll")] private static extern uint LsaFreeMemory(IntPtr buffer);
        [DllImport("advapi32.dll")] private static extern int LsaNtStatusToWinError(uint status);
        [DllImport("advapi32.dll")] private static extern uint LsaAddAccountRights(IntPtr policy, byte[] sid, LSA_UNICODE_STRING[] rights, int count);
        [DllImport("advapi32.dll")] private static extern uint LsaRemoveAccountRights(IntPtr policy, byte[] sid, [MarshalAs(UnmanagedType.U1)] bool allRights, LSA_UNICODE_STRING[] rights, int count);
        [DllImport("advapi32.dll")] private static extern uint LsaEnumerateAccountRights(IntPtr policy, byte[] sid, out IntPtr rights, out uint count);

        public static bool HasRight(SecurityIdentifier account, string right) => WithPolicy(policy =>
        {
            var status = LsaEnumerateAccountRights(policy, SidBytes(account), out var buffer, out var count);
            if (status == StatusObjectNameNotFound) return false; // the account holds no rights at all
            Check(status, "read account rights");
            try
            {
                var size = Marshal.SizeOf<LSA_UNICODE_STRING>();
                for (var i = 0; i < count; i++)
                {
                    var s = Marshal.PtrToStructure<LSA_UNICODE_STRING>(IntPtr.Add(buffer, i * size));
                    if (Marshal.PtrToStringUni(s.Buffer, s.Length / 2) == right) return true;
                }
                return false;
            }
            finally { LsaFreeMemory(buffer); }
        });

        public static void AddRight(SecurityIdentifier account, string right) =>
            WithRight(right, (policy, rights) => Check(LsaAddAccountRights(policy, SidBytes(account), rights, 1), "add account right"));

        public static void RemoveRight(SecurityIdentifier account, string right) => WithRight(right, (policy, rights) =>
        {
            var status = LsaRemoveAccountRights(policy, SidBytes(account), false, rights, 1);
            if (status != StatusObjectNameNotFound) Check(status, "remove account right");
        });

        private static void WithRight(string right, Action<IntPtr, LSA_UNICODE_STRING[]> action)
        {
            var buffer = Marshal.StringToHGlobalUni(right);
            try
            {
                var rights = new[] { new LSA_UNICODE_STRING { Buffer = buffer, Length = (ushort)(right.Length * 2), MaximumLength = (ushort)(right.Length * 2 + 2) } };
                WithPolicy(policy => { action(policy, rights); return 0; });
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static T WithPolicy<T>(Func<IntPtr, T> use)
        {
            var attributes = new LSA_OBJECT_ATTRIBUTES { Length = Marshal.SizeOf<LSA_OBJECT_ATTRIBUTES>() };
            Check(LsaOpenPolicy(IntPtr.Zero, ref attributes, PolicyAllAccess, out var policy), "open the security policy (run as administrator)");
            try { return use(policy); }
            finally { LsaClose(policy); }
        }

        private static byte[] SidBytes(SecurityIdentifier sid)
        {
            var bytes = new byte[sid.BinaryLength];
            sid.GetBinaryForm(bytes, 0);
            return bytes;
        }

        private static void Check(uint status, string what)
        {
            if (status != 0) throw new System.ComponentModel.Win32Exception(LsaNtStatusToWinError(status), $"Could not {what}");
        }
    }
}
