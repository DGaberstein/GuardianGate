using System.Runtime.InteropServices;
using System.Security.Principal;

namespace GuardianGate.Agent;

public record UserSession(int Id, string User, string Domain, string Sid, bool Active);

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
                if (sid != null) result.Add(new UserSession(s.SessionId, user, domain, sid, s.State == WTSActiveState));
            }
        }
        finally { WTSFreeMemory(info); }
        return result;
    }

    public static bool Disconnect(int sessionId) => WTSDisconnectSession(IntPtr.Zero, sessionId, false);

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
