using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

// Checks a password with Windows itself (a network logon, which needs no special rights and starts no session).
public class WindowsPasswordCheck : IPasswordCheck
{
    private const int LogonNetwork = 3;
    private const int ProviderDefault = 0;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LogonUser(string user, string? domain, string password, int type, int provider, out IntPtr token);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    public string? Check(string user, string password)
    {
        // "Name" is a local account; "PC\Name", "MicrosoftAccount\mail@example.com" and "mail@example.com" are passed as they are.
        var domain = user.Contains('\\') || user.Contains('@') ? null : ".";
        if (!LogonUser(user, domain, password, LogonNetwork, ProviderDefault, out var token)) return null;
        try { using var id = new WindowsIdentity(token); return id.User?.Value; }
        finally { CloseHandle(token); }
    }
}

// Pipe helpers shared by the service (server) and the child window (client).
public static class ChildPipe
{
    public const string Name = "GuardianGate.Child";
    public const int MaxLine = 16 * 1024;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(SafeHandle pipe, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(SafeHandle pipe, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);

    public static int? ClientSession(NamedPipeServerStream pipe) =>
        GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var pid) && ProcessIdToSessionId(pid, out var s) ? (int)s : null;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private const uint ProcessQueryLimitedInformation = 0x1000;

    // The full path of the program on the other end of the pipe, or null when Windows does not tell.
    public static string? ClientProgram(NamedPipeServerStream pipe)
    {
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var pid)) return null;
        var process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero) return null;
        try
        {
            var name = new StringBuilder(1024);
            var size = name.Capacity;
            return QueryFullProcessImageName(process, 0, name, ref size) ? name.ToString(0, size) : null;
        }
        finally { CloseHandle(process); }
    }

    // Services run in session 0, which no signed-in user can start programs in. A pipe served from any
    // other session is someone pretending to be GuardianGate, so the child window will not talk to it
    // (it would otherwise be a way to catch a parent's password).
    public static bool ServerIsService(NamedPipeClientStream pipe) =>
        GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var pid) && ProcessIdToSessionId(pid, out var s) && s == 0;

    // Reads one line, refusing lines longer than MaxLine. Returns null when the other side closed the pipe.
    public static async Task<string?> ReadLineAsync(Stream stream, CancellationToken ct)
    {
        var bytes = new List<byte>(256);
        var one = new byte[1];
        while (true)
        {
            var n = await stream.ReadAsync(one, ct);
            if (n == 0) return bytes.Count == 0 ? null : Encoding.UTF8.GetString(bytes.ToArray());
            if (one[0] == (byte)'\n') return Encoding.UTF8.GetString(bytes.ToArray()).TrimEnd('\r');
            if (bytes.Count >= MaxLine) throw new InvalidDataException("line too long");
            bytes.Add(one[0]);
        }
    }

    public static async Task WriteLineAsync(Stream stream, string line, CancellationToken ct)
    {
        await stream.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct);
        await stream.FlushAsync(ct);
    }
}

// Serves the child windows over a local named pipe. Any signed-in user may connect, but every request is
// answered for the Windows account that is really on the other end (Windows tells the service who it is).
public class ChildBridge : BackgroundService
{
    private const int MaxClients = 16;
    private readonly ILogger<ChildBridge> _log;
    private readonly ChildRequests _requests;
    private int _clients;

    public ChildBridge(ILogger<ChildBridge> log, ChildRequests requests) { _log = log; _requests = requests; }

    // Only the GuardianGate program itself (the window the service starts) may report that the notice is up.
    // Another program the child starts can still ask for its status, but its reports change nothing.
    public static bool TrustedClient(string? clientPath, string? servicePath)
    {
        if (string.IsNullOrWhiteSpace(clientPath) || string.IsNullOrWhiteSpace(servicePath)) return false;
        try { return string.Equals(Path.GetFullPath(clientPath), Path.GetFullPath(servicePath), StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));

        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = NamedPipeServerStreamAcl.Create(ChildPipe.Name, PipeDirection.InOut, MaxClients,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, security);
                await pipe.WaitForConnectionAsync(stop);
                if (Interlocked.Increment(ref _clients) > MaxClients) { Interlocked.Decrement(ref _clients); pipe.Dispose(); continue; }
                var client = pipe; pipe = null;
                _ = Task.Run(() => Serve(client, stop), stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { pipe?.Dispose(); return; }
            catch (Exception ex)
            {
                pipe?.Dispose();
                _log.LogWarning("Child window pipe: {Msg}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), stop);
            }
        }
    }

    private async Task Serve(NamedPipeServerStream pipe, CancellationToken stop)
    {
        try
        {
            using (pipe)
            {
                var session = ChildPipe.ClientSession(pipe);
                if (session == null) return;
                var trusted = TrustedClient(ChildPipe.ClientProgram(pipe), Environment.ProcessPath);
                var warned = false;
                string? sid = null;
                while (pipe.IsConnected && !stop.IsCancellationRequested)
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    timeout.CancelAfter(TimeSpan.FromMinutes(2)); // a window that stops talking is dropped
                    var line = await ChildPipe.ReadLineAsync(pipe, timeout.Token);
                    if (line == null) return;
                    // Who is on the other end. Windows only allows this after the client has written something.
                    sid ??= Caller(pipe);
                    if (sid == null) return;
                    JsonObject reply;
                    try
                    {
                        if (JsonNode.Parse(line) is JsonObject msg)
                        {
                            if (!trusted && !warned && msg["type"] is JsonValue v && v.TryGetValue<string>(out var t) && t == "status")
                            {
                                warned = true;
                                _log.LogWarning("TAMPER CHECK: a program that is not GuardianGate reports the notice in session {Session}; ignored", session.Value);
                            }
                            reply = _requests.Handle(sid, session.Value, msg, trusted);
                        }
                        else reply = Bad();
                    }
                    catch (System.Text.Json.JsonException) { reply = Bad(); }
                    await ChildPipe.WriteLineAsync(pipe, reply.ToJsonString(), stop);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or InvalidDataException or ObjectDisposedException) { }
        catch (Exception ex) { _log.LogWarning(ex, "Child window connection failed"); }
        finally { Interlocked.Decrement(ref _clients); }
    }

    private static JsonObject Bad() => new() { ["type"] = "error", ["error"] = "bad message" };

    private static string? Caller(NamedPipeServerStream pipe)
    {
        string? sid = null;
        try { pipe.RunAsClient(() => sid = WindowsIdentity.GetCurrent().User?.Value); }
        catch (IOException) { }
        return sid;
    }
}

// Starts the child window inside a signed-in user's session. A service may do this with the user's own
// token, so the window runs as the child (not as SYSTEM) and shows on their desktop.
public static class SessionLauncher
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb; public string? lpReserved; public string? lpDesktop; public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQueryUserToken(int sessionId, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(IntPtr existing, uint access, IntPtr attributes, int level, int type, out IntPtr token);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, bool inherit);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool DestroyEnvironmentBlock(IntPtr environment);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(IntPtr token, string? application, StringBuilder commandLine, IntPtr processAttributes,
        IntPtr threadAttributes, bool inheritHandles, uint flags, IntPtr environment, string? directory, ref STARTUPINFO startup, out PROCESS_INFORMATION info);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private const uint MaximumAllowed = 0x02000000;
    private const int SecurityImpersonation = 2, TokenPrimary = 1;
    private const uint CreateUnicodeEnvironment = 0x00000400, CreateNoWindow = 0x08000000;

    // Returns the new process id. Throws with the Windows error when it cannot start.
    public static int Start(int sessionId, string exe, string arguments)
    {
        if (!WTSQueryUserToken(sessionId, out var userToken)) throw new System.ComponentModel.Win32Exception();
        var primary = IntPtr.Zero; var env = IntPtr.Zero;
        try
        {
            if (!DuplicateTokenEx(userToken, MaximumAllowed, IntPtr.Zero, SecurityImpersonation, TokenPrimary, out primary))
                throw new System.ComponentModel.Win32Exception();
            if (!CreateEnvironmentBlock(out env, primary, false)) env = IntPtr.Zero;
            var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = @"winsta0\default" };
            var cmd = new StringBuilder($"\"{exe}\" {arguments}");
            if (!CreateProcessAsUser(primary, exe, cmd, IntPtr.Zero, IntPtr.Zero, false, CreateUnicodeEnvironment | CreateNoWindow,
                    env, Path.GetDirectoryName(exe), ref si, out var pi))
                throw new System.ComponentModel.Win32Exception();
            CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
            return pi.dwProcessId;
        }
        finally
        {
            if (env != IntPtr.Zero) DestroyEnvironmentBlock(env);
            if (primary != IntPtr.Zero) CloseHandle(primary);
            CloseHandle(userToken);
        }
    }
}
