using System.Drawing;
using System.Windows.Forms;
using Xunit;

namespace GuardianGate.Service.Tests;

// The child's window for screen readers and the Windows high-contrast setting.
public class AccessibilityTests
{
    private static string Source(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", file));

    [Theory]
    [InlineData(165, false, "2:45 min")] [InlineData(60, false, "1:00 min")] [InlineData(5, true, "0:05 Min.")]
    public void TheCountdownSaysItsUnit(int seconds, bool german, string expected) => Assert.Equal(expected, Txt.Countdown(seconds, german));

    [Fact]
    public void TheLineUnderTheCountdownStartsWithTheUnit()
    {
        Assert.StartsWith("min ", BlockScreen.CountdownLine(german: false));
        Assert.StartsWith("Min. ", BlockScreen.CountdownLine(german: true));
    }

    [Theory]
    [InlineData(25, false, "25 minutes left")] [InlineData(1, false, "1 minute left")] [InlineData(0, false, "No time left")]
    [InlineData(25, true, "Noch 25 Minuten")] [InlineData(1, true, "Noch 1 Minute")]
    public void TheTimeBarSaysHowMuchIsLeft(int minutes, bool german, string expected) => Assert.Equal(expected, Txt.MinutesLeft(minutes, german));

    [Fact]
    public void TheTimeBarHasANameAndAValue()
    {
        using var bar = new TimeBar(200);
        bar.Set(25, 120);
        Assert.False(string.IsNullOrEmpty(bar.AccessibleName));
        Assert.Equal(Txt.MinutesLeft(25), bar.AccessibleDescription);
        Assert.Equal(AccessibleRole.ProgressBar, bar.AccessibleRole);
    }

    [Fact]
    public void FieldsAndWarningsHaveNamesAndRoles()
    {
        var src = Source("ChildWindow.cs");
        Assert.Contains("_password.Box.AccessibleName", src);
        Assert.Contains("note.Box.AccessibleName", src);
        Assert.Contains("AccessibleRole = AccessibleRole.Alert", src);
    }

    [Fact]
    public void HighContrastUsesTheSystemColours()
    {
        Assert.Equal(SystemColors.Window, Ui.For(true, Color.Black, SystemColors.Window));
        Assert.Equal(Color.Black, Ui.For(false, Color.Black, SystemColors.Window));
        var palette = Source("RulesEditor.cs");
        foreach (var name in new[] { "Bg", "Surface", "Raised", "Fg", "Muted", "Accent", "Edge" })
            Assert.Matches($@"public static readonly Color {name} = For\(HighContrast,", palette);
    }
}
