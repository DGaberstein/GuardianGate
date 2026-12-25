using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace GuardianGate.Service;

// When something goes wrong, GuardianGate writes a short problem report: version, Windows version, where it
// happened and the error. No passwords, rules or names: the user's name, the PC's name and the profile folder
// are replaced before anything is written. The parent can copy it and open an issue on GitHub.
public static class CrashLog
{
    public const string IssueUrl = "https://github.com/DGaberstein/GuardianGate/issues/new/choose";
    private const int Keep = 10;
    private static string _role = "app";
    private static bool _showDialog;
    private static int _showing;

    // The service writes into its protected folder; the windows (running as the signed-in user) into the user's own.
    public static string ServiceDir => Path.Combine(ProtectedFolder.Dir, "crash");
    public static string UserDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GuardianGate", "crash");

    // role: what this process is ("service", "settings", "child window", ...). showDialog: the screens a parent uses
    // show the report at once; the child's window and the service only write it.
    public static void Install(string role, bool showDialog)
    {
        _role = role;
        _showDialog = showDialog;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Write(ex, "unhandled"); };
        TaskScheduler.UnobservedTaskException += (_, e) => { Write(e.Exception, "background task"); e.SetObserved(); };
        if (role == "service" || role == "command line") return;
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            var path = Write(e.Exception, "window");
            if (_showDialog && path != null) Show(path);
        };
    }

    // Returns the file it wrote, or null when even that failed.
    public static string? Write(Exception ex, string where)
    {
        try
        {
            var dir = _role == "service" ? ServiceDir : UserDir;
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"crash-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Environment.ProcessId}.txt");
            File.WriteAllText(path, Format(ex, _role, where, DateTime.UtcNow), Encoding.UTF8);
            foreach (var old in Directory.GetFiles(dir, "crash-*.txt").OrderByDescending(f => f).Skip(Keep))
                try { File.Delete(old); } catch (IOException) { }
            return path;
        }
        catch (Exception) { return null; } // never let the report itself bring the program down
    }

    public static string Format(Exception ex, string role, string where, DateTime utc)
    {
        var sb = new StringBuilder();
        sb.AppendLine("GuardianGate problem report");
        sb.AppendLine($"Version: {SafeVersion()}");
        sb.AppendLine($"Windows: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($".NET: {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine($"Part: {role} ({where})");
        sb.AppendLine($"Time (UTC): {utc:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine();
        sb.AppendLine(ex.ToString());
        return Redact(sb.ToString());
    }

    // Takes out what could identify the family: the profile folder, the user's name and the PC's name.
    public static string Redact(string text)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 3) text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        foreach (var (value, mark) in new[] { (Environment.UserName, "<user>"), (Environment.MachineName, "<pc>") })
            if (value.Length >= 3) text = System.Text.RegularExpressions.Regex.Replace(text, $@"\b{System.Text.RegularExpressions.Regex.Escape(value)}\b", mark,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return text;
    }

    private static string SafeVersion() { try { return SetupActions.Version; } catch (Exception) { return "?"; } }

    // The newest reports from both places, newest first.
    public static List<(string Path, DateTime At)> Recent()
    {
        if (Preview.On) return new(); // the preview shows sample data only, never a report stored on this PC
        var all = new List<(string, DateTime)>();
        // the child's window writes into the child's own profile; an administrator may read those
        var dirs = new List<string> { ServiceDir, UserDir };
        try
        {
            var users = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (users != null)
                dirs.AddRange(Directory.GetDirectories(users).Select(u => Path.Combine(u, "AppData", "Local", "GuardianGate", "crash")));
        }
        catch (Exception) { }
        foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try { if (Directory.Exists(dir)) all.AddRange(Directory.GetFiles(dir, "crash-*.txt").Select(f => (f, File.GetLastWriteTime(f)))); }
            catch (Exception) { } // a folder we may not read
        }
        return all.OrderByDescending(x => x.Item2).Take(Keep).ToList();
    }

    public static void Show(string path)
    {
        if (Interlocked.Exchange(ref _showing, 1) == 1) return; // one at a time
        try
        {
            string text;
            try { text = File.ReadAllText(path); } catch (Exception ex) { text = ex.Message; }
            using var dialog = new CrashDialog(text);
            dialog.ShowDialog();
        }
        catch (Exception) { }
        finally { Interlocked.Exchange(ref _showing, 0); }
    }

    // Copies the report and opens GitHub's "new issue" page, where it can be pasted.
    public static void Report(string text)
    {
        try { Clipboard.SetText(text); } catch (Exception) { }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(IssueUrl) { UseShellExecute = true }); } catch (Exception) { }
    }
}

// "Something went wrong": the report to read, Copy, and Copy and open GitHub.
internal sealed class CrashDialog : Form
{
    public CrashDialog(string report)
    {
        Text = Txt.S("GuardianGate problem report", "GuardianGate-Problembericht");
        var box = new Field(520, multiline: true, height: 220);
        box.Box.ReadOnly = true;
        box.Box.Font = new Font("Consolas", 9f);
        box.Box.Text = report.Replace("\r\n", "\n").Replace("\n", "\r\n");
        var note = Ui.Notice(Txt.S("Nothing is sent by itself. The report has no passwords, rules or names.", "Nichts wird von selbst gesendet. Der Bericht enthält keine Passwörter, Regeln oder Namen."), warning: false, width: 520);
        var copy = Ui.Button(Txt.S("Copy", "Kopieren"));
        copy.Click += (_, _) => { try { Clipboard.SetText(report); copy.Text = Txt.S("Copied", "Kopiert"); } catch (Exception) { } };
        copy.Margin = new Padding(0, 4, 0, 0);
        var body = Ui.Column(540);
        body.Controls.AddRange(new Control[]
        {
            Ui.Text(Txt.S("Something went wrong and GuardianGate wrote this report. Copy it, open a new issue on GitHub and paste it there, with a line about what you were doing. That helps to fix it.",
                          "Etwas ist schiefgegangen und GuardianGate hat diesen Bericht geschrieben. Kopiere ihn, öffne ein neues Issue auf GitHub und füge ihn dort ein, mit einer Zeile, was du gerade gemacht hast. Das hilft, den Fehler zu beheben."), 10.5f, Ui.Muted, 520),
            note, box, copy,
        });
        var open = Ui.Button(Txt.S("Copy and open GitHub", "Kopieren und GitHub öffnen"), primary: true);
        open.Click += (_, _) => { CrashLog.Report(report); Close(); };
        var close = Ui.Button(Txt.S("Close", "Schließen"));
        Ui.Dialog(this, Txt.S("Something went wrong", "Etwas ist schiefgegangen"), body, open, close);
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        Shown += (_, _) => { box.Box.SelectionLength = 0; open.Focus(); };
    }
}
