using System.Runtime.InteropServices;
using System.Security.Principal;

namespace GuardianGate.Service;

// Active: the session is on the screen. Locked: it is behind the lock screen (Win+L), so the time does not count.
public record UserSession(int Id, string User, string Domain, string Sid, bool Active, bool Locked = false);

// Windows Terminal Services calls. A service runs in session 0, so it cannot call LockWorkStation
// for the child's session. Disconnecting the session sends it to the sign-in screen instead.
public static class SessionApi
{
    private const int WTSUserName = 5;
    private const int WTSDomainName = 7;
    private const int WTSActiveState = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct WTS_SESSION_INFO
    {
        public int SessionId;
        public IntPtr WinStationName;
        public int State;
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSEnumerateSessions(IntPtr server, int reserved, int version, out IntPtr info, out int count);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSDisconnectSession(IntPtr server, int sessionId, bool wait);

    public static List<UserSession> List()
    {
        var result = new List<UserSession>();
        if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out var info, out var count)) return result;
        try
        {
            var size = Marshal.SizeOf<WTS_SESSION_INFO>();
            for (var i = 0; i < count; i++)
            {
                var s = Marshal.PtrToStructure<WTS_SESSION_INFO>(IntPtr.Add(info, i * size));
                var user = Query(s.SessionId, WTSUserName);
                if (string.IsNullOrEmpty(user)) continue; // session 0 and the sign-in screen have no user
                var domain = Query(s.SessionId, WTSDomainName);
                var sid = ToSid(domain, user);
                if (sid != null)
                    result.Add(new UserSession(s.SessionId, user, domain, sid, s.State == WTSActiveState, IsLocked(s.SessionId)));
            }
        }
        finally { WTSFreeMemory(info); }
        return result;
    }

    public static bool Disconnect(int sessionId) => WTSDisconnectSession(IntPtr.Zero, sessionId, false);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSLogoffSession(IntPtr server, int sessionId, bool wait);

    // Really signs the session out: its programs are closed (unsaved work in them is lost).
    public static bool Logoff(int sessionId) => WTSLogoffSession(IntPtr.Zero, sessionId, false);

    private const int WTSSessionInfoEx = 25;
    private const int WTS_SESSIONSTATE_LOCK = 0; // Windows 8 and later (Windows 7 had these two swapped)

    // WTSINFOEXW is { DWORD Level; union (8-byte aligned) { WTSINFOEX_LEVEL1_W } }, and LEVEL1 starts with
    // SessionId, SessionState, SessionFlags. So SessionId sits at offset 8 and SessionFlags at 16.
    // The SessionId check guards against reading the wrong layout; if it does not match, the session counts as unlocked.
    private static bool IsLocked(int sessionId)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, sessionId, WTSSessionInfoEx, out var buffer, out var bytes)) return false;
        try
        {
            if (bytes < 20 || Marshal.ReadInt32(buffer, 0) != 1 || Marshal.ReadInt32(buffer, 8) != sessionId) return false;
            return Marshal.ReadInt32(buffer, 16) == WTS_SESSIONSTATE_LOCK;
        }
        finally { WTSFreeMemory(buffer); }
    }

    private static string Query(int sessionId, int infoClass)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, sessionId, infoClass, out var buffer, out _)) return "";
        try { return Marshal.PtrToStringUni(buffer) ?? ""; }
        finally { WTSFreeMemory(buffer); }
    }

    private static string? ToSid(string domain, string user)
    {
        try { return new NTAccount(domain, user).Translate(typeof(SecurityIdentifier)).Value; }
        catch (IdentityNotMappedException) { return null; }
    }
}
