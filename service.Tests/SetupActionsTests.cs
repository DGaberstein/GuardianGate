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
}