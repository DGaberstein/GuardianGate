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

    [Fact]
    public void NoAppTextIsSmallerThanTwelvePixels()
    {
        var css = File.ReadAllText(Repo("app", "src", "style.css"));
        foreach (Match m in Regex.Matches(css, @"font(?:-size)?:[^;}]*?(\d+(?:\.\d+)?)px"))
            Assert.True(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) >= 12, m.Value);
        // the edge colour of fields, switches and buttons in the app is the same as in the windows
        Assert.Contains("--edge:#76767c", css);
    }
}
