using System.Drawing;
using System.Windows.Forms;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

// The menus of the two GuardianGate icons beside the clock (TrayMenus): what they hold, what a click does, and that
// the picture run can draw one without opening it.
public class TrayMenuTests
{
    [Fact]
    public void TheParentsMenuSaysWhetherProtectionRunsAndOpensTheSettings()
    {
        var opened = 0;
        var (menu, state) = TrayMenus.Parent(() => opened++);
        using (menu)
        {
            Assert.False(menu.ShowImageMargin);
            Assert.Equal(3, menu.Items.Count);
            // the first line only tells: it cannot be chosen, and the icon's code writes the state into it
            Assert.Same(state, menu.Items[0]);
            Assert.False(state.Enabled);
            Assert.IsType<ToolStripSeparator>(menu.Items[1]);
            Assert.Equal(Txt.S("Open GuardianGate settings", "GuardianGate-Einstellungen öffnen"), menu.Items[2].Text);
            menu.Items[2].PerformClick();
            Assert.Equal(1, opened);
            state.PerformClick(); // nothing happens
            Assert.Equal(1, opened);
        }
        Assert.Equal(Txt.S("GuardianGate: protection is on", "GuardianGate: Der Schutz ist an"), TrayMenus.ParentLine(running: true));
        Assert.Equal(Txt.S("GuardianGate: protection is not running", "GuardianGate: Der Schutz läuft nicht"), TrayMenus.ParentLine(running: false));
        // Windows cuts an icon's text at 63 letters; both lines are shorter in both languages
        Assert.True(TrayMenus.ParentLine(true).Length <= 63 && TrayMenus.ParentLine(false).Length <= 63);
    }

    [Fact]
    public void TheChildsMenuShowsTheTimeLeftAndAsksForMore()
    {
        int shown = 0, asked = 0;
        using var menu = TrayMenus.Child(() => shown++, () => asked++);
        Assert.False(menu.ShowImageMargin);
        Assert.Equal(new[] { Txt.S("Time left", "Restzeit"), Txt.S("Ask for more time", "Mehr Zeit anfragen") }, menu.Items.Cast<ToolStripItem>().Select(i => i.Text));
        menu.Items[0].PerformClick();
        Assert.Equal((1, 0), (shown, asked));
        menu.Items[1].PerformClick();
        Assert.Equal((1, 1), (shown, asked));
        // the child's menu has no way to leave GuardianGate
        Assert.DoesNotContain(menu.Items.Cast<ToolStripItem>(), i => i.Text is "Exit" or "Quit" or "Beenden");
    }

    [Fact]
    public void AMenuIsDrawnIntoItsPictureWithoutBeingOpened()
    {
        var (menu, state) = TrayMenus.Parent(() => { });
        using (menu)
        {
            state.Text = TrayMenus.ParentLine(running: true);
            using var picture = TrayMenus.Picture(menu);
            Assert.False(menu.Visible);
            // as wide as its longest line and as high as its lines
            Assert.InRange(picture.Width, 180, 480);
            Assert.InRange(picture.Height, 60, 160);
            Assert.Equal(menu.GetPreferredSize(Size.Empty), picture.Size);
            // the look's dark panel, and letters on it
            int panel = 0, light = 0;
            for (var y = 0; y < picture.Height; y++)
                for (var x = 0; x < picture.Width; x++)
                {
                    var c = picture.GetPixel(x, y);
                    if (c.ToArgb() == Ui.Surface.ToArgb()) panel++;
                    else if (c.GetBrightness() > 0.5f) light++;
                }
            Assert.True(panel > picture.Width * picture.Height / 2, $"{panel} px of {picture.Width * picture.Height} are the panel");
            Assert.True(light > 100, $"{light} px of letters");
        }
    }
}
