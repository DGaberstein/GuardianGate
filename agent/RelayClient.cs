using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace GuardianGate.Agent;

public record RelayConfig(string RelayUrl, string FamilyId, string AgentToken);

public static class RelayConfigStore
{
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "relay.json");
    public static RelayConfig? Load() =>
        File.Exists(FilePath) ? JsonSerializer.Deserialize<RelayConfig>(File.ReadAllText(FilePath)) : null;
    public static void Save(RelayConfig c) { ProtectedFolder.Ensure(); File.WriteAllText(FilePath, JsonSerializer.Serialize(c)); }

    // One-time setup: creates the family on the relay and returns the pairing code for the first phone.
    public static async Task<string> CreateFamilyAsync(string relayUrl)
    {
        relayUrl = relayUrl.TrimEnd('/');
        var familyId = "f" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        using var http = new HttpClient();
        var res = await http.PostAsync($"{relayUrl}/family/{familyId}/create", null);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        Save(new RelayConfig(relayUrl, familyId, doc.RootElement.GetProperty("agentToken").GetString()!));
        return doc.RootElement.GetProperty("pairCode").GetString()!;
    }

    public static async Task<string> NewInviteAsync(RelayConfig c)
    {
        using var http = new HttpClient();
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{c.RelayUrl}/family/{c.FamilyId}/invite");
        req.Headers.Authorization = new("Bearer", c.AgentToken);
        var res = await http.SendAsync(req);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("pairCode").GetString()!;
    }
}

// Keeps one outgoing WebSocket to the relay (no inbound ports needed), answers phone commands,
// and pushes a fresh state every minute. Reconnects with a growing pause when the network drops.
public class RelayClient : BackgroundService
{
    private readonly ILogger<RelayClient> _log;
    private readonly SettingsStore _settings;
    private readonly AccountService _accounts;

    public RelayClient(ILogger<RelayClient> log, SettingsStore settings, AccountService accounts)
    { _log = log; _settings = settings; _accounts = accounts; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var delay = 2;
        while (!stop.IsCancellationRequested)
        {
            var cfg = RelayConfigStore.Load();
            if (cfg == null) { await Task.Delay(TimeSpan.FromSeconds(30), stop); continue; }
            try
            {
                await RunOnce(cfg, stop);
                delay = 2;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception ex) { _log.LogWarning("Relay connection lost: {Msg}", ex.Message); }
            await Task.Delay(TimeSpan.FromSeconds(delay), stop);
            delay = Math.Min(delay * 2, 60);
        }
    }

    private async Task RunOnce(RelayConfig cfg, CancellationToken stop)
    {
        var wsUrl = new Uri(cfg.RelayUrl.Replace("https://", "wss://").Replace("http://", "ws://") + $"/family/{cfg.FamilyId}/agent");
        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Authorization", "Bearer " + cfg.AgentToken);
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        await ws.ConnectAsync(wsUrl, stop);
        _log.LogInformation("Connected to relay");

        var handler = new CommandHandler(_settings, _accounts.ListAccounts, (sid, day) => new UsageStore().Get(sid, day));
        await Send(ws, handler.State().ToJsonString(), stop);

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var pusher = Task.Run(async () =>
        {
            while (!linked.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(60), linked.Token);
                await Send(ws, handler.State().ToJsonString(), linked.Token);
            }
        }, linked.Token);

        var buf = new byte[64 * 1024];
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var sb = new StringBuilder();
                WebSocketReceiveResult r;
                do
                {
                    r = await ws.ReceiveAsync(buf, stop);
                    if (r.MessageType == WebSocketMessageType.Close) return;
                    sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                } while (!r.EndOfMessage && sb.Length < 256 * 1024);
                var reply = handler.Handle(sb.ToString());
                await Send(ws, reply.ToJsonString(), stop);
            }
        }
        finally { linked.Cancel(); try { await pusher; } catch { } }
    }

    private static Task Send(ClientWebSocket ws, string text, CancellationToken ct) =>
        ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct);
}
