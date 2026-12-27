using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace GuardianGate.Service.Tests;

// Fields, switches and buttons can be seen, not only the text: WCAG 1.4.11 asks 3:1 for edges, 4.5:1 for text.
public class ContrastTests
{
    private static string Repo(params string[] parts) =>
        Path.Combine(new[] { AppContext.BaseDirectory, "..", "..", "..", ".." }.Concat(parts).ToArray());

    [Fact]
    public void TheRatioIsTheWcagOne()
    {
        Assert.Equal(21, Contrast.Ratio(Color.Black, Color.White), 1);
        Assert.Equal(1, Contrast.Ratio(Ui.Surface, Ui.Surface), 3);
        Assert.Equal(Contrast.Ratio(Ui.Fg, Ui.Bg), Contrast.Ratio(Ui.Bg, Ui.Fg), 6);
    }

    [Fact]
    public void EdgesOfFieldsSwitchesAndButtonsStandOut()
    {
        foreach (var behind in new[] { Ui.Bg, Ui.Surface, Ui.Raised })
            Assert.True(Contrast.Ratio(Ui.Edge, behind) >= 3, $"edge on {behind}: {Contrast.Ratio(Ui.Edge, behind):0.00}");
        Assert.True(Contrast.Ratio(Ui.EdgeHover, Ui.Surface) >= Contrast.Ratio(Ui.Edge, Ui.Surface));
    }

    [Fact]
    public void DangerButtonsHaveDarkReadableText()
    {
        Assert.True(Contrast.Ratio(Ui.OnDanger, Ui.Danger) >= 4.5, $"{Contrast.Ratio(Ui.OnDanger, Ui.Danger):0.00}");
        Assert.DoesNotContain("ForeColor = Color.White", File.ReadAllText(Repo("service", "InApp.cs")));
    }

    [Fact]
    public void TextColoursStillPass()
    {
        Assert.True(Contrast.Ratio(Ui.Fg, Ui.Surface) >= 4.5);
        Assert.True(Contrast.Ratio(Ui.Muted, Ui.Surface) >= 4.5);
        Assert.True(Contrast.Ratio(Ui.Accent, Ui.Surface) >= 4.5);
    }

    [Fact]
    public void NoWindowTextIsSmallerThanNinePoints()
    {
        foreach (var file in Directory.GetFiles(Repo("service"), "*.cs"))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\b(?:Mono|Body|Display|Font)\((\d+(?:\.\d+)?)f"))
                Assert.True(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) >= 9, $"{Path.GetFileName(file)}: {m.Value}");
    }

    // The app's look is design/gg.css (the website's); app/src/style.css only lays the app out. Sizes are written
    // in rem (16 px) or px, and a size taken from a token (--t-xs, --t-md) counts with the token's value.
    [Fact]
    public void NoAppTextIsSmallerThanTwelvePixels()
    {
        static string Bare(string css) => Regex.Replace(css, @"/\*.*?\*/", "", RegexOptions.Singleline);
        var look = Bare(File.ReadAllText(Repo("design", "gg.css")));
        var layout = Bare(File.ReadAllText(Repo("app", "src", "style.css")));
        var tokens = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(look, @"--([\w-]+):\s*([^;{}]+);")) tokens.TryAdd(m.Groups[1].Value, m.Groups[2].Value.Trim());

        var found = 0;
        foreach (var css in new[] { look, layout })
            foreach (Match m in Regex.Matches(css, @"(?<![\w-])font(?:-size)?\s*:\s*([^;}]+)"))
            {
                var value = Regex.Replace(m.Groups[1].Value, @"var\(--([\w-]+)\)", v => tokens.GetValueOrDefault(v.Groups[1].Value, ""));
                if (value.Trim() == "inherit") continue;
                // the first size of the value: the size of a font shorthand, the smallest size of a clamp()
                var size = Regex.Match(value, @"(\d*\.?\d+)(rem|px)\b");
                Assert.True(size.Success, $"{m.Value}: the size is written in rem or px");
                var px = double.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture) * (size.Groups[2].Value == "rem" ? 16 : 1);
                Assert.True(px >= 12, $"{m.Value}: {px} px");
                found++;
            }
        Assert.True(found > 40, $"the sizes were found ({found})");
        // the edge colour of fields and switches in the app is the same as in the windows
        Assert.Contains("--edge: #76767c", look);
        Assert.Equal(Ui.Edge.ToArgb(), ColorTranslator.FromHtml(tokens["edge"]).ToArgb());
    }
}
