using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;

namespace GuardianGate.Service;

// The GuardianGate mark: a shield made of glowing dots (like the big numbers), with the check mark left out
// of the dots, on a dark rounded tile with a soft violet light. One drawing for every size: the program icon,
// the tray, the window header and the phone app's icons.
public static class Logo
{
    // The mark keeps its own colours, written here and in Svg() below, and does not read them from the look
    // (DesignTokens): the icon files of the program and of the phone app are made from this drawing once
    // (--make-icons) and are part of the repository, so the mark must not change by itself when a token does.
    // Its purple is the look's accent (--accent); a test fails when the two differ, and the icons are then made
    // again. The tile is a little lighter than the page (--bg), so the mark can be seen on it.
    private static readonly Color Tile = Color.FromArgb(8, 8, 9);
    private static readonly Color Violet = Color.FromArgb(160, 118, 255);

    // The shield and the check in a 0..1 square.
    private static readonly PointF[] Shield =
    {
        new(0.50f, 0.07f), new(0.87f, 0.19f), new(0.87f, 0.46f), new(0.82f, 0.64f), new(0.70f, 0.79f),
        new(0.50f, 0.94f), new(0.30f, 0.79f), new(0.18f, 0.64f), new(0.13f, 0.46f), new(0.13f, 0.19f),
    };
    private static readonly PointF[] Check = { new(0.29f, 0.49f), new(0.44f, 0.65f), new(0.73f, 0.33f) };

    // Which dots are lit, for a grid of n by n. Big enough grids leave the check mark out of the dots.
    public static IEnumerable<(int Col, int Row)> Dots(int n)
    {
        // tested at 1000 times the size: the shape test does not work well on a 0..1 square
        using var shape = new GraphicsPath();
        shape.AddPolygon(Shield.Select(s => new PointF(s.X * 1000, s.Y * 1000)).ToArray());
        var withCheck = n >= 11;
        var gap = 0.62f / n;
        for (var row = 0; row < n; row++)
            for (var col = 0; col < n; col++)
            {
                var p = new PointF((col + 0.5f) / n, (row + 0.5f) / n);
                if (!shape.IsVisible(p.X * 1000, p.Y * 1000)) continue;
                if (withCheck && DistanceToCheck(p) < gap) continue;
                yield return (col, row);
            }
    }
    private static float DistanceToCheck(PointF p)
    {
        var best = float.MaxValue;
        for (var i = 0; i < Check.Length - 1; i++) best = Math.Min(best, Segment(p, Check[i], Check[i + 1]));
        return best;
    }

    private static float Segment(PointF p, PointF a, PointF b)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y;
        var t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / (dx * dx + dy * dy), 0f, 1f);
        float x = a.X + t * dx - p.X, y = a.Y + t * dy - p.Y;
        return MathF.Sqrt(x * x + y * y);
    }

    private static int GridFor(float size) => size <= 20 ? 7 : size <= 34 ? 9 : size <= 72 ? 13 : 17;

    public static void Draw(Graphics g, RectangleF r, bool tile = true)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var size = Math.Min(r.Width, r.Height);
        if (tile)
        {
            using var path = Rounded(r, size * 0.24f);
            using (var b = new SolidBrush(Tile)) g.FillPath(b, path);
            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            Glow(g, new RectangleF(r.X - size * 0.3f, r.Y - size * 0.35f, size * 1.0f, size * 0.9f), Violet, 0.30f);
            
            g.Restore(state);
            if (size >= 32) using (var edge = new Pen(Color.FromArgb(46, 255, 255, 255), Math.Max(1f, size / 160f))) g.DrawPath(edge, path);
        }
        var n = GridFor(size);
        var cell = size / n;
        var dot = cell * (size <= 20 ? 0.78f : 0.62f);
        using var lit = new SolidBrush(Color.White);
        using var halo = new SolidBrush(Color.FromArgb(size <= 20 ? 0 : 60, 235, 225, 255));
        foreach (var (col, row) in Dots(n))
        {
            var cx = r.X + (col + 0.5f) * cell;
            var cy = r.Y + (row + 0.5f) * cell;
            if (halo.Color.A > 0) g.FillEllipse(halo, cx - dot * 0.95f, cy - dot * 0.95f, dot * 1.9f, dot * 1.9f);
            g.FillEllipse(lit, cx - dot / 2f, cy - dot / 2f, dot, dot);
        }
    }

    public static Bitmap Picture(int size, bool tile = true)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        Draw(g, new RectangleF(0, 0, size, size), tile);
        return bmp;
    }

    private static Icon? _icon;

    // The tray and window icon.
    public static Icon Icon
    {
        get
        {
            if (_icon != null) return _icon;
            try
            {
                using var s = typeof(Logo).Assembly.GetManifestResourceStream("GuardianGate.icon.ico");
                if (s != null) return _icon = new Icon(s);
            }
            catch (Exception) { }
            using var bmp = Picture(32);
            return _icon = System.Drawing.Icon.FromHandle(bmp.GetHicon());
        }
    }

    // Writes the icon files: icon.ico for the program, PNGs and an SVG for the phone app.
    public static void WriteFiles(string serviceDir, string appPublicDir)
    {
        File.WriteAllBytes(Path.Combine(serviceDir, "icon.ico"), Ico(new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 }));
        foreach (var size in new[] { 180, 192, 512 })
        {
            using var bmp = Picture(size);
            bmp.Save(Path.Combine(appPublicDir, $"icon-{size}.png"), ImageFormat.Png);
        }
        File.WriteAllText(Path.Combine(appPublicDir, "icon.svg"), Svg(), new UTF8Encoding(false));
        if (Environment.GetEnvironmentVariable("GG_ICON_GRID") is string f) File.WriteAllText(f, Grid(9) + "\n" + Grid(13) + "\n" + Grid(17));
    }

    // A Windows icon with a PNG picture for each size (the format Windows Vista and later read).
    private static byte[] Ico(int[] sizes)
    {
        // 256: PNG; smaller: a classic 32-bit bitmap, which every part of Windows reads
        var pngs = sizes.Select(s => s >= 256 ? Png(s) : Dib(s)).ToList();
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        var offset = 6 + 16 * sizes.Length;
        for (var i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(pngs[i].Length); w.Write(offset);
            offset += pngs[i].Length;
        }
        foreach (var p in pngs) w.Write(p);
        return ms.ToArray();
    }

    private static byte[] Png(int size) { using var b = Picture(size); using var m = new MemoryStream(); b.Save(m, ImageFormat.Png); return m.ToArray(); }

    private static byte[] Dib(int size)
    {
        using var b = Picture(size);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(40); w.Write(size); w.Write(size * 2); w.Write((short)1); w.Write((short)32); w.Write(0);
        var mask = ((size + 31) / 32) * 4 * size;
        w.Write(size * size * 4 + mask); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (var y = size - 1; y >= 0; y--)
            for (var x = 0; x < size; x++) { var c = b.GetPixel(x, y); w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A); }
        w.Write(new byte[mask]); // the alpha channel above does the transparency
        return ms.ToArray();
    }

    public static string Grid(int n)
    {
        var lit = Dots(n).ToHashSet();
        var sb = new StringBuilder();
        for (var r = 0; r < n; r++) { for (var c = 0; c < n; c++) sb.Append(lit.Contains((c, r)) ? '#' : '.'); sb.Append('\n'); }
        return sb.ToString();
    }

    private static string Svg()
    {
        string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        const int n = 17; const float size = 512f; var cell = size / n; var dot = cell * 0.62f;
        var sb = new StringBuilder();
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 512 512\">");
        sb.Append("<defs><radialGradient id=\"a\" cx=\".3\" cy=\".25\" r=\".7\"><stop offset=\"0\" stop-color=\"#a076ff\" stop-opacity=\".3\"/><stop offset=\"1\" stop-color=\"#a076ff\" stop-opacity=\"0\"/></radialGradient>");
        sb.Append("<radialGradient id=\"b\" cx=\".8\" cy=\".8\" r=\".5\"><stop offset=\"0\" stop-color=\"#a076ff\" stop-opacity=\"0\"/><stop offset=\"1\" stop-color=\"#d674ff\" stop-opacity=\"0\"/></radialGradient>");
        sb.Append("<filter id=\"g\"><feGaussianBlur stdDeviation=\"5\"/></filter></defs>");
        sb.Append("<rect width=\"512\" height=\"512\" rx=\"123\" fill=\"#080809\"/><rect width=\"512\" height=\"512\" rx=\"123\" fill=\"url(#a)\"/><rect width=\"512\" height=\"512\" rx=\"123\" fill=\"url(#b)\"/>");
        var circles = new StringBuilder();
        foreach (var (col, row) in Dots(n))
            circles.Append($"<circle cx=\"{F((col + 0.5f) * cell)}\" cy=\"{F((row + 0.5f) * cell)}\" r=\"{F(dot / 2)}\"/>");
        sb.Append($"<g fill=\"#ffffff\" opacity=\".35\" filter=\"url(#g)\">{circles}</g><g fill=\"#fff\">{circles}</g></svg>");
        return sb.ToString();
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static void Glow(Graphics g, RectangleF e, Color c, float strength)
    {
        using var p = new GraphicsPath();
        p.AddEllipse(e);
        using var brush = new PathGradientBrush(p) { CenterColor = Color.FromArgb((int)(255 * strength), c), SurroundColors = new[] { Color.FromArgb(0, c) } };
        g.FillEllipse(brush, e);
    }
}
