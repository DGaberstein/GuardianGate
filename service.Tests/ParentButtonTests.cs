using System.Text.RegularExpressions;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

// "A parent is here" must read as something to press. As bold purple text it looked like a status line.
public class ParentButtonTests
{
    [Fact]
    public void AParentIsHereIsAFilledButton()
    {
        using var b = Look.ParentButton();
        Assert.False(b.Quiet); // filled at rest, not only under the mouse
        Assert.Equal(Ui.Panel, b.BackColor); // the dark panel every button has, with the dots on it
        Assert.True(Contrast.Ratio(b.ForeColor, b.BackColor) >= 4.5, $"{Contrast.Ratio(b.ForeColor, b.BackColor):0.00}");
        Assert.True(b.MinimumSize.Height >= 44); // as easy to hit as "Ask for more time"
    }

    [Fact]
    public void TheWindowAndTheNoticeUseTheSameButton()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "ChildWindow.cs"));
        Assert.True(Regex.Matches(source, @"= Look\.ParentButton\(\);").Count >= 2);
        Assert.DoesNotContain("Look.Link(", source);
    }
}
