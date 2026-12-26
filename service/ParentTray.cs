using System.Diagnostics;
using System.Drawing;
using System.Text.Json.Nodes;
using System.Windows.Forms;

namespace GuardianGate.Service;

// The GuardianGate icon next to the clock for everyone who is not a child (parents, other accounts): it shows
// that protection is on and opens the settings. In a child's session the child window has its own icon,
// so this one goes away there.
public static class ParentTray
{
    public static int Run()
    {
        using var single = new Mutex(true, @"Local\GuardianGate.Tray", out var first);
        if (!first) return 0;
        var ui = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.DpiUnawareGdiScaled);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TrayApp());
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        return 0;
    }

    private sealed class TrayApp : ApplicationContext
    {
        private readonly NotifyIcon _icon = new() { Icon = Logo.Icon, Text = "GuardianGate", Visible = true };
        private readonly ServiceLink _service = new();
        private readonly System.Windows.Forms.Timer _poll = new() { Interval = 30000 };
        private readonly ToolStripMenuItem _state = new("GuardianGate") { Enabled = false };

        public TrayApp()
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false }; // no line of it has a sign or a tick
            MenuLook.Apply(menu);
            menu.Items.Add(_state);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Txt.S("Open GuardianGate settings", "GuardianGate-Einstellungen öffnen"), null, (_, _) => OpenSettings());
            _icon.ContextMenuStrip = menu;
            _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenSettings(); };
            _poll.Tick += (_, _) => Check();
            _poll.Start();
            Check();
        }

        private async void Check()
        {
            var reply = await _service.Send(new JsonObject { ["type"] = "status" });
            if (reply?["linked"]?.GetValue<bool>() == true) { Quit(); return; } // a child: their own window shows the icon
            var on = reply != null;
            var text = on ? Txt.S("GuardianGate: protection is on", "GuardianGate: Der Schutz ist an")
                          : Txt.S("GuardianGate: protection is not running", "GuardianGate: Der Schutz läuft nicht");
            _icon.Text = text.Length > 63 ? text[..63] : text;
            _state.Text = text;
        }

        // The settings ask for the administrator's password themselves (Windows prompt).
        private static void OpenSettings()
        {
            try { Process.Start(new ProcessStartInfo(SetupActions.InstalledExe, "--settings") { UseShellExecute = true }); }
            catch (Exception) { } // the prompt was cancelled
        }

        private void Quit()
        {
            _poll.Stop();
            _icon.Visible = false;
            _icon.Dispose();
            _service.Dispose();
            ExitThread();
        }
    }
}
