using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class DotFontTests
{
    [Theory]
    [InlineData("KAI", true)] [InlineData("Hi Kai", true)] [InlineData("Jürgen", true)] [InlineData("Straße", true)] [InlineData("Tom & Anna", true)]
    [InlineData("Zoé", false)] [InlineData("Алёна", false)] [InlineData("李", false)]
    public void TheDotFontDrawsOnlyLettersItHas(string text, bool canDraw) => Assert.Equal(canDraw, DotFont.CanDraw(text));

    [Fact]
    public void FreeTextLabelsShowTheAmpersand()
    {
        Assert.False(Look.Label("Tom & Anna", 10f, System.Drawing.Color.White).UseMnemonic);
        Assert.False(Ui.Text("Tom & Anna").UseMnemonic);
        Assert.False(new DotLabel { Text = "Tom & Anna" }.UseMnemonic);
    }
}
