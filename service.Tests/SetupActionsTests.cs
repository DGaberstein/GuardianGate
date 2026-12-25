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
}
