using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GuardianGate.Service;

// End-to-end encryption between this PC and each paired phone. The relay only ever sees {"e": "..."}.
// Each phone has its own 256-bit key. It is made when the PC shows a pairing QR code and travels in the
// part of the link after "#", which a browser never sends to a server. AES-GCM, with the family id and the
// direction as additional data, so a message cannot be passed back to its sender or into another family.
public static class PhoneCrypto
{
    public const int KeyBytes = 32;
    public const string ToPc = "to-pc", ToPhone = "to-phone";

    public static byte[] NewKey() => RandomNumberGenerator.GetBytes(KeyBytes);

    private static byte[] Aad(string family, string direction) => Encoding.UTF8.GetBytes($"gg1|{family}|{direction}");

    // base64(nonce 12 | ciphertext | tag 16)
    public static string Seal(byte[] key, string family, string direction, string plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var data = Encoding.UTF8.GetBytes(plaintext);
        var output = new byte[12 + data.Length + 16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, data, output.AsSpan(12, data.Length), output.AsSpan(12 + data.Length, 16), Aad(family, direction));
        nonce.CopyTo(output, 0);
        return Convert.ToBase64String(output);
    }

    public static string? Open(byte[] key, string family, string direction, string sealedText)
    {
        try
        {
            var input = Convert.FromBase64String(sealedText);
            if (input.Length < 28) return null;
            var plain = new byte[input.Length - 28];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(input.AsSpan(0, 12), input.AsSpan(12, plain.Length), input.AsSpan(12 + plain.Length, 16), plain, Aad(family, direction));
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException) { return null; }
    }

    public static string ToBase64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] FromBase64Url(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }
}

// The phone keys, in the folder only SYSTEM and administrators can read.
// Bound: phone id -> key. Pending: keys shown in a QR code whose phone has not written yet.
public record PendingKey(string Key, long CreatedMs);
public record PhoneKeyFile(Dictionary<string, string> Bound, List<PendingKey> Pending);

public static class PhoneKeys
{
    public static readonly TimeSpan PendingLife = TimeSpan.FromMinutes(10); // as long as the relay keeps the pairing code
    private const int MaxPending = 5;
    private static readonly object Gate = new();
    private static string FilePath => Path.Combine(ProtectedFolder.Dir, "phonekeys.json");

    public static PhoneKeyFile Load()
    {
        lock (Gate)
        {
            var f = AtomicFile.ReadJson<PhoneKeyFile>(FilePath);
            return new PhoneKeyFile(f?.Bound ?? new(), f?.Pending ?? new());
        }
    }

    // The folder is made sure of before the file is read: if Ensure has to take it back, it ends every pairing, and
    // the change must start from that, not from the keys read before.
    public static void Change(Func<PhoneKeyFile, PhoneKeyFile> change)
    {
        lock (Gate)
        {
            ProtectedFolder.Ensure();
            AtomicFile.Write(FilePath, JsonSerializer.Serialize(change(Load())));
        }
    }

    // Ends every pairing: the file and its ".bak" copy go to the backup folder as phonekeys-taken-back-<stamp>.json,
    // where nothing reads them again (the parent or a helper may look at them). Gives back where the file went, or
    // null when there was none. Used after the data folder was taken back from another account (FolderNote).
    public static string? UnpairAll(DateTime now)
    {
        lock (Gate)
        {
            string? kept = null;
            var stamp = now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            foreach (var (file, tail) in new[] { (FilePath, ""), (FilePath + ".bak", ".bak") })
            {
                if (!File.Exists(file)) continue;
                Directory.CreateDirectory(Updater.BackupDir);
                var to = Path.Combine(Updater.BackupDir, $"phonekeys-taken-back-{stamp}{tail}.json");
                File.Move(file, to, overwrite: true);
                kept ??= to;
            }
            return kept;
        }
    }

    // A new key for the next phone; it waits until that phone first writes.
    public static byte[] AddPending(DateTime nowUtc)
    {
        var key = PhoneCrypto.NewKey();
        var nowMs = new DateTimeOffset(nowUtc).ToUnixTimeMilliseconds();
        Change(f => f with
        {
            Pending = f.Pending.Where(p => nowMs - p.CreatedMs < PendingLife.TotalMilliseconds)
                .Append(new PendingKey(PhoneCrypto.ToBase64Url(key), nowMs)).TakeLast(MaxPending).ToList(),
        });
        return key;
    }

    public static void Remove(string phoneId) => Change(f => f with { Bound = f.Bound.Where(kv => kv.Key != phoneId).ToDictionary(kv => kv.Key, kv => kv.Value) });
}

// One relay connection's view of the phones: opens what they send, seals what goes back.
public class PhoneChannel
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);
    private readonly string _family;
    private readonly Func<PhoneKeyFile> _load;
    private readonly Action<Func<PhoneKeyFile, PhoneKeyFile>> _change;
    private readonly Func<DateTime> _utcNow;
    private readonly SeenStore? _seen; // message ids already used, shared by all connections, against replays

    public PhoneChannel(string family, Func<PhoneKeyFile>? load = null, Action<Func<PhoneKeyFile, PhoneKeyFile>>? change = null, Func<DateTime>? utcNow = null,
        SeenStore? seen = null)
    {
        _family = family; _load = load ?? PhoneKeys.Load; _change = change ?? PhoneKeys.Change; _utcNow = utcNow ?? (() => DateTime.UtcNow); _seen = seen;
    }

    public IReadOnlyCollection<string> Phones => _load().Bound.Keys;

    // The command inside a phone's message, or null when it cannot be trusted (unknown phone, wrong key,
    // too old, seen before, not encrypted).
    public JsonObject? Open(string? from, string raw, out string? reason) => Open(from, raw, out reason, out _);

    // tooOld: the message of a known phone that opened with its key but was refused as "too old" (its clock is
    // off), so the phone can be told why instead of waiting in vain. Never acted on.
    public JsonObject? Open(string? from, string raw, out string? reason, out JsonObject? tooOld)
    {
        reason = null; tooOld = null;
        if (from == null) { reason = "no sender"; return null; }
        if (JsonNode.Parse(raw) is not JsonObject outer || outer["e"]?.GetValue<string>() is not string sealedText) { reason = "not encrypted"; return null; }

        var keys = _load();
        string? plain = null;
        if (keys.Bound.TryGetValue(from, out var known)) plain = PhoneCrypto.Open(PhoneCrypto.FromBase64Url(known), _family, PhoneCrypto.ToPc, sealedText);
        else
        {
            // A phone writing for the first time: it uses one of the keys shown in a pairing QR code.
            var nowMs = new DateTimeOffset(_utcNow()).ToUnixTimeMilliseconds();
            foreach (var p in keys.Pending.Where(p => nowMs - p.CreatedMs < PhoneKeys.PendingLife.TotalMilliseconds))
            {
                plain = PhoneCrypto.Open(PhoneCrypto.FromBase64Url(p.Key), _family, PhoneCrypto.ToPc, sealedText);
                if (plain == null) continue;
                var used = p;
                _change(f => f with
                {
                    Bound = new Dictionary<string, string>(f.Bound) { [from] = used.Key },
                    Pending = f.Pending.Where(x => x.Key != used.Key).ToList(),
                });
                break;
            }
        }
        if (plain == null) { reason = "wrong key"; return null; }

        JsonObject? msg;
        try { msg = JsonNode.Parse(plain) as JsonObject; } catch (JsonException) { msg = null; }
        if (msg == null) { reason = "bad message"; return null; }
        var now = _utcNow();
        var ts = msg["ts"]?.GetValue<long>();
        var id = msg["id"]?.GetValue<string>();
        if (ts == null || id == null || id.Length > 64) { reason = "no time or id"; return null; }
        var sent = DateTimeOffset.FromUnixTimeMilliseconds(ts.Value).UtcDateTime;
        if ((now - sent).Duration() > MaxAge) { reason = "too old"; tooOld = msg; return null; }
        if (!(_seen ?? SeenStore.Shared).TryAdd(from + "|" + id, now)) { reason = "replayed"; return null; }
        return msg;
    }

    // {"to": phone id, "e": ...}: the relay delivers it to that phone only.
    public string? Seal(string phoneId, JsonObject message, bool notify = false)
    {
        if (!_load().Bound.TryGetValue(phoneId, out var key)) return null;
        message["ts"] = new DateTimeOffset(_utcNow()).ToUnixTimeMilliseconds();
        message["id"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)); // the phone refuses a repeat (app/src/pcMessages.js)
        var sealedText = PhoneCrypto.Seal(PhoneCrypto.FromBase64Url(key), _family, PhoneCrypto.ToPhone, message.ToJsonString());
        var envelope = new JsonObject { ["to"] = phoneId, ["e"] = sealedText };
        if (notify) envelope["notify"] = true; // the relay also sends it as a push
        return envelope.ToJsonString();
    }
}
