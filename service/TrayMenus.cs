using System.Drawing;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The menus of the two GuardianGate icons beside the clock: the one every account that is no child gets
// (ParentTray) and the child's (ChildApp). Both icons and the picture run make their menu here, so a picture in
// docs/screens shows the menu a person gets, with the look every menu has (MenuLook).
internal static class TrayMenus
{
    // What the parent's icon and the first line of its menu say.
    public static string ParentLine(bool running) => running
        ? Txt.S("GuardianGate: protection is on", "GuardianGate: Der Schutz ist an")
        : Txt.S("GuardianGate: protection is not running", "GuardianGate: Der Schutz läuft nicht");

    // The parent's menu: a line that only says whether protection runs (the icon's code keeps it up to date), and
    // the way into the settings.
    public static (ContextMenuStrip Menu, ToolStripMenuItem State) Parent(Action openSettings)
    {
        var state = new ToolStripMenuItem("GuardianGate") { Enabled = false };
        var menu = new ContextMenuStrip { ShowImageMargin = false }; // no line of it has a sign or a tick
        MenuLook.Apply(menu);
        menu.Items.Add(state);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Txt.S("Open GuardianGate settings", "GuardianGate-Einstellungen öffnen"), null, (_, _) => openSettings());
        return (menu, state);
    }

    // The child's menu: the window with the time left, and the request for more time.
    public static ContextMenuStrip Child(Action showStatus, Action askForMore)
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false }; // no line of it has a sign or a tick
        MenuLook.Apply(menu);
        menu.Items.Add(Txt.S("Time left", "Restzeit"), null, (_, _) => showStatus());
        menu.Items.Add(Txt.S("Ask for more time", "Mehr Zeit anfragen"), null, (_, _) => askForMore());
        return menu;
    }

    // A menu as it is drawn when it opens, without opening it: nothing shows on the desktop.
    public static Bitmap Picture(ContextMenuStrip menu)
    {
        menu.PerformLayout();
        var size = menu.GetPreferredSize(Size.Empty);
        menu.Size = size;
        var picture = new Bitmap(size.Width, size.Height);
        menu.DrawToBitmap(picture, new Rectangle(Point.Empty, size));
        return picture;
    }
}
