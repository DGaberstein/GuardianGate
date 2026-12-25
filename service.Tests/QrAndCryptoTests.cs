using System.Text;
using System.Text.Json.Nodes;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class QrCodeTests
{
    // ISO/IEC 18004 worked example: "01234567" as version 1-M has these error-correction codewords.
    [Fact]
    public void ReedSolomonMatchesTheStandardExample()
    {
        byte[] data = { 16, 32, 12, 86, 97, 128, 236, 17, 236, 17, 236, 17, 236, 17, 236, 17 };
        Assert.Equal(new byte[] { 165, 36, 212, 193, 237, 54, 199, 135, 44, 85 }, ReedSolomon.Remainder(data, ReedSolomon.Divisor(10)));
    }

    [Theory]
    [InlineData(0, 0b101010000010010)] // from the standard's format information table, level M
    [InlineData(1, 0b101000100100101)]
    public void FormatInformationMatchesTheTable(int mask, int expected) => Assert.Equal(expected, QrCode.FormatBits(mask));

    [Theory]
    [InlineData(7, 0x07C94)]
    [InlineData(10, 0x0A4D3)]
    [InlineData(20, 0x149A6)]
    public void VersionInformationMatchesTheTable(int version, int expected) => Assert.Equal(expected, QrCode.VersionBits(version));

    [Theory]
    [InlineData(2, new[] { 6, 18 })]
    [InlineData(7, new[] { 6, 22, 38 })]
    [InlineData(14, new[] { 6, 26, 46, 66 })]
    public void AlignmentPositions(int version, int[] expected) => Assert.Equal(expected, QrCode.AlignmentPositions(version));

    [Theory]
    [InlineData(1, 16)] [InlineData(6, 108)] [InlineData(7, 124)] [InlineData(10, 216)] [InlineData(20, 669)]
    public void DataCapacityMatchesTheStandard(int version, int codewords) => Assert.Equal(codewords, QrCode.DataCodewords(version));

    [Theory]
    [InlineData("Hi")]
    [InlineData("https://guardiangate-relay.dgaberstein.workers.dev/app/#pair=K7QF3MZP.Q2xvc2VkLWJvb2stc2VjcmV0LWtleS1mb3ItdGVzdA")]
    [InlineData("Ein längerer Text mit Umlauten: Grüße! 0123456789 0123456789 0123456789 0123456789 0123456789 0123456789 0123456789 0123456789 0123456789")]
    public void ReadsBackWhatWasWritten(string text)
    {
        var qr = QrCode.EncodeText(text);
        Assert.Equal(text, QrReader.Read(qr));
        // Finder patterns in three corners.
        foreach (var (x, y) in new[] { (0, 0), (qr.Size - 7, 0), (0, qr.Size - 7) })
        {
            Assert.True(qr[x, y] && qr[x + 6, y + 6] && !qr[x + 1, y + 1] && qr[x + 3, y + 3]);
        }
    }

    [Fact]
    public void PairingLinkFitsAVersion7Code() =>
        Assert.True(QrCode.EncodeText(RelayConfigStore.PairingLink("https://guardiangate-relay.dgaberstein.workers.dev", "K7QF3MZP", new byte[32])).Version <= 7);
}

// An independent reader for the tests: format bits, mask, zigzag order, block split, RS check, byte mode.
internal static class QrReader
{
    public static string Read(QrCode qr)
    {
        int size = qr.Size, ver = (size - 17) / 4;
        // Format bits from the copy around the top-left finder.
        int bits = 0;
        int[] xs = { 8, 8, 8, 8, 8, 8, 8, 8, 7, 5, 4, 3, 2, 1, 0 }, ys = { 0, 1, 2, 3, 4, 5, 7, 8, 8, 8, 8, 8, 8, 8, 8 };
        for (var i = 0; i < 15; i++) if (qr[xs[i], ys[i]]) bits |= 1 << i;
        var mask = Enumerable.Range(0, 8).Single(m => QrCode.FormatBits(m) == bits);
        Assert.Equal(qr.Mask, mask);

        var raw = new List<bool>();
        foreach (var (x, y) in qr.DataModuleOrder()) raw.Add(qr[x, y] ^ QrCode.MaskBit(mask, x, y));
        var total = QrCode.RawDataModules(ver) / 8;
        var codewords = new byte[total];
        for (var i = 0; i < total * 8; i++) if (raw[i]) codewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));

        int blocks = QrCode.BlockCount(ver), ecc = QrCode.EccLength(ver), shortBlocks = blocks - total % blocks, shortLen = total / blocks;
        var lens = Enumerable.Range(0, blocks).Select(i => shortLen + (i < shortBlocks ? 0 : 1)).ToArray();
        var split = lens.Select(l => new List<byte>()).ToArray();
        var k = 0;
        // Data part first (column by column), then the error-correction part.
        var dataLen = lens.Select(l => l - ecc).ToArray();
        for (var i = 0; i < dataLen.Max(); i++)
            for (var j = 0; j < blocks; j++) if (i < dataLen[j]) split[j].Add(codewords[k++]);
        for (var i = 0; i < ecc; i++)
            for (var j = 0; j < blocks; j++) split[j].Add(codewords[k++]);
        var data = new List<byte>();
        var divisor = ReedSolomon.Divisor(ecc);
        for (var j = 0; j < blocks; j++)
        {
            var d = split[j].Take(dataLen[j]).ToArray();
            Assert.Equal(split[j].Skip(dataLen[j]).ToArray(), ReedSolomon.Remainder(d, divisor));
            data.AddRange(d);
        }

        var stream = data.SelectMany(b => Enumerable.Range(0, 8).Select(i => ((b >> (7 - i)) & 1) == 1)).ToList();
        int pos = 0;
        int Take(int n) { var v = 0; for (var i = 0; i < n; i++) v = v << 1 | (stream[pos++] ? 1 : 0); return v; }
        Assert.Equal(0b0100, Take(4));
        var count = Take(ver < 10 ? 8 : 16);
        var bytes = Enumerable.Range(0, count).Select(_ => (byte)Take(8)).ToArray();
        return Encoding.UTF8.GetString(bytes);
    }
}

public class PhoneCryptoTests
{
    private const string Family = "fabc";

    [Fact]
    public void SealThenOpen()
    {
        var key = PhoneCrypto.NewKey();
        var s = PhoneCrypto.Seal(key, Family, PhoneCrypto.ToPc, "{\"type\":\"get-state\"}");
        Assert.Equal("{\"type\":\"get-state\"}", PhoneCrypto.Open(key, Family, PhoneCrypto.ToPc, s));
        Assert.Null(PhoneCrypto.Open(key, Family, PhoneCrypto.ToPhone, s));   // other direction
        Assert.Null(PhoneCrypto.Open(key, "fother", PhoneCrypto.ToPc, s));    // other family
        Assert.Null(PhoneCrypto.Open(PhoneCrypto.NewKey(), Family, PhoneCrypto.ToPc, s));
        var bytes = Convert.FromBase64String(s); bytes[20] ^= 1;
        Assert.Null(PhoneCrypto.Open(key, Family, PhoneCrypto.ToPc, Convert.ToBase64String(bytes))); // changed on the way
    }

    // Made with the phone app's code (WebCrypto AES-GCM) in Node: the two sides must understand each other.
    [Fact]
    public void OpensWhatTheBrowserSealed()
    {
        var key = PhoneCrypto.FromBase64Url(BrowserVector.Key);
        Assert.Equal(BrowserVector.Plain, PhoneCrypto.Open(key, BrowserVector.Family, PhoneCrypto.ToPc, BrowserVector.Sealed));
    }

    [Fact]
    public void Base64Url()
    {
        var b = Enumerable.Range(0, 32).Select(i => (byte)(i * 37)).ToArray();
        Assert.Equal(b, PhoneCrypto.FromBase64Url(PhoneCrypto.ToBase64Url(b)));
        Assert.DoesNotContain('=', PhoneCrypto.ToBase64Url(b));
    }
}

[Collection("data-dir")] // the list of seen messages is a file (seen.json)
public class PhoneChannelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-ch-" + Guid.NewGuid().ToString("N"));
    public PhoneChannelTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private const string Family = "fabc";
    private PhoneKeyFile _file = new(new(), new());
    private DateTime _now = new(2026, 11, 9, 15, 0, 0, DateTimeKind.Utc);
    private PhoneChannel Make() => new(Family, () => _file, f => _file = f(_file), () => _now);

    private string FromPhone(byte[] key, object body) =>
        new JsonObject { ["e"] = PhoneCrypto.Seal(key, Family, PhoneCrypto.ToPc, System.Text.Json.JsonSerializer.Serialize(body)) }.ToJsonString();

    private long Ms(DateTime t) => new DateTimeOffset(t).ToUnixTimeMilliseconds();

    [Fact]
    public void NewPhoneBindsToItsPendingKeyAndGetsSealedReplies()
    {
        var key = PhoneCrypto.NewKey();
        _file = _file with { Pending = new() { new PendingKey(PhoneCrypto.ToBase64Url(key), Ms(_now)) } };
        var ch = Make();
        var cmd = ch.Open("p1", FromPhone(key, new { type = "get-state", ts = Ms(_now), id = "a" }), out _);
        Assert.Equal("get-state", cmd!["type"]!.GetValue<string>());
        Assert.True(_file.Bound.ContainsKey("p1"));
        Assert.Empty(_file.Pending);

        var reply = JsonNode.Parse(ch.Seal("p1", new JsonObject { ["type"] = "state" })!)!.AsObject();
        Assert.Equal("p1", reply["to"]!.GetValue<string>());
        var inner = JsonNode.Parse(PhoneCrypto.Open(key, Family, PhoneCrypto.ToPhone, reply["e"]!.GetValue<string>())!)!;
        Assert.Equal("state", inner["type"]!.GetValue<string>());
        Assert.Null(ch.Seal("p-unknown", new JsonObject()));
    }

    [Fact]
    public void RefusesPlainOldReplayedAndForeignMessages()
    {
        var key = PhoneCrypto.NewKey();
        _file = _file with { Bound = new() { ["p1"] = PhoneCrypto.ToBase64Url(key) } };
        var ch = Make();
        Assert.Null(ch.Open("p1", "{\"type\":\"extra-time\",\"minutes\":60}", out var why1));
        Assert.Equal("not encrypted", why1);
        Assert.Null(ch.Open("p1", FromPhone(key, new { type = "x", ts = Ms(_now.AddMinutes(-10)), id = "b" }), out var why2));
        Assert.Equal("too old", why2);
        var once = FromPhone(key, new { type = "extra-time", ts = Ms(_now), id = "c" });
        Assert.NotNull(ch.Open("p1", once, out _));
        Assert.Null(ch.Open("p1", once, out var why3));
        Assert.Equal("replayed", why3);
        Assert.Null(ch.Open("p2", FromPhone(PhoneCrypto.NewKey(), new { type = "x", ts = Ms(_now), id = "d" }), out var why4));
        Assert.Equal("wrong key", why4);
        Assert.Null(ch.Open("p1", FromPhone(key, new { type = "x" }), out var why5));
        Assert.Equal("no time or id", why5);
    }

    private JsonObject? Answer(PhoneChannel ch, string from, string raw)
    {
        var handler = new CommandHandler(new SettingsStore(), () => new(), (_, _) => 0);
        var sealedReply = PhoneCommands.Answer(ch, handler, from, raw, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, new(), "test");
        return sealedReply == null ? null : JsonNode.Parse(sealedReply)!.AsObject();
    }

    [Fact]
    public void APairedPhoneWithAWrongClockIsToldSo()
    {
        var key = PhoneCrypto.NewKey();
        _file = _file with { Bound = new() { ["p1"] = PhoneCrypto.ToBase64Url(key) } };
        var envelope = Answer(Make(), "p1", FromPhone(key, new { type = "extra-time", childId = "kai", minutes = 30, reqId = 9, ts = Ms(_now.AddMinutes(-20)), id = "late" }));
        Assert.Equal("p1", envelope!["to"]!.GetValue<string>());
        var inner = JsonNode.Parse(PhoneCrypto.Open(key, Family, PhoneCrypto.ToPhone, envelope["e"]!.GetValue<string>())!)!;
        Assert.Equal("error", inner["type"]!.GetValue<string>());
        Assert.Equal("clock", inner["error"]!.GetValue<string>());
        Assert.Equal(9, inner["reqId"]!.GetValue<int>());
        Assert.False(string.IsNullOrEmpty(inner["id"]?.GetValue<string>())); // every PC message has an id for the phone's repeat check
    }

    [Fact]
    public void AStrangerWithAWrongClockGetsNothing()
    {
        var late = FromPhone(PhoneCrypto.NewKey(), new { type = "get-state", reqId = 1, ts = Ms(_now.AddMinutes(-20)), id = "x" });
        Assert.Null(Answer(Make(), "p9", late));
    }

    [Fact]
    public void AnAlertWhoseSendFailedComesBack()
    {
        var alerts = new Alerts();
        alerts.Raise(AlertKinds.TimeUp, "S-1");
        Assert.True(alerts.Reader.TryRead(out var a));
        alerts.Requeue(a!);
        Assert.True(alerts.Reader.TryRead(out var again));
        Assert.Equal(a, again);
    }

    [Fact]
    public void ExpiredPendingKeyIsNotAccepted()
    {
        var key = PhoneCrypto.NewKey();
        _file = _file with { Pending = new() { new PendingKey(PhoneCrypto.ToBase64Url(key), Ms(_now.AddHours(-25))) } };
        Assert.Null(Make().Open("p1", FromPhone(key, new { type = "get-state", ts = Ms(_now), id = "a" }), out _));
    }

    [Theory]
    [InlineData(9, true)]   // the pairing code shown on the PC is valid 10 minutes, as the relay and TESTING.md say
    [InlineData(11, false)]
    public void PendingKeyLivesTenMinutes(int minutesOld, bool accepted)
    {
        var key = PhoneCrypto.NewKey();
        _file = _file with { Pending = new() { new PendingKey(PhoneCrypto.ToBase64Url(key), Ms(_now.AddMinutes(-minutesOld))) } };
        var cmd = Make().Open("p1", FromPhone(key, new { type = "get-state", ts = Ms(_now), id = "a" }), out _);
        Assert.Equal(accepted, cmd != null);
    }
}