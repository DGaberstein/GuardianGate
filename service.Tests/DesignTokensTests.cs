using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace GuardianGate.Service.Tests;

// The native windows take their colours and sizes from DesignTokens, which tools/design-sync.mjs makes from
// design/gg.css. These tests read the stylesheet itself, so a token changed there and not carried over is found.
public class DesignTokensTests
{
    // The custom properties of the stylesheet's :root rule: the name without its two dashes, and the value.
    private static readonly Dictionary<string, string> Css = ReadTokens();

    private static Dictionary<string, string> ReadTokens()
    {
        var css = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "design", "gg.css"));
        css = Regex.Replace(css, @"/\*.*?\*/", "", RegexOptions.Singleline);
        var root = Regex.Match(css, @":root\s*\{([^}]*)\}");
        Assert.True(root.Success, "design/gg.css has a :root rule");
        return Regex.Matches(root.Groups[1].Value, @"--([\w-]+)\s*:\s*([^;]+);")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.Trim());
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    // "#060607"
    private static Color Hex(string token)
    {
        var m = Regex.Match(Css[token], "^#([0-9a-fA-F]{2})([0-9a-fA-F]{2})([0-9a-fA-F]{2})$");
        Assert.True(m.Success, $"--{token} is written as #rrggbb");
        return Color.FromArgb(Convert.ToInt32(m.Groups[1].Value, 16), Convert.ToInt32(m.Groups[2].Value, 16), Convert.ToInt32(m.Groups[3].Value, 16));
    }

    // "rgba(255, 255, 255, .1)": white, and how strong it is from 0 to 255
    private static int Strength(string token)
    {
        var m = Regex.Match(Css[token], @"^rgba\(\s*255\s*,\s*255\s*,\s*255\s*,\s*([\d.]+)\s*\)$");
        Assert.True(m.Success, $"--{token} is white with a strength");
        return (int)Math.Round(Number(m.Groups[1].Value) * 255, MidpointRounding.AwayFromZero);
    }

    // "22px"
    private static int Pixels(string token)
    {
        var m = Regex.Match(Css[token], @"^(\d+)px$");
        Assert.True(m.Success, $"--{token} is a whole number of px");
        return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    // ".15s" or "280ms"
    private static int Milliseconds(string token)
    {
        var m = Regex.Match(Css[token], @"^([\d.]+)(ms|s)$");
        Assert.True(m.Success, $"--{token} is a time");
        return (int)Math.Round(Number(m.Groups[1].Value) * (m.Groups[2].Value == "s" ? 1000 : 1), MidpointRounding.AwayFromZero);
    }

    // The families of a font list in their order, without the generic names.
    private static string[] Families(string token) => Css[token].Split(',')
        .Select(f => f.Trim().Trim('"', '\''))
        .Where(f => f is not ("system-ui" or "sans-serif" or "ui-monospace" or "monospace"))
        .ToArray();

    [Fact]
    public void EveryColourIsTheStylesheets()
    {
        var colours = new (string Token, Color Value)[]
        {
            ("bg", DesignTokens.Bg), ("surface", DesignTokens.Surface), ("raised", DesignTokens.Raised), ("raised-hi", DesignTokens.RaisedHi),
            ("deep", DesignTokens.Deep), ("screen", DesignTokens.Screen), ("ink", DesignTokens.Ink), ("text", DesignTokens.Text),
            ("soft", DesignTokens.Soft), ("accent", DesignTokens.Accent), ("accent-hi", DesignTokens.AccentHi), ("good", DesignTokens.Good),
            ("warm", DesignTokens.Warm), ("bad", DesignTokens.Bad), ("edge", DesignTokens.Edge), ("edge-hi", DesignTokens.EdgeHi),
        };
        foreach (var (token, value) in colours)
            Assert.True(Hex(token).ToArgb() == value.ToArgb(), $"--{token} is {Css[token]}, DesignTokens has #{value.R:x2}{value.G:x2}{value.B:x2}");
        // every colour field of DesignTokens is in the list above
        var fields = typeof(DesignTokens).GetFields().Where(f => f.FieldType == typeof(Color)).Select(f => f.Name).ToArray();
        Assert.Equal(colours.Length, fields.Length);
    }

    private static void Same(string token, int stylesheet, int made) =>
        Assert.True(stylesheet == made, $"--{token} gives {stylesheet} in design/gg.css, DesignTokens has {made}");

    [Fact]
    public void TheLinesAreWhiteAtTheStylesheetsStrengths()
    {
        Same("line", Strength("line"), DesignTokens.LineAlpha);
        Same("line2", Strength("line2"), DesignTokens.Line2Alpha);
        Same("line3", Strength("line3"), DesignTokens.Line3Alpha);
        // a stronger line is never fainter than a weaker one
        Assert.True(Strength("line") < Strength("line2") && Strength("line2") < Strength("line3"));
    }

    [Fact]
    public void SizesAndSpeedsAreTheStylesheets()
    {
        Same("grid", Pixels("grid"), DesignTokens.Grid);
        Same("r", Pixels("r"), DesignTokens.Radius);
        Same("r-lg", Pixels("r-lg"), DesignTokens.RadiusLarge);
        Same("speed", Milliseconds("speed"), DesignTokens.SpeedMs);
        Same("sweep", Milliseconds("sweep"), DesignTokens.SweepMs);
        Same("sweep-steps", int.Parse(Css["sweep-steps"], CultureInfo.InvariantCulture), DesignTokens.SweepSteps);
        // every number of DesignTokens is compared here or with the lines
        Assert.Equal(9, typeof(DesignTokens).GetFields().Count(f => f.IsLiteral && f.FieldType == typeof(int)));
    }

    [Fact]
    public void TheFontListsAreTheStylesheetsFamilies()
    {
        Assert.Equal(Families("body"), DesignTokens.BodyFonts);
        Assert.Equal(Families("mono"), DesignTokens.MonoFonts);
        // the website's font first, then fonts every Windows PC has
        Assert.Equal("Atkinson Hyperlegible Next", DesignTokens.BodyFonts[0]);
        Assert.Contains("Segoe UI", DesignTokens.BodyFonts);
        Assert.Contains("Consolas", DesignTokens.MonoFonts);
    }
}
