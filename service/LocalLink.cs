using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

// The direct link on the home Wi-Fi, for the installed phone app. Off unless the parent turns it on.
// - Listens only on this PC's private addresses (10.x, 172.16-31.x, 192.168.x), never on a public one,
//   and the Windows Firewall rule allows it only from the local network on a private network profile.
// - Anyone on the network can connect, but every message must come from an already paired phone and be
//   end-to-end encrypted with its key (the same check as through the relay). A new phone pairs through the
//   relay, never here. Anything else is ignored and the connection is closed; an address with many refused
//   messages is refused for a while (Limiter).
// - The phone learns the address through the encrypted relay link, so this works when the internet is down.
public class LocalLink : BackgroundService
{
    public const int Port = 47190;
    private const string Path_ = "/gg/";
    private const string RuleName = "GuardianGate home Wi-Fi link";
    private const int MaxConnections = 8;

    // The addresses phones can use right now (also sent to them, encrypted, in the state).
    public static volatile string[] CurrentUrls = Array.Empty<string>();

    private readonly ILogger<LocalLink> _log;
    private readonly SettingsStore _settings;
    private readonly AccountService _accounts;
    private readonly UsageStore _usage;
    private readonly ActivityStore _activity;
    private readonly LiveNow _live;
    private int _open;

    public LocalLink(ILogger<LocalLink> log, SettingsStore settings, AccountService accounts, UsageStore usage, ActivityStore activity, LiveNow? live = null)
    { _log = log; _settings = settings; _accounts = accounts; _usage = usage; _activity = activity; _live = live ?? new LiveNow(); }

    // Only a phone that is already paired may use the home link. A new phone pairs through the relay first.
    public static bool Admit(string? from, IReadOnlyCollection<string> bound) => from != null && bound.Contains(from);

    // An address that sends 10 refused messages within 10 minutes is refused for the next 10 minutes.
    public sealed class Limiter
    {
        public const int MaxRefused = 10;
        public static readonly TimeSpan Window = TimeSpan.FromMinutes(10), Block = TimeSpan.FromMinutes(10);
        private readonly Dictionary<string, List<DateTime>> _refused = new();
        private readonly Dictionary<string, DateTime> _blockedUntil = new();
        private readonly object _gate = new();

        public bool Blocked(string address, DateTime now)
        {
            lock (_gate)
            {
                if (!_blockedUntil.TryGetValue(address, out var until)) return false;
                if (now < until) return true;
                _blockedUntil.Remove(address);
                return false;
            }
        }

        public void Refused(string address, DateTime now)
        {
            lock (_gate)
            {
                foreach (var old in _refused.Where(kv => kv.Value.All(t => now - t > Window)).Select(kv => kv.Key).ToList()) _refused.Remove(old);
                var list = _refused.TryGetValue(address, out var l) ? l : _refused[address] = new();
                list.RemoveAll(t => now - t > Window);
                list.Add(now);
                if (list.Count >= MaxRefused) { _blockedUntil[address] = now + Block; list.Clear(); }
            }
        }
    }

    private readonly Limiter _limit = new();

    private static string AddressOf(IPAddress a) => (a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).ToString();

    // ws://192.168.1.20:47190/gg/ for each private IPv4 address of an adapter that is up.
    public static string[] PrivateUrls(IEnumerable<IPAddress> addresses) =>
        addresses.Where(DnsFilter.IsPrivateAddress).Select(a => $"ws://{a}:{Port}{Path_}").Distinct().OrderBy(u => u).ToArray();

    private static IEnumerable<IPAddress> LocalAddresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(a => a.Address));

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        HttpListener? listener = null;
        string[] listening = Array.Empty<string>();
        var ruleAdded = false;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var on = _settings.Load().LocalLink && RelayConfigStore.Load() != null;
                var urls = on ? PrivateUrls(LocalAddresses()) : Array.Empty<string>();
                if (!urls.SequenceEqual(listening))
                {
                    listener?.Close(); listener = null; listening = urls; CurrentUrls = Array.Empty<string>();
                    if (urls.Length > 0)
                    {
                        if (!ruleAdded) { AddFirewallRule(); ruleAdded = true; }
                        listener = new HttpListener();
                        foreach (var u in urls) listener.Prefixes.Add(u.Replace("ws://", "http://"));
                        listener.Start();
                        CurrentUrls = urls;
                        _ = Accept(listener, stop);
                        _log.LogInformation("Home Wi-Fi link listening on {Urls}", string.Join(", ", urls));
                    }
                }
                if (!on && ruleAdded) { RemoveFirewallRule(); ruleAdded = false; }
            }
            catch (Exception ex) { _log.LogWarning("Home Wi-Fi link: {Msg}", ex.Message); listening = Array.Empty<string>(); }
            await Task.Delay(TimeSpan.FromSeconds(15), stop).ContinueWith(_ => { });
        }
        listener?.Close();
        CurrentUrls = Array.Empty<string>();
    }

    private async Task Accept(HttpListener listener, CancellationToken stop)
    {
        while (listener.IsListening && !stop.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); } catch { return; } // closed
            var remote = ctx.Request.RemoteEndPoint?.Address;
            var ok = ctx.Request.IsWebSocketRequest && remote != null
                && DnsFilter.IsPrivateAddress(remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote)
                && !_limit.Blocked(AddressOf(remote), DateTime.UtcNow);
            if (ok && Interlocked.Increment(ref _open) > MaxConnections) { Interlocked.Decrement(ref _open); ok = false; }
            if (!ok) { ctx.Response.StatusCode = 404; ctx.Response.Close(); continue; }
            _ = Serve(ctx, AddressOf(remote!), stop).ContinueWith(_ => Interlocked.Decrement(ref _open));
        }
    }

    // The phone sends {"from": "<phone id>", "e": "..."}; it gets the same answers as through the relay.
    private async Task Serve(HttpListenerContext ctx, string address, CancellationToken stop)
    {
        var cfg = RelayConfigStore.Load();
        if (cfg == null) { ctx.Response.StatusCode = 404; ctx.Response.Close(); return; }
        WebSocket ws;
        try { ws = (await ctx.AcceptWebSocketAsync(null)).WebSocket; } catch { return; }
        using (ws)
        {
            var phones = new PhoneChannel(cfg.FamilyId);
            var handler = new CommandHandler(_settings, _accounts.ListAccounts, _usage.Get, activity: _activity.Get, live: _live.For);
            var refused = new HashSet<string>();
            var trusted = false;
            var buf = new byte[64 * 1024];
            // Same hello as the relay gives, so the app treats both links alike.
            await SendText(ws, new JsonObject { ["type"] = "relay", ["pcOnline"] = true, ["pcLastSeen"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ["local"] = true }.ToJsonString(), stop);
            try
            {
                while (ws.State == WebSocketState.Open && !stop.IsCancellationRequested)
                {
                    using var idle = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    idle.CancelAfter(trusted ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(20)); // strangers get little time
                    var sb = new StringBuilder();
                    WebSocketReceiveResult r;
                    do
                    {
                        r = await ws.ReceiveAsync(buf, idle.Token);
                        if (r.MessageType == WebSocketMessageType.Close) return;
                        sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                    } while (!r.EndOfMessage && sb.Length < 256 * 1024);

                    string? from = null; string raw = "{}";
                    try
                    {
                        if (JsonNode.Parse(sb.ToString()) is JsonObject o && o["from"]?.GetValue<string>() is string f && o["e"]?.GetValue<string>() is string e)
                        { from = f; raw = new JsonObject { ["e"] = e }.ToJsonString(); }
                    }
                    catch (Exception) { }
                    // No pending pairing key on this link and no note for an unknown sender: refused at once.
                    var reply = Admit(from, PhoneKeys.Load().Bound.Keys)
                        ? PhoneCommands.Answer(phones, handler, from, raw, _log, refused, "home Wi-Fi")
                        : null;
                    if (reply == null)
                    {
                        _limit.Refused(address, DateTime.UtcNow);
                        if (_limit.Blocked(address, DateTime.UtcNow)) { _log.LogWarning("Home Wi-Fi link: {Address} refused for 10 minutes after too many bad messages", address); return; }
                        if (!trusted) return; // a stranger: hang up
                        continue;
                    }
                    trusted = true;
                    await SendText(ws, reply, stop);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or HttpListenerException) { }
        }
    }

    private static Task SendText(WebSocket ws, string text, CancellationToken ct) =>
        ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct);

    // Only from the local subnet, only when Windows considers the network private (home), only this port.
    private static void AddFirewallRule()
    {
        RemoveFirewallRule();
        Netsh("advfirewall", "firewall", "add", "rule", $"name={RuleName}", "dir=in", "action=allow", "protocol=TCP",
            $"localport={Port}", "profile=private", "remoteip=localsubnet");
    }

    public static void RemoveFirewallRule() => Netsh("advfirewall", "firewall", "delete", "rule", $"name={RuleName}");

    public static bool FirewallRuleExists()
    {
        var psi = new ProcessStartInfo(DnsFilter.NetshExe) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "advfirewall", "firewall", "show", "rule", $"name={RuleName}" }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        return p.ExitCode == 0; // netsh returns 1 when no rule has that name
    }

    private static void Netsh(params string[] args)
    {
        var psi = new ProcessStartInfo(DnsFilter.NetshExe) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
    }
}
