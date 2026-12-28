using System.Diagnostics;
using System.DirectoryServices.AccountManagement;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

namespace GuardianGate.Service;

// Everything the setup, settings and uninstall screens do to Windows. All of it needs administrator rights;
// the screens restart themselves elevated (Windows asks for the admin password) before calling any of it.
public static class SetupActions
{
    public const string ServiceName = "GuardianGate";
    public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GuardianGate");
    public static string InstalledExe => Path.Combine(InstallDir, "GuardianGate.exe");
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\GuardianGate";
    private static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "GuardianGate.lnk");

    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0";

    public static bool IsAdmin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    public static string CurrentUserSid => WindowsIdentity.GetCurrent().User!.Value;

    public static bool IsInstalled
    {
        get
        {
            if (Preview.On) return false;
            try { return ServiceController.GetServices().Any(s => s.ServiceName == ServiceName); }
            catch (InvalidOperationException) { return File.Exists(InstalledExe); } // no rights to ask Windows
        }
    }

    public static bool RunningFromInstallDir =>
        string.Equals(Path.GetFullPath(Environment.ProcessPath ?? ""), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);

    // Starts this program again with administrator rights. Windows shows its own prompt; on a child's
    // account that prompt asks for an administrator's name and password. Returns false if it was cancelled.
    public static bool RelaunchElevated(IEnumerable<string> args)
    {
        try
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
            foreach (var a in args) psi.ArgumentList.Add(a);
            Process.Start(psi);
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; } // the person chose "No"
    }

    // ---------- install, update, uninstall ----------

    // keepOld (a self-update): the running program is kept as GuardianGate.exe.old, so Updater.SelfUpdate can go
    // back to it when the new version does not run.
    public static void Install(IProgress<string> step, bool keepOld = false)
    {
        Preview.Guard(Txt.S("installing", "Installieren"));
        bool wasInstalled;
        using (var sc = Find()) wasInstalled = sc != null;
        step.Report(Txt.S("Stopping the old version", "Alte Version wird beendet"));
        StopService();
        StopOtherCopies();
        // The data folder is judged before anything is copied or registered. If moving it aside fails (a program
        // still has a file in it open), setup stops having changed nothing, so the next try is a first install again
        // and moves it aside instead of keeping the files in it.
        if (ProtectedFolder.Custom == null) CheckDataFolder(wasInstalled, step);

        step.Report(Txt.S("Copying the program", "Programm wird kopiert"));
        Directory.CreateDirectory(InstallDir);
        if (!RunningFromInstallDir)
        {
            foreach (var old in Directory.GetFiles(InstallDir, "*.exe").Where(f => !f.Equals(InstalledExe, StringComparison.OrdinalIgnoreCase))) TryDelete(old);
            if (keepOld && File.Exists(InstalledExe)) File.Copy(InstalledExe, InstalledExe + ".old", overwrite: true);
            // Copied next to it first, then swapped in one step: a power cut during an update leaves the old
            // program or the new one, never half a file.
            File.Copy(Environment.ProcessPath!, InstalledExe + ".new", overwrite: true);
            File.Move(InstalledExe + ".new", InstalledExe, overwrite: true);
        }

        step.Report(Txt.S("Setting up the GuardianGate service", "GuardianGate-Dienst wird eingerichtet"));
        Scm.CreateOrUpdate(ServiceName, "GuardianGate", $"\"{InstalledExe}\"");
        Run(SystemTool("sc.exe"), "description", ServiceName, "Parental control: daily time, bedtime and web rules for linked child accounts.");
        Run(SystemTool("sc.exe"), "failure", ServiceName, "reset=", "86400", "actions=", "restart/5000/restart/5000/restart/5000");
        ProtectedFolder.Ensure();
        // The service unpacks its native files into the data folder (SYSTEM and administrators only), not into the
        // system temp folder where a normal user could put files first. The folder inherits the protected rights.
        Directory.CreateDirectory(BundleDir(ProtectedFolder.Dir));
        using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + ServiceName, writable: true))
            key?.SetValue("Environment", ServiceEnvironment(ProtectedFolder.Dir), RegistryValueKind.MultiString);

        step.Report(Txt.S("Adding GuardianGate to the Start menu and Apps", "GuardianGate wird ins Startmenü und zu den Apps hinzugefügt"));
        WriteCommandShortcut();
        CreateStartMenuLink();
        WriteUninstallEntry();
        WriteTrayAutostart();

        step.Report(Txt.S("Starting protection", "Schutz wird gestartet"));
        StartService();
        try { if (Environment.UserInteractive && !Environment.UserName.EndsWith('$')) Process.Start(new ProcessStartInfo(InstalledExe, TrayArgument) { UseShellExecute = false }); } catch (Exception) { } // the icon now, not only after the next sign-in
    }

    // A data folder that another account made or owns (FolderRights). Before the first install it is moved aside and
    // Ensure makes a new one; later it holds the parent's settings and is taken back in place. The bundle folder is
    // emptied while the service is stopped, so the service unpacks its own files again. The step texts name no
    // account: an update writes them to update.log.
    private static void CheckDataFolder(bool wasInstalled, IProgress<string> step)
    {
        var dir = ProtectedFolder.Dir;
        switch (FolderRights.DataFolderStep(wasInstalled, FolderRights.Judge(dir)))
        {
            case DataStep.SetAside:
                var aside = FolderRights.SetAside(dir, DateTime.Now);
                step.Report(Txt.S("A data folder that GuardianGate did not make was moved aside: ", "Ein Datenordner, den GuardianGate nicht angelegt hat, wurde beiseitegelegt: ") + aside);
                ProtectedFolder.Ensure();
                FolderNote.Write(new FolderNote(DateTime.UtcNow, "set-aside", BundleCleared: true));
                return;
            case DataStep.TakeBack:
                FolderRights.TakeBack(dir);
                ClearBundle(dir, FolderNote.TakenBack(bundleCleared: false));
                return;
        }
        // Ensure took the folder back while the service ran and could not end the pairings or empty the bundle
        // folder then.
        FolderNote.UnpairIfStillDue();
        if (FolderNote.Read() is { BundleCleared: false } note) ClearBundle(dir, note);
    }

    private static void ClearBundle(string dataDir, FolderNote note)
    {
        try { if (Directory.Exists(BundleDir(dataDir))) Directory.Delete(BundleDir(dataDir), recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; } // the next setup or update tries again
        FolderNote.Write(note with { BundleCleared = true });
    }

    internal static string BundleDir(string dataDir) => Path.Combine(dataDir, "bundle");

    // The service's environment (REG_MULTI_SZ "Environment" under its service key).
    internal static string[] ServiceEnvironment(string dataDir) => new[] { "DOTNET_BUNDLE_EXTRACT_BASE_DIR=" + BundleDir(dataDir) };

    public static List<Leftover> Uninstall(bool removeData, IProgress<string> step)
    {
        Preview.Guard(Txt.S("uninstalling", "Deinstallieren"));
        var links = new SettingsStore().Load().Links;

        step.Report(Txt.S("Stopping GuardianGate", "GuardianGate wird beendet"));
        StopService();
        StopOtherCopies();
        Scm.Delete(ServiceName);

        step.Report(Txt.S("Giving Windows back its normal settings", "Windows-Einstellungen werden zurückgesetzt"));
        try { SystemHardening.Undo(); } catch (Exception ex) { step.Report("  " + ex.Message); }
        try { DnsFilter.Apply(DnsFilter.Off); } catch (Exception ex) { step.Report("  " + ex.Message); }
        try { LocalLink.RemoveFirewallRule(); } catch (Exception ex) { step.Report("  " + ex.Message); }
        try { DnsFilter.RemoveResolverBlock(); } catch (Exception ex) { step.Report("  " + ex.Message); }
        foreach (var l in links) RemoveBrowserRules(l.Sid, step);

        step.Report(Txt.S("Removing the program", "Programm wird entfernt"));
        TryDelete(StartMenuLink);
        Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
        RemoveTrayAutostart();
        RemoveFromPath();
        if (removeData)
        {
            if (RelayConfigStore.Load() is RelayConfig relay)
            {
                step.Report(Txt.S("Removing this family from the relay", "Familie wird vom Relay entfernt"));
                try { RelayConfigStore.ForgetFamilyAsync(relay, TimeSpan.FromSeconds(8)).GetAwaiter().GetResult(); }
                catch (Exception ex) { step.Report("  " + Txt.S("Relay not reached: ", "Relay nicht erreicht: ") + ex.Message); }
            }
            try { Directory.Delete(ProtectedFolder.Dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        step.Report(Txt.S("Checking for anything left over", "Prüfe, ob etwas übrig ist"));
        return CleanupLeftovers();
    }

    // This program may be running from the program folder, so the folder is removed a few seconds after the
    // uninstall window has closed (called from its FormClosed).
    public static void RemoveProgramFolderLater()
    {
        if (Preview.On || !Directory.Exists(InstallDir)) return;
        Process.Start(new ProcessStartInfo(SystemTool("cmd.exe"), $"/c \"\"{SystemTool("PING.EXE")}\" -n 6 127.0.0.1 >nul & rd /s /q \"{InstallDir}\"\"")
            { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }

    // ---------- leftover check ----------

    public record Leftover(string What, bool WasLeft, string? Error = null);

    // Looks for everything GuardianGate may have changed and puts back what is still there. Safe to run any
    // number of times, also when GuardianGate was never installed. Run as the last step of uninstalling,
    // and on its own with "GuardianGate-Setup.exe --cleanup".
    public static List<Leftover> CleanupLeftovers()
    {
        Preview.Guard(Txt.S("cleaning up", "Aufräumen"));
        var result = new List<Leftover>();
        void Check(string what, Func<bool> isLeft, Action fix)
        {
            try
            {
                if (!isLeft()) { result.Add(new Leftover(what, false)); return; }
                fix();
                result.Add(new Leftover(what, true, isLeft() ? Txt.S("could not be removed", "konnte nicht entfernt werden") : null));
            }
            catch (Exception ex) { result.Add(new Leftover(what, true, ex.Message)); }
        }

        Check(Txt.S("GuardianGate service", "GuardianGate-Dienst"),
            () => Find() is { } sc && Dispose(sc),
            () => { StopService(); Scm.Delete(ServiceName); Thread.Sleep(1000); });
        Check(Txt.S("Running GuardianGate windows", "Laufende GuardianGate-Fenster"),
            () => Process.GetProcessesByName("GuardianGate").Any(p => p.Id != Environment.ProcessId),
            StopOtherCopies);
        Check(Txt.S("Safe Mode entry", "Eintrag für den abgesicherten Modus"),
            () => new[] { "Minimal", "Network" }.Any(m => Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\SafeBoot\{m}\{ServiceName}") is { } k && Dispose(k)),
            SystemHardening.Undo);
        Check(Txt.S("Time zone right for standard accounts", "Zeitzonen-Recht für Standard-Konten"),
            SystemHardening.TimeZoneRightToGiveBack,
            SystemHardening.Undo);
        Check(Txt.S("DNS settings of the network adapters", "DNS-Einstellungen der Netzwerkadapter"),
            DnsLeft,
            () => { DnsFilter.Apply(DnsFilter.Off); DnsFilter.ClearOwnServers(); });
        Check(Txt.S("Browser secure-DNS policies", "Browser-Richtlinien für sicheres DNS"),
            DnsFilter.BrowserPoliciesLeft,
            () => DnsFilter.Apply(DnsFilter.Off));
        Check(Txt.S("Firewall rule for the home Wi-Fi link", "Firewall-Regel für die WLAN-Verbindung"),
            LocalLink.FirewallRuleExists,
            LocalLink.RemoveFirewallRule);
        Check(Txt.S("Firewall rule that blocks public secure-DNS servers", "Firewall-Regel, die öffentliche sichere DNS-Server sperrt"),
            DnsFilter.ResolverBlockExists,
            DnsFilter.RemoveResolverBlock);
        Check(Txt.S("Start menu entry", "Eintrag im Startmenü"),
            () => File.Exists(StartMenuLink),
            () => TryDelete(StartMenuLink));
        Check(Txt.S("Entry in Apps & features", "Eintrag in Apps & Features"),
            () => Registry.LocalMachine.OpenSubKey(UninstallKey) is { } k && Dispose(k),
            () => Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false));
        Check(Txt.S("Tray icon at sign-in", "Symbol in der Taskleiste bei der Anmeldung"),
            () => { using var r = Registry.LocalMachine.OpenSubKey(RunKey); return r?.GetValue(ServiceName) != null; },
            RemoveTrayAutostart);
        Check(Txt.S("gg command in the system PATH", "gg-Befehl im System-PATH"),
            () => (Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "").Split(';')
                .Any(p => p.TrimEnd('\\').Equals(InstallDir, StringComparison.OrdinalIgnoreCase)),
            RemoveFromPath);
        return result;
    }

    private static bool Dispose(IDisposable d) { d.Dispose(); return true; }

    // Adapters still using the filter servers (also without a saved backup, for example after a broken uninstall).
    private static bool DnsLeft() => File.Exists(Path.Combine(ProtectedFolder.Dir, "dns-backup.json")) || DnsFilter.UsesOwnServers();

    // ---------- protection on/off ----------

    public static bool ProtectionOn
    {
        get
        {
            if (Preview.On) return true;
            using var sc = Find();
            return sc != null && sc.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
        }
    }

    // Off: the service stops and does not start with Windows. On: it starts now and with Windows again.
    public static void SetProtection(bool on)
    {
        Preview.Guard(on ? Txt.S("turning protection on", "Schutz einschalten") : Txt.S("turning protection off", "Schutz ausschalten"));
        Scm.SetStartType(ServiceName, automatic: on);
        if (on) StartService();
        else { StopService(); StopOtherCopies(); }
    }

    // Puts GuardianGate.exe.old back after an update that did not run. False when there is no old program.
    public static bool RestoreOld()
    {
        var old = InstalledExe + ".old";
        if (!File.Exists(old)) return false;
        StopService();
        StopOtherCopies();
        File.Move(old, InstalledExe, overwrite: true);
        StartService();
        return true;
    }

    public static void StartService()
    {
        using var sc = Find() ?? throw new InvalidOperationException("The GuardianGate service is not installed.");
        if (sc.Status == ServiceControllerStatus.Running) return;
        sc.Start();
        sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
    }

    private static void StopService()
    {
        using var sc = Find();
        if (sc == null || sc.Status == ServiceControllerStatus.Stopped) return;
        try { sc.Stop(); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20)); }
        catch (InvalidOperationException) { }
        catch (System.ServiceProcess.TimeoutException) { }
    }

    private static ServiceController? Find() =>
        ServiceController.GetServices().FirstOrDefault(s => s.ServiceName == ServiceName);

    // Child windows and older copies run from the program file; it cannot be replaced while they run.
    private static void StopOtherCopies()
    {
        foreach (var p in Process.GetProcessesByName("GuardianGate"))
        {
            using (p)
            {
                if (p.Id == Environment.ProcessId) continue;
                try { p.Kill(); p.WaitForExit(5000); } catch (Exception) { }
            }
        }
    }

    // ---------- accounts ----------

    // True when the account has no password. A parent account without one would let a child pass the
    // Windows admin prompt by just clicking Yes.
    public static bool HasBlankPassword(string accountName)
    {
        if (Preview.On) return false;
        if (LogonUser(accountName, ".", "", 3, 0, out var token)) { CloseHandle(token); return true; }
        return Marshal.GetLastWin32Error() == 1327; // ERROR_ACCOUNT_RESTRICTION: blank passwords are refused for network sign-in
    }

    public static void SetPassword(string sid, string password)
    {
        Preview.Guard(Txt.S("setting a password", "Passwort festlegen"));
        using var ctx = new PrincipalContext(ContextType.Machine);
        using var user = UserPrincipal.FindByIdentity(ctx, IdentityType.Sid, sid) ?? throw new InvalidOperationException("Account not found");
        user.SetPassword(password);
        user.Save();
    }

    // A new standard account for a child. An empty password means the child signs in without one.
    public static WinAccount CreateChildAccount(string name, string? password)
    {
        Preview.Guard(Txt.S("creating an account", "Konto anlegen"));
        name = name.Trim();
        if (name.Length is 0 or > 20 || name.IndexOfAny("\"/\\[]:;|=,+*?<>@".ToCharArray()) >= 0)
            throw new ArgumentException(Txt.S("Use up to 20 letters or numbers for the account name.", "Bitte bis zu 20 Buchstaben oder Ziffern für den Kontonamen."));
        using var ctx = new PrincipalContext(ContextType.Machine);
        if (UserPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, name) != null)
            throw new ArgumentException(Txt.S($"There is already an account called {name}.", $"Es gibt schon ein Konto mit dem Namen {name}."));
        using var user = new UserPrincipal(ctx) { SamAccountName = name, DisplayName = name, Enabled = true, PasswordNeverExpires = true };
        if (string.IsNullOrEmpty(password)) user.PasswordNotRequired = true;
        else user.SetPassword(password);
        user.Save();
        using var users = GroupPrincipal.FindByIdentity(ctx, IdentityType.Sid, "S-1-5-32-545");
        if (users != null && !users.Members.Contains(user)) { users.Members.Add(user); users.Save(); }
        return new WinAccount(user.SamAccountName, user.Sid.Value, false);
    }

    // ---------- pieces ----------

    // Windows tools from System32 by their full path, never a program of the same name found first on the PATH.
    internal static string SystemTool(string exe) => Path.Combine(Environment.SystemDirectory, exe);

    private static void WriteCommandShortcut()
    {
        File.WriteAllText(Path.Combine(InstallDir, "gg.cmd"), $"@echo off\r\n\"{InstalledExe}\" %*\r\n");
        ChangeMachinePath(raw => PathWith(raw, InstallDir));
    }

    private static void RemoveFromPath() => ChangeMachinePath(raw => PathWithout(raw, InstallDir));

    private static bool SameDir(string entry, string dir) => entry.Trim().TrimEnd('\\').Equals(dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    // The system PATH as typed (with %SystemRoot% and the like), plus our folder at the end when it is missing.
    internal static string PathWith(string raw, string dir) =>
        raw.Split(';').Any(p => SameDir(p, dir)) ? raw : (raw.TrimEnd(';').Length == 0 ? dir : raw.TrimEnd(';') + ";" + dir);

    // The system PATH without our folder; every other entry stays exactly as it was.
    internal static string PathWithout(string raw, string dir) => string.Join(';', raw.Split(';').Where(p => !SameDir(p, dir)));

    // Reads the raw value (not expanded) and writes it back with the same kind (REG_EXPAND_SZ stays REG_EXPAND_SZ),
    // then tells running programs that the environment changed.
    private static void ChangeMachinePath(Func<string, string> change)
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", writable: true);
        if (key == null) return;
        var raw = key.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
        var kind = key.GetValueNames().Contains("Path", StringComparer.OrdinalIgnoreCase) ? key.GetValueKind("Path") : RegistryValueKind.ExpandString;
        var updated = change(raw);
        if (updated == raw) return;
        key.SetValue("Path", updated, kind == RegistryValueKind.String ? RegistryValueKind.String : RegistryValueKind.ExpandString);
        SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Environment", 0x0002, 5000, out _);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);

    private static void CreateStartMenuLink()
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic link = shell.CreateShortcut(StartMenuLink);
            link.TargetPath = InstalledExe;
            link.Arguments = "--settings";
            link.Description = Txt.S("GuardianGate settings (needs the parent's password)", "GuardianGate-Einstellungen (braucht das Eltern-Passwort)");
            link.IconLocation = InstalledExe + ",0";
            link.Save();
        }
        catch (Exception) { } // a missing shortcut is not worth failing the install
    }

    // ---------- the tray icon ----------
    // Every account starts "GuardianGate.exe --tray" at sign-in (HKLM, so only an administrator can remove it).
    // A child's own window has the icon already; for everyone else it shows that protection is on.
    public const string TrayArgument = "--tray";
    private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

    private static void WriteTrayAutostart()
    {
        using var run = Registry.LocalMachine.CreateSubKey(RunKey);
        run.SetValue(ServiceName, $"\"{InstalledExe}\" {TrayArgument}");
    }

    private static void RemoveTrayAutostart()
    {
        using var run = Registry.LocalMachine.OpenSubKey(RunKey, writable: true);
        run?.DeleteValue(ServiceName, throwOnMissingValue: false);
    }

    private static void WriteUninstallEntry()
    {
        using var key = Registry.LocalMachine.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "GuardianGate");
        key.SetValue("DisplayVersion", Version);
        key.SetValue("Publisher", "GuardianGate");
        key.SetValue("DisplayIcon", InstalledExe + ",0");
        key.SetValue("InstallLocation", InstallDir);
        key.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
        key.SetValue("ModifyPath", $"\"{InstalledExe}\" --settings");
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        try { key.SetValue("EstimatedSize", (int)(new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord); } catch (IOException) { }
    }

    // Browser rules live in the child's own registry. When the child is not signed in, their registry file
    // is opened for a moment so the rules can be removed there too.
    public static void RemoveBrowserRules(string sid, IProgress<string>? step = null)
    {
        if (Preview.On) return;
        try
        {
            if (WebFilterApplier.Apply(sid, null)) return; // signed in: their registry is already open
            using var profile = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{sid}");
            var dir = profile?.GetValue("ProfileImagePath") as string;
            if (dir == null) return;
            var file = Path.Combine(Environment.ExpandEnvironmentVariables(dir), "NTUSER.DAT");
            if (!File.Exists(file)) return;
            const string temp = "GuardianGate_Cleanup";
            if (Run(SystemTool("reg.exe"), "load", $@"HKU\{temp}", file) != 0) return;
            try
            {
                using var hive = Registry.Users.OpenSubKey(temp, writable: true);
                if (hive != null) WebFilterApplier.ApplyTo(hive, null);
            }
            finally
            {
                GC.Collect(); GC.WaitForPendingFinalizers(); // registry handles must be closed before unloading
                Run(SystemTool("reg.exe"), "unload", $@"HKU\{temp}");
            }
        }
        catch (Exception ex) { step?.Report("  " + ex.Message); }
    }

    private static int Run(string file, params string[] args)
    {
        var psi = new ProcessStartInfo(file) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
        p.WaitForExit(30000);
        return p.ExitCode;
    }

    private static void TryDelete(string file) { try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LogonUser(string user, string? domain, string password, int type, int provider, out IntPtr token);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    // The Windows service list, through its own API (exact quoting of the program path, no command parsing).
    private static class Scm
    {
        private const uint ManagerAll = 0xF003F, ServiceAll = 0xF01FF, NoChange = 0xFFFFFFFF;
        private const uint OwnProcess = 0x10, AutoStart = 2, Disabled = 4, ErrorNormal = 1;
        private const int ServiceExists = 1073, ServiceMissing = 1060;

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenSCManager(string? machine, string? database, uint access);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateService(IntPtr scm, string name, string display, uint access, uint type, uint start, uint error,
            string path, string? group, IntPtr tag, string? dependencies, string? account, string? password);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenService(IntPtr scm, string name, uint access);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool ChangeServiceConfig(IntPtr service, uint type, uint start, uint error, string? path, string? group,
            IntPtr tag, string? dependencies, string? account, string? password, string? display);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DeleteService(IntPtr service);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool CloseServiceHandle(IntPtr handle);

        private static T WithManager<T>(Func<IntPtr, T> use)
        {
            var scm = OpenSCManager(null, null, ManagerAll);
            if (scm == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try { return use(scm); } finally { CloseServiceHandle(scm); }
        }

        public static void CreateOrUpdate(string name, string display, string path) => WithManager(scm =>
        {
            var svc = CreateService(scm, name, display, ServiceAll, OwnProcess, AutoStart, ErrorNormal, path, null, IntPtr.Zero, null, null, null);
            if (svc == IntPtr.Zero)
            {
                if (Marshal.GetLastWin32Error() != ServiceExists) throw new System.ComponentModel.Win32Exception();
                svc = OpenService(scm, name, ServiceAll);
                if (svc == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                try
                {
                    if (!ChangeServiceConfig(svc, NoChange, AutoStart, NoChange, path, null, IntPtr.Zero, null, null, null, display))
                        throw new System.ComponentModel.Win32Exception();
                }
                finally { CloseServiceHandle(svc); }
                return 0;
            }
            CloseServiceHandle(svc);
            return 0;
        });

        public static void SetStartType(string name, bool automatic) => WithManager(scm =>
        {
            var svc = OpenService(scm, name, ServiceAll);
            if (svc == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try
            {
                if (!ChangeServiceConfig(svc, NoChange, automatic ? AutoStart : Disabled, NoChange, null, null, IntPtr.Zero, null, null, null, null))
                    throw new System.ComponentModel.Win32Exception();
            }
            finally { CloseServiceHandle(svc); }
            return 0;
        });

        public static void Delete(string name) => WithManager(scm =>
        {
            var svc = OpenService(scm, name, ServiceAll);
            if (svc == IntPtr.Zero)
            {
                if (Marshal.GetLastWin32Error() == ServiceMissing) return 0;
                throw new System.ComponentModel.Win32Exception();
            }
            try { DeleteService(svc); } finally { CloseServiceHandle(svc); }
            return 0;
        });
    }
}
