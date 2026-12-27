using System.Text.RegularExpressions;
using Xunit;

namespace GuardianGate.Service.Tests;

// Links from the settings window (which runs as the administrator) open only on GuardianGate's own pages.
public class WebUiLinkTests
{
    [Theory]
    [InlineData("https://github.com/DGaberstein/GuardianGate")]
    [InlineData("https://github.com/DGaberstein/GuardianGate/issues/new/choose")]
    [InlineData("https://github.com/dgaberstein/guardiangate/releases/latest")]
    [InlineData("https://guardiangate.gaberstein.dev/")]
    [InlineData("https://guardiangate.gaberstein.dev/help#pin")]
    public void OwnPagesMayOpen(string url) => Assert.True(WebUi.MayOpen(url));

    [Theory]
    [InlineData((string?)null)]
    [InlineData("")]
    [InlineData("http://guardiangate.gaberstein.dev/")]
    [InlineData("https://github.com/someone/else")]
    [InlineData("https://github.com/DGaberstein/GuardianGateEvil")]
    [InlineData("https://github.com.evil.example/DGaberstein/GuardianGate")]
    [InlineData("https://evil.guardiangate.gaberstein.dev.example/")]
    [InlineData("https://x@guardiangate.gaberstein.dev/")]
    [InlineData("https://guardiangate.gaberstein.dev:8443/")]
    [InlineData("file:///C:/Windows/System32/cmd.exe")]
    [InlineData("ms-settings:")]
    [InlineData("C:\\Windows\\System32\\cmd.exe")]
    public void EverythingElseStaysClosed(string? url) => Assert.False(WebUi.MayOpen(url));

    [Fact]
    public void LinksStartThroughExplorerSoTheBrowserRunsAsTheUser()
    {
        var psi = WebUi.OutsideStart("https://guardiangate.gaberstein.dev/");
        Assert.NotNull(psi);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), psi!.FileName);
        Assert.False(psi.UseShellExecute);
        Assert.Equal(new[] { "https://guardiangate.gaberstein.dev/" }, psi.ArgumentList.ToArray());
        Assert.Null(WebUi.OutsideStart("https://example.com/"));
    }

    [Fact]
    public void FontFilesAreServedFromInsideTheProgram()
    {
        // the name of a font the program carries: with the pages built, only the refusal of "\" keeps it from being found
        Assert.Equal("font/woff2", WebUi.ContentType("fonts/atkinson-next-latin.woff2"));
        Assert.Null(WebUi.File("fonts\\..\\x"));
        Assert.Null(WebUi.File("fonts\\atkinson-next-latin.woff2"));
    }

    [Fact]
    public void TheSettingsWindowShowsItsVersion()
    {
        Assert.Equal($"GuardianGate settings \u00b7 {SetupActions.Version}", WebWindow.TitleWithVersion("GuardianGate settings"));
        Assert.Equal(SetupActions.Version, PcBridge.Info()["version"]!.GetValue<string>());
        Assert.Matches(@"^\d+\.\d+\.\d+$", SetupActions.Version);
    }
}

// GUARDIANGATE_DATA and GUARDIANGATE_DEVTOOLS work only in Debug builds (the tests); a release build ignores them.
[Collection("data-dir")]
public class DebugSwitchTests
{
    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", file));

    [Fact]
    public void TheSwitchesAreReadOnlyInDebugBuilds()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service");
        foreach (var file in Directory.GetFiles(dir, "*.cs"))
        {
            var lines = File.ReadAllLines(file);
            var debug = false;
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.StartsWith("#if DEBUG")) debug = true;
                else if (line.StartsWith("#else") || line.StartsWith("#endif")) debug = false;
                if (Regex.IsMatch(line, @"GetEnvironmentVariable\(""GUARDIANGATE_(DATA|DEVTOOLS)""\)"))
                    Assert.True(debug, $"{Path.GetFileName(file)} line {i + 1} reads a debug switch outside #if DEBUG");
            }
        }
        Assert.Contains("ProtectedFolder.TrialDir", Source("Preview.cs"));
    }

    [Fact]
    public void ThePreviewFolderIsUsedWithoutTheEnvironment()
    {
        var before = Environment.GetEnvironmentVariable("GUARDIANGATE_DATA");
        var dir = Path.Combine(Path.GetTempPath(), "gg-trial-" + Guid.NewGuid().ToString("N"));
        try
        {
            Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", null);
            ProtectedFolder.TrialDir = dir;
            Assert.Equal(dir, ProtectedFolder.Dir);
            Assert.Equal(dir, ProtectedFolder.Custom);
        }
        finally
        {
            ProtectedFolder.TrialDir = null;
            Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", before);
        }
#if DEBUG
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", dir);
        try { Assert.Equal(dir, ProtectedFolder.Dir); }
        finally { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", before); }
#endif
    }
}

// The settings window runs as the administrator. WebView2 lets variables of the environment give a program another
// browser program, another profile folder or more browser switches (remote debugging among them). A release build
// removes them from its own process before it asks WebView2 for anything; a Debug build keeps them.
public class WebViewSwitchTests
{
    private static string ServiceDir => Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service");

    [Fact]
    public void TheListHoldsEveryVariableWebView2TakesFromTheEnvironment()
    {
        // these replace what the program asks for
        foreach (var name in new[] { "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER", "WEBVIEW2_USER_DATA_FOLDER",
                     "WEBVIEW2_RELEASE_CHANNELS", "WEBVIEW2_CHANNEL_SEARCH_KIND" })
            Assert.Contains(name, WebUi.OverrideVariables);
        // these two are for a script debugger
        Assert.Contains("WEBVIEW2_WAIT_FOR_SCRIPT_DEBUGGER", WebUi.OverrideVariables);
        Assert.Contains("WEBVIEW2_PIPE_FOR_SCRIPT_DEBUGGER", WebUi.OverrideVariables);
        Assert.All(WebUi.OverrideVariables, name => Assert.StartsWith("WEBVIEW2_", name));
        Assert.Equal(WebUi.OverrideVariables.Length, WebUi.OverrideVariables.Distinct().Count());
    }

    [Fact]
    public void TheVariablesAreTakenOutOfTheProgramsOwnEnvironment()
    {
        const string other = "GG_TEST_A_VARIABLE_THAT_STAYS";
        var before = WebUi.OverrideVariables.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        try
        {
            foreach (var name in WebUi.OverrideVariables) Environment.SetEnvironmentVariable(name, @"C:\Users\Kai\Downloads\x");
            Environment.SetEnvironmentVariable(other, "1");
            WebUi.DropOverrides();
            Assert.All(WebUi.OverrideVariables, name => Assert.Null(Environment.GetEnvironmentVariable(name)));
            Assert.Equal("1", Environment.GetEnvironmentVariable(other)); // nothing else is touched
        }
        finally
        {
            Environment.SetEnvironmentVariable(other, null);
            foreach (var (name, value) in before) Environment.SetEnvironmentVariable(name, value);
        }
    }

    // Which lines of a source file a release build has: not the ones between #if DEBUG and its #else or #endif,
    // and not the ones after the #else of #if !DEBUG.
    private static bool[] InAReleaseBuild(string[] lines)
    {
        var result = new bool[lines.Length];
        bool? debugOnly = null; // null: outside #if
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.StartsWith("#if !DEBUG")) debugOnly = false;
            else if (line.StartsWith("#if DEBUG")) debugOnly = true;
            else if (line.StartsWith("#else")) debugOnly = !debugOnly;
            else if (line.StartsWith("#endif")) debugOnly = null;
            else result[i] = debugOnly != true;
        }
        return result;
    }

    [Fact]
    public void AReleaseBuildDropsThemBeforeItAsksWebView2ForAnything()
    {
        var asked = new List<string>();
        // The measuring run (PreviewPerf.cs) only notes which WebView2 it measures with; it is no window a parent uses.
        foreach (var file in Directory.GetFiles(ServiceDir, "*.cs").Where(f => Path.GetFileName(f) != "PreviewPerf.cs"))
        {
            var lines = File.ReadAllLines(file);
            var release = InAReleaseBuild(lines);
            for (var i = 0; i < lines.Length; i++)
            {
                if (!lines[i].Contains("CoreWebView2Environment.") || lines[i].TrimStart().StartsWith("//")) continue;
                var where = $"{Path.GetFileName(file)} line {i + 1}";
                asked.Add(where);
                Assert.True(release[i], where);
                // the call that removes the variables stands just above, in a part every release build has
                var dropped = Enumerable.Range(Math.Max(0, i - 4), Math.Min(i, 4)).Any(j => release[j] && lines[j].Contains("DropOverrides();"));
                Assert.True(dropped, $"{where} asks WebView2 without WebUi.DropOverrides() just before it");
            }
        }
        // the look for the runtime (WebUi.Available) and the making of the environment (WebWindow.Start) were found
        Assert.True(asked.Count >= 2, string.Join(", ", asked));
        Assert.Contains(asked, where => where.StartsWith("WebUi.cs"));
    }
}
