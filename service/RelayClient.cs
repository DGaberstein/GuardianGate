using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

public record RelayConfig(string RelayUrl, string FamilyId, string PcToken);

// Where the relay can be reached. Both addresses lead to the same relay and the same families: the own one
// first, the workers.dev one as a backup. A PC that cannot reach one uses the other; a PC still set to the
// old address moves to the new one as soon as that answers.
public static class RelayHosts
{
    public const string Primary = "https://api.guardiangate.gaberstein.dev";
    public const string Backup = "https://guardiangate-relay.dgaberstein.workers.dev";
    private static readonly string[] Known = { Primary, Backup };
    private static (string Url, DateTime At)? _picked;
    private static readonly object Gate = new();

    public static bool IsKnown(string url) => Known.Contains(url.TrimEnd('/'), StringComparer.OrdinalIgnoreCase);

    // The address to use now: the own address if it answers, otherwise the backup. Checked at most every
    // 5 minutes (and again at once after Failed). Another relay set by hand is used as it is.
    public static string Pick(string stored)
    {
        stored = stored.TrimEnd('/');
        if (!IsKnown(stored)) return stored;
        lock (Gate)
        {
            if (_picked is { } p && DateTime.UtcNow - p.At < TimeSpan.FromMinutes(5)) return p.Url;
            var url = Answers(Primary) ? Primary : Answers(Backup) ? Backup : stored;
            _picked = (url, DateTime.UtcNow);
            return url;
        }
    }

    public static void Failed() { lock (Gate) _picked = null; }

    private static bool Answers(string url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            using var res = http.GetAsync(url + "/", HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            return (int)res.StatusCode < 400;
        }
        catch (Exception) { return false; }
    }
}

public static class RelayConfigStore
{
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "relay.json");
    // Files written before version 2 named the token differently. They are read and saved again in the new format.
    private const string OlderTokenName = "AgentToken";

    // Starts over: this PC forgets its relay family and every phone key (phones must pair again).
    public static void Forget()
    {
        foreach (var f in new[] { FilePath, FilePath + ".bak" }) if (File.Exists(f)) File.Delete(f);
        PhoneKeys.Change(_ => new PhoneKeyFile(new(), new()));
    }
    // The saved connection, with the relay address that answers right now (see RelayHosts).
    public static RelayConfig? Load()
    {
        var c = LoadSaved();
        if (c == null) return null;
        var url = RelayHosts.Pick(c.RelayUrl);
        if (url == c.RelayUrl) return c;
        if (url == RelayHosts.Primary)
            try { Save(c with { RelayUrl = url }); } catch (IOException) { } catch (UnauthorizedAccessException) { } // moved for good
        return c with { RelayUrl = url };
    }

    private static RelayConfig? LoadSaved()
    {
        var c = AtomicFile.ReadJson<RelayConfig>(FilePath);
        if (c == null || !string.IsNullOrEmpty(c.PcToken)) return c;
        var old = AtomicFile.ReadJson<Dictionary<string, JsonElement>>(FilePath);
        if (old == null || !old.TryGetValue(OlderTokenName, out var t) || t.ValueKind != JsonValueKind.String) return null;
        c = c with { PcToken = t.GetString()! };
        try { Save(c); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return c;
    }
    public static void Save(RelayConfig c) { ProtectedFolder.Ensure(); AtomicFile.Write(FilePath, JsonSerializer.Serialize(c)); }

    // One-time setup: creates the family on the relay and returns the pairing code for the first phone.
    public static async Task<string> CreateFamilyAsync(string relayUrl)
    {
        relayUrl = RelayHosts.Pick(relayUrl);
        var familyId = "f" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        using var http = new HttpClient();
        var res = await http.PostAsync($"{relayUrl}/family/{familyId}/create", null);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        Save(new RelayConfig(relayUrl, familyId, doc.RootElement.GetProperty("pcToken").GetString()!));
        PhoneKeys.Change(_ => new PhoneKeyFile(new(), new())); // a new family starts with no phone keys
        return doc.RootElement.GetProperty("pairCode").GetString()!;
    }

    // What the phone opens by scanning the QR code: the app address, then after "#" the code and the phone's
    // own key. The part after "#" stays on the phone; browsers do not send it to any server.
    public static string PairingLink(string relayUrl, string code, byte[] key) =>
        AppUrl(relayUrl) + "#pair=" + code + "." + PhoneCrypto.ToBase64Url(key);

    // A pairing code from the relay, plus a new key waiting for the phone that uses it.
    // Connects this PC to the relay the first time it is needed.
    public static async Task<(string Code, string Link)> NewPairingAsync(string relayUrl)
    {
        var c = Load();
        string code;
        if (c == null) { code = await CreateFamilyAsync(relayUrl); c = Load()!; }
        else code = await NewInviteAsync(c);
        return (code, PairingLink(c.RelayUrl, code, PhoneKeys.AddPending(DateTime.UtcNow)));
    }

    public static async Task<(string Code, string Link)> NewPairingAsync(RelayConfig c)
    {
        var code = await NewInviteAsync(c);
        return (code, PairingLink(c.RelayUrl, code, PhoneKeys.AddPending(DateTime.UtcNow)));
    }
    // "K7QF3MZP" is shown as "K7QF-3MZP", which is easier to read out and type.
    public static string FormatCode(string code) => code.Length == 8 ? $"{code[..4]}-{code[4..]}" : code;

    // Where a parent opens GuardianGate on their phone: the relay serves the app.
    public static string AppUrl(string relayUrl) => relayUrl.TrimEnd('/') + "/app/";

    public static async Task<string> NewInviteAsync(RelayConfig c)
    {
        using var http = new HttpClient();
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{c.RelayUrl}/family/{c.FamilyId}/invite");
        req.Headers.Authorization = new("Bearer", c.PcToken);
        var res = await http.SendAsync(req);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("pairCode").GetString()!;
    }

    // Deletes this family on the relay: every phone is unpaired and nothing about it stays there.
    public static async Task ForgetFamilyAsync(RelayConfig c, TimeSpan timeout)
    {
        using var http = new HttpClient { Timeout = timeout };
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{c.RelayUrl}/family/{c.FamilyId}/forget");
        req.Headers.Authorization = new("Bearer", c.PcToken);
        (await http.SendAsync(req)).EnsureSuccessStatusCode();
    }

    public record PhoneInfo(string Id, string Name, long? AddedAt, bool Online);

    public static async Task<List<PhoneInfo>> ListPhonesAsync(RelayConfig c)
    {
        using var http = new HttpClient();
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{c.RelayUrl}/family/{c.FamilyId}/phones");
        req.Headers.Authorization = new("Bearer", c.PcToken);
        var res = await http.SendAsync(req);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("phones").EnumerateArray().Select(p => new PhoneInfo(
            p.GetProperty("id").GetString()!, p.GetProperty("name").GetString() ?? "",
            p.TryGetProperty("addedAt", out var a) && a.ValueKind == JsonValueKind.Number ? a.GetInt64() : null,
            p.TryGetProperty("online", out var o) && o.GetBoolean())).ToList();
    }

    // Removes a phone from the family. Its message key on this PC goes first, so even when the relay cannot be
    // reached the phone can no longer change anything. Then its relay token stops working and any open
    // connection is closed. False when the relay did not know the phone (its key here is gone all the same).
    public static async Task<bool> RevokePhoneAsync(RelayConfig c, string phoneId)
    {
        PhoneKeys.Remove(phoneId);
        using var http = new HttpClient();
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{c.RelayUrl}/family/{c.FamilyId}/revoke")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { phoneId }), Encoding.UTF8, "application/json"),
        };
        req.Headers.Authorization = new("Bearer", c.PcToken);
        var res = await http.SendAsync(req);
        if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return false;
        res.EnsureSuccessStatusCode();
        return true;
    }
}

// The relay wraps each phone message as {"from":"<phone id>","msg":"<original text>"} so the PC knows
// which phone sent it. Older relays send the bare message; both are accepted.
public static class RelayEnvelope
{
    public static string Unwrap(string raw, out string? from)
    {
        from = null;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && !root.TryGetProperty("type", out _)
                && root.TryGetProperty("from", out var f) && f.ValueKind == JsonValueKind.String
                && root.TryGetProperty("msg", out var m) && m.ValueKind == JsonValueKind.String)
            {
                from = f.GetString();
                return m.GetString()!;
            }
        }
        catch (JsonException) { }
        return raw;
    }

    // For the log: the message type, without any other content.
    public static string TypeOf(string message)
    {
        try
        {
            using var doc = JsonDocument.Parse(message);
            return doc.RootElement.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "?";
        }
        catch (JsonException) { return "?"; }
    }
}

// When the phones get the state again: when it is not the one that was sent last. The PC looks every 5 seconds, so
// a change made on the PC (the settings window, gg, the child's screen) or a minute of time used is on the phones
// within seconds, and nothing is sent while nothing changes.
public sealed class StateFeed
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(5);
    private string? _sent;

    // True when this state differs from the one sent last; it then counts as sent.
    // Ask before the state is sealed for a phone: sealing adds a time and an id, which differ every time.
    public bool Changed(JsonObject state)
    {
        var text = state.ToJsonString();
        if (text == _sent) return false;
        _sent = text;
        return true;
    }
}

// Keeps one outgoing WebSocket to the relay (no inbound ports needed), answers phone commands,
// and pushes the state when it changed. Reconnects with a growing pause when the network drops.
public class RelayClient : BackgroundService
{
    private readonly ILogger<RelayClient> _log;
    private readonly SettingsStore _settings;
    private readonly AccountService _accounts;
    private readonly UsageStore _usage;
    private readonly ActivityStore _activity;
    private readonly Alerts _alerts;
    private readonly LiveNow _live;

    public RelayClient(ILogger<RelayClient> log, SettingsStore settings, AccountService accounts, UsageStore usage, ActivityStore activity, Alerts alerts,
        LiveNow? live = null)
    { _log = log; _settings = settings; _accounts = accounts; _usage = usage; _activity = activity; _alerts = alerts; _live = live ?? new LiveNow(); }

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
            catch (Exception ex) { _log.LogWarning("Relay connection lost ({Url}): {Msg}", cfg.RelayUrl, ex.Message); RelayHosts.Failed(); }
            await Task.Delay(TimeSpan.FromSeconds(delay), stop);
            delay = Math.Min(delay * 2, 60);
        }
    }

    private async Task RunOnce(RelayConfig cfg, CancellationToken stop)
    {
        var wsUrl = new Uri(cfg.RelayUrl.Replace("https://", "wss://").Replace("http://", "ws://") + $"/family/{cfg.FamilyId}/pc");
        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Authorization", "Bearer " + cfg.PcToken);
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        await ws.ConnectAsync(wsUrl, stop);
        _log.LogInformation("Connected to relay");

        var handler = new CommandHandler(_settings, _accounts.ListAccounts, _usage.Get, activity: _activity.Get, live: _live.For);
        var phones = new PhoneChannel(cfg.FamilyId);
        var sending = new SemaphoreSlim(1, 1); // a WebSocket allows one send at a time
        async Task SendTo(string phoneId, JsonObject message, CancellationToken ct, bool notify = false)
        {
            var sealedText = phones.Seal(phoneId, message, notify);
            if (sealedText == null) return;
            await sending.WaitAsync(ct);
            try { await ws.SendAsync(Encoding.UTF8.GetBytes(sealedText), WebSocketMessageType.Text, true, ct); }
            finally { sending.Release(); }
        }
        // Every phone gets the state when it is not the one sent last (the first one after connecting always is).
        var feed = new StateFeed();
        async Task PushState(CancellationToken ct)
        {
            var state = handler.State();
            if (!feed.Changed(state)) return;
            foreach (var phone in phones.Phones) await SendTo(phone, state, ct);
        }
        await PushState(stop);

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var pusher = Task.Run(async () =>
        {
            while (!linked.IsCancellationRequested)
            {
                await Task.Delay(StateFeed.Every, linked.Token);
                await PushState(linked.Token);
            }
        }, linked.Token);

        // Alerts go to each phone that wants that kind. Ones older than an hour are not worth a buzz any more.
        var alertSender = Task.Run(async () =>
        {
            while (await _alerts.Reader.WaitToReadAsync(linked.Token))
                while (_alerts.Reader.TryRead(out var alert))
                {
                    if (DateTime.UtcNow - alert.AtUtc > Alerts.MaxAge) continue;
                    string child;
                    try { child = _settings.Load().Links.FirstOrDefault(l => l.Sid == alert.ChildSid)?.ChildName ?? ""; }
                    catch (InvalidDataException) { child = ""; } // the "problem" alert: the settings cannot be read
                    try
                    {
                        // A problem alert goes to every phone; it is not one of the kinds a phone can turn off.
                        foreach (var phone in phones.Phones.Where(p => alert.Kind == AlertKinds.Problem || AlertChoices.For(p).Contains(alert.Kind)).ToList())
                            await SendTo(phone, new JsonObject
                            {
                                ["type"] = "notify", ["kind"] = alert.Kind, ["child"] = child, ["detail"] = alert.Detail,
                                ["at"] = new DateTimeOffset(alert.AtUtc).ToUnixTimeMilliseconds(),
                            }, linked.Token, notify: true);
                    }
                    catch (Exception)
                    {
                        // The connection dropped while sending: keep the alert for the next connection.
                        _alerts.Requeue(alert);
                        throw;
                    }
                }
        }, linked.Token);

        var buf = new byte[64 * 1024];
        var refused = new HashSet<string>();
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

                var raw = RelayEnvelope.Unwrap(sb.ToString(), out var from);
                var sealedReply = PhoneCommands.Answer(phones, handler, from, raw, _log, refused, "relay");
                if (sealedReply == null) continue;
                await sending.WaitAsync(stop);
                try { await ws.SendAsync(Encoding.UTF8.GetBytes(sealedReply), WebSocketMessageType.Text, true, stop); }
                finally { sending.Release(); }
            }
        }
        finally { linked.Cancel(); try { await pusher; } catch { } try { await alertSender; } catch { } }
    }
}
