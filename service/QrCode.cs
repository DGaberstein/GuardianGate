using System.Text;

namespace GuardianGate.Service;

// A QR code for the pairing link (byte mode, error correction level M, versions 1 to 20).
// Follows ISO/IEC 18004; the structure mirrors Project Nayuki's reference QR Code generator.
public sealed class QrCode
{
    public const int MaxVersion = 20;
    // Level M, by version (index 0 unused).
    private static readonly int[] EccPerBlock = { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26 };
    private static readonly int[] Blocks = { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16 };
    private const int FormatBitsM = 0;

    public int Version { get; }
    public int Size { get; }
    public int Mask { get; private set; }
    private readonly bool[,] _modules;    // [y, x], true = dark
    private readonly bool[,] _isFunction; // finder, timing, alignment, format and version areas

    public bool this[int x, int y] => _modules[y, x];
    internal bool IsFunction(int x, int y) => _isFunction[y, x];

    public static QrCode EncodeText(string text) => EncodeBytes(Encoding.UTF8.GetBytes(text));

    public static QrCode EncodeBytes(byte[] data)
    {
        int version = 1;
        for (; ; version++)
        {
            if (version > MaxVersion) throw new ArgumentException("Too long for a QR code here", nameof(data));
            if (4 + CountBits(version) + data.Length * 8 <= DataCodewords(version) * 8) break;
        }
        var bits = new List<bool>();
        Append(bits, 0b0100, 4);                       // byte mode
        Append(bits, data.Length, CountBits(version));
        foreach (var b in data) Append(bits, b, 8);
        var capacity = DataCodewords(version) * 8;
        Append(bits, 0, Math.Min(4, capacity - bits.Count)); // terminator
        Append(bits, 0, (8 - bits.Count % 8) % 8);
        for (var pad = 0xEC; bits.Count < capacity; pad ^= 0xEC ^ 0x11) Append(bits, pad, 8);
        var codewords = new byte[bits.Count / 8];
        for (var i = 0; i < bits.Count; i++) if (bits[i]) codewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));
        return new QrCode(version, codewords);
    }

    private static int CountBits(int version) => version < 10 ? 8 : 16;

    private static void Append(List<bool> bits, int value, int length)
    {
        for (var i = length - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
    }

    private QrCode(int version, byte[] dataCodewords)
    {
        Version = version;
        Size = version * 4 + 17;
        _modules = new bool[Size, Size];
        _isFunction = new bool[Size, Size];
        DrawFunctionPatterns();
        DrawCodewords(AddEccAndInterleave(dataCodewords));

        // Pick the mask with the lowest penalty (it only affects how easily a camera reads it).
        int best = 0, bestPenalty = int.MaxValue;
        for (var m = 0; m < 8; m++)
        {
            ApplyMask(m); DrawFormatBits(m);
            var p = Penalty();
            if (p < bestPenalty) { best = m; bestPenalty = p; }
            ApplyMask(m); // undo (XOR)
        }
        Mask = best;
        ApplyMask(best); DrawFormatBits(best);
    }

    // ---------- layout ----------

    internal static int RawDataModules(int ver)
    {
        var result = (16 * ver + 128) * ver + 64;
        if (ver >= 2)
        {
            var align = ver / 7 + 2;
            result -= (25 * align - 10) * align - 55;
            if (ver >= 7) result -= 36;
        }
        return result;
    }

    internal static int DataCodewords(int ver) => RawDataModules(ver) / 8 - EccPerBlock[ver] * Blocks[ver];
    internal static int EccLength(int ver) => EccPerBlock[ver];
    internal static int BlockCount(int ver) => Blocks[ver];

    internal static int[] AlignmentPositions(int ver)
    {
        if (ver == 1) return Array.Empty<int>();
        var count = ver / 7 + 2;
        var step = (ver * 8 + count * 3 + 5) / (count * 4 - 4) * 2;
        var result = new int[count];
        result[0] = 6;
        for (int i = count - 1, pos = ver * 4 + 17 - 7; i >= 1; i--, pos -= step) result[i] = pos;
        return result;
    }

    private void Set(int x, int y, bool dark) { _modules[y, x] = dark; _isFunction[y, x] = true; }

    private void DrawFunctionPatterns()
    {
        for (var i = 0; i < Size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        Finder(3, 3); Finder(Size - 4, 3); Finder(3, Size - 4);
        var pos = AlignmentPositions(Version);
        for (var i = 0; i < pos.Length; i++)
            for (var j = 0; j < pos.Length; j++)
                if (!(i == 0 && j == 0 || i == 0 && j == pos.Length - 1 || i == pos.Length - 1 && j == 0)) Alignment(pos[i], pos[j]);
        DrawFormatBits(0); // reserves the area; drawn for real once the mask is chosen
        DrawVersion();
    }

    private void Finder(int x, int y)
    {
        for (var dy = -4; dy <= 4; dy++)
            for (var dx = -4; dx <= 4; dx++)
            {
                int xx = x + dx, yy = y + dy;
                if (xx < 0 || xx >= Size || yy < 0 || yy >= Size) continue;
                var d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                Set(xx, yy, d != 2 && d != 4);
            }
    }

    private void Alignment(int x, int y)
    {
        for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++) Set(x + dx, y + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
    }

    internal static int FormatBits(int mask)
    {
        var data = FormatBitsM << 3 | mask;
        var rem = data;
        for (var i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        return (data << 10 | rem) ^ 0x5412;
    }

    private static bool Bit(int x, int i) => ((x >> i) & 1) != 0;

    private void DrawFormatBits(int mask)
    {
        var bits = FormatBits(mask);
        for (var i = 0; i <= 5; i++) Set(8, i, Bit(bits, i));
        Set(8, 7, Bit(bits, 6)); Set(8, 8, Bit(bits, 7)); Set(7, 8, Bit(bits, 8));
        for (var i = 9; i < 15; i++) Set(14 - i, 8, Bit(bits, i));
        for (var i = 0; i < 8; i++) Set(Size - 1 - i, 8, Bit(bits, i));
        for (var i = 8; i < 15; i++) Set(8, Size - 15 + i, Bit(bits, i));
        Set(8, Size - 8, true); // always dark
    }

    internal static int VersionBits(int version)
    {
        var rem = version;
        for (var i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
        return version << 12 | rem;
    }

    private void DrawVersion()
    {
        if (Version < 7) return;
        var bits = VersionBits(Version);
        for (var i = 0; i < 18; i++)
        {
            var bit = Bit(bits, i);
            int a = Size - 11 + i % 3, b = i / 3;
            Set(a, b, bit); Set(b, a, bit);
        }
    }

    // ---------- data ----------

    private byte[] AddEccAndInterleave(byte[] data)
    {
        int blocks = Blocks[Version], eccLen = EccPerBlock[Version], raw = RawDataModules(Version) / 8;
        int shortBlocks = blocks - raw % blocks, shortLen = raw / blocks;
        var divisor = ReedSolomon.Divisor(eccLen);
        var all = new List<byte[]>();
        for (int i = 0, k = 0; i < blocks; i++)
        {
            var len = shortLen - eccLen + (i < shortBlocks ? 0 : 1);
            var dat = data.AsSpan(k, len).ToArray();
            k += len;
            var block = new byte[shortLen + 1];
            dat.CopyTo(block, 0);
            ReedSolomon.Remainder(dat, divisor).CopyTo(block, block.Length - eccLen);
            all.Add(block);
        }
        var result = new byte[raw];
        for (int i = 0, k = 0; i < all[0].Length; i++)
            for (var j = 0; j < all.Count; j++)
                if (i != shortLen - eccLen || j >= shortBlocks) result[k++] = all[j][i];
        return result;
    }

    // Order in which data modules are filled: two columns at a time, right to left, zigzagging up and down.
    internal IEnumerable<(int X, int Y)> DataModuleOrder()
    {
        for (var right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (var vert = 0; vert < Size; vert++)
                for (var j = 0; j < 2; j++)
                {
                    var x = right - j;
                    var upward = ((right + 1) & 2) == 0;
                    var y = upward ? Size - 1 - vert : vert;
                    if (!_isFunction[y, x]) yield return (x, y);
                }
        }
    }

    private void DrawCodewords(byte[] data)
    {
        var i = 0;
        foreach (var (x, y) in DataModuleOrder())
        {
            if (i < data.Length * 8) _modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
            i++;
        }
    }

    internal static bool MaskBit(int mask, int x, int y) => mask switch
    {
        0 => (x + y) % 2 == 0,
        1 => y % 2 == 0,
        2 => x % 3 == 0,
        3 => (x + y) % 3 == 0,
        4 => (x / 3 + y / 2) % 2 == 0,
        5 => x * y % 2 + x * y % 3 == 0,
        6 => (x * y % 2 + x * y % 3) % 2 == 0,
        _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
    };

    private void ApplyMask(int mask)
    {
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
                if (!_isFunction[y, x] && MaskBit(mask, x, y)) _modules[y, x] = !_modules[y, x];
    }

    // Long runs, 2x2 blocks and an uneven dark/light balance (the finder-look-alike rule is left out).
    private int Penalty()
    {
        var result = 0;
        for (var pass = 0; pass < 2; pass++)
            for (var a = 0; a < Size; a++)
            {
                var run = 1;
                for (var b = 1; b < Size; b++)
                {
                    bool cur = pass == 0 ? _modules[a, b] : _modules[b, a], prev = pass == 0 ? _modules[a, b - 1] : _modules[b - 1, a];
                    if (cur == prev) { run++; if (run == 5) result += 3; else if (run > 5) result++; }
                    else run = 1;
                }
            }
        for (var y = 0; y < Size - 1; y++)
            for (var x = 0; x < Size - 1; x++)
            {
                var c = _modules[y, x];
                if (c == _modules[y, x + 1] && c == _modules[y + 1, x] && c == _modules[y + 1, x + 1]) result += 3;
            }
        var dark = 0;
        foreach (var m in _modules) if (m) dark++;
        var total = Size * Size;
        var k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
        return result + k * 10;
    }

    // Two rows per text line with half blocks, so the code stays square in a console.
    public string ToConsoleText()
    {
        var sb = new StringBuilder();
        const int border = 2;
        bool Dark(int x, int y) => x >= 0 && y >= 0 && x < Size && y < Size && _modules[y, x];
        for (var y = -border; y < Size + border; y += 2)
        {
            for (var x = -border; x < Size + border; x++)
            {
                bool top = Dark(x, y), bottom = Dark(x, y + 1);
                // Light text on a dark console: print the light modules.
                sb.Append((!top, !bottom) switch { (true, true) => '█', (true, false) => '▀', (false, true) => '▄', _ => ' ' });
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }
}

internal static class ReedSolomon
{
    public static byte Multiply(int x, int y)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    public static byte[] Divisor(int degree)
    {
        var result = new byte[degree];
        result[degree - 1] = 1;
        var root = 1;
        for (var i = 0; i < degree; i++)
        {
            for (var j = 0; j < result.Length; j++)
            {
                result[j] = Multiply(result[j], root);
                if (j + 1 < result.Length) result[j] ^= result[j + 1];
            }
            root = Multiply(root, 0x02);
        }
        return result;
    }

    public static byte[] Remainder(byte[] data, byte[] divisor)
    {
        var result = new byte[divisor.Length];
        foreach (var b in data)
        {
            var factor = b ^ result[0];
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;
            for (var i = 0; i < result.Length; i++) result[i] ^= Multiply(divisor[i], factor);
        }
        return result;
    }
}
