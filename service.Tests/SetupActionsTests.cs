using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class SetupActionsTests
{
    [Fact]
    public void TheServiceUnpacksItsFilesInsideTheProtectedDataFolder()
    {
        var data = @"C:\ProgramData\GuardianGate";
        var env = SetupActions.ServiceEnvironment(data);
        var line = Assert.Single(env);
        Assert.StartsWith("DOTNET_BUNDLE_EXTRACT_BASE_DIR=", line);
        var dir = line["DOTNET_BUNDLE_EXTRACT_BASE_DIR=".Length..];
        Assert.Equal(Path.Combine(data, "bundle"), dir);
        Assert.StartsWith(data + Path.DirectorySeparatorChar, Path.GetFullPath(dir)); // not the system temp folder
    }

    private const string Dir = @"C:\Program Files\GuardianGate";

    [Fact]
    public void PathWithKeepsTheOtherEntriesUnexpanded()
    {
        var raw = @"%SystemRoot%\system32;%SystemRoot%;C:\Tools";
        Assert.Equal(raw + ";" + Dir, SetupActions.PathWith(raw, Dir));
        Assert.Equal(raw + ";" + Dir, SetupActions.PathWith(raw + ";", Dir));
        Assert.Equal(raw + ";" + Dir + @"\", SetupActions.PathWith(raw + ";" + Dir + @"\", Dir)); // already there
        Assert.Equal(Dir, SetupActions.PathWith("", Dir));
    }

    [Fact]
    public void PathWithoutRemovesOnlyOurFolder()
    {
        var raw = @"%SystemRoot%\system32;C:\Program Files\GuardianGate\;%USERPROFILE%\bin;C:\Program Files\GuardianGateTools";
        Assert.Equal(@"%SystemRoot%\system32;%USERPROFILE%\bin;C:\Program Files\GuardianGateTools", SetupActions.PathWithout(raw, Dir));
        Assert.Equal(@"%SystemRoot%\system32", SetupActions.PathWithout(@"%SystemRoot%\system32;c:\program files\guardiangate", Dir));
    }

    [Fact]
    public void SystemToolsAreStartedFromSystem32()
    {
        foreach (var exe in new[] { SetupActions.SystemTool("netsh.exe"), SetupActions.SystemTool("sc.exe"), SetupActions.SystemTool("cmd.exe"), DnsFilter.NetshExe })
            Assert.Equal(Environment.SystemDirectory, Path.GetDirectoryName(exe), ignoreCase: true);
        var src = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "SetupActions.cs"))
            + File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "LocalLink.cs"))
            + File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "DnsFilter.cs"));
        foreach (var bare in new[] { "\"netsh.exe\")", "\"sc.exe\",", "\"cmd.exe\",", "\"reg.exe\"," })
            Assert.DoesNotContain("ProcessStartInfo(" + bare, src);
        Assert.DoesNotContain("Run(\"sc.exe\"", src);
        Assert.DoesNotContain("Run(\"reg.exe\"", src);
    }

    private static string Source(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", file));

    // Only Windows can show that the service comes up with the PC and comes back after a crash (audit\NEEDS-REAL-PC.md).
    // What can be held in place here is how the service is made: these lines must not change by accident.
    [Fact]
    public void TheServiceIsMadeToStartWithWindowsAsSystemAndToComeBackAfterACrash()
    {
        var src = Source("SetupActions.cs");
        // its own process, automatic start, and no account named: Windows then runs it as SYSTEM
        Assert.Contains("CreateService(scm, name, display, ServiceAll, OwnProcess, AutoStart, ErrorNormal, path, null, IntPtr.Zero, null, null, null)", src);
        Assert.Contains("OwnProcess = 0x10, AutoStart = 2,", src);
        // an install over an older version keeps it automatic
        Assert.Contains("ChangeServiceConfig(svc, NoChange, AutoStart, NoChange, path,", src);
        // ended without being stopped: started again after 5 seconds. Windows repeats the last action of the list, so
        // every time; the count of failures starts afresh after a day.
        Assert.Contains("\"failure\", ServiceName, \"reset=\", \"86400\", \"actions=\", \"restart/5000/restart/5000/restart/5000\"", src);
        // Safe Mode, with and without network
        Assert.Contains("SafeBootModes = { \"Minimal\", \"Network\" }", Source("SystemHardening.cs"));
        // the program lies where a standard account cannot write
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GuardianGate"), SetupActions.InstallDir);
    }

    [Fact]
    public void SetupSettingsUninstallAndAnUpdateAskForAnAdministratorFirst()
    {
        var ui = Source("SetupUi.cs");
        var start = ui[ui.IndexOf("private static int Start(string[] args, Func<Form> make)", StringComparison.Ordinal)..];
        var gate = start.IndexOf("if (!SetupActions.IsAdmin)", StringComparison.Ordinal);
        var window = start.IndexOf("Application.Run(", StringComparison.Ordinal);
        Assert.True(gate >= 0 && window > gate, "ParentApp.Start asks for an administrator before it makes a window");
        Assert.Contains("SetupActions.RelaunchElevated(args);", start[gate..window]);
        Assert.Contains("return 0;", start[gate..window]);
        // every window a parent uses goes through it
        foreach (var entry in new[] { "Setup(string[] args) => Start(args,", "Settings(string[] args) => Start(args,", "Uninstall(string[] args) => Start(args,", "Cleanup(string[] args) => Start(args," })
            Assert.Contains(entry, ui);
        // the downloaded setup file installs only as an administrator (the service starts it as SYSTEM)
        Assert.Contains("if (args.Contains(\"--self-update\")) return SetupActions.IsAdmin ? Updater.SelfUpdate() : 1;", Source("Program.cs"));
    }
}