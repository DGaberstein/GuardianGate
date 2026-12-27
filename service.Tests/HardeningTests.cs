using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using GuardianGate.Service;
using Microsoft.Win32;
using Xunit;

namespace GuardianGate.Service.Tests;

// Tests that change GUARDIANGATE_DATA share this collection so they never run at the same time.
[CollectionDefinition("data-dir", DisableParallelization = true)]
public class DataDirCollection { }

// .NET loads a "startup hook", a file named in the variable DOTNET_STARTUP_HOOKS, into a program before the program
// itself runs. GuardianGate's window in a child's session runs with the child's own variables, and a child can also
// start it alone, so a hook would put a file of the child's choice into the one program whose word about the notice
// the service believes (ChildBridge.TrustedClient). The program is built without startup hooks.
public class StartupHookTests
{
    // The program as it was built together with these tests: it lies beside them.
    private static string Built(string file) => Path.Combine(AppContext.BaseDirectory, file);

    [Fact]
    public void TheProgramIsBuiltWithoutStartupHooks()
    {
        var project = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "GuardianGate.Service.csproj"));
        Assert.Contains("<StartupHookSupport>false</StartupHookSupport>", project);
        var switches = JsonNode.Parse(File.ReadAllText(Built("GuardianGate.runtimeconfig.json")))!["runtimeOptions"]!["configProperties"]!;
        Assert.False(switches["System.StartupHookProvider.IsSupported"]!.GetValue<bool>());
        // A newer .NET SDK gives a Debug build a second settings file that turns the hooks on again ("hot reload").
        // The project asks for none; if one lies beside the program all the same, it must not do that.
        Assert.Contains("<EnableHotReloadInRuntimeConfigDevFile>false</EnableHotReloadInRuntimeConfigDevFile>", project);
        var second = Built("GuardianGate.runtimeconfig.dev.json");
        if (File.Exists(second))
            Assert.NotEqual(true, JsonNode.Parse(File.ReadAllText(second))?["runtimeOptions"]?["configProperties"]?["System.StartupHookProvider.IsSupported"]?.GetValue<bool>());
    }

    [Fact]
    public void AStartupHookFromTheEnvironmentIsNotLoaded()
    {
        var start = new ProcessStartInfo(Built("GuardianGate.exe"), "help")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        // A file that is not there: a program that tried to load it would end with an error before its first line.
        start.Environment["DOTNET_STARTUP_HOOKS"] = @"C:\nowhere\x.dll";
        start.Environment.Remove("GUARDIANGATE_DATA");
        var said = new System.Text.StringBuilder();
        var errors = new System.Text.StringBuilder();
        using var program = new Process { StartInfo = start };
        program.OutputDataReceived += (_, e) => { if (e.Data != null) lock (said) said.AppendLine(e.Data); };
        program.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (errors) errors.AppendLine(e.Data); };
        program.Start();
        program.BeginOutputReadLine();
        program.BeginErrorReadLine();
        if (!program.WaitForExit(60_000)) { program.Kill(entireProcessTree: true); Assert.Fail("the program did not end within a minute"); }
        program.WaitForExit(); // until both readers have everything
        Assert.True(program.ExitCode == 0, $"exit code {program.ExitCode}: {errors}");
        Assert.Contains("GuardianGate commands", said.ToString()); // it started and did what it was asked
    }
}

public class TimeZoneRightTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)] // the parent had taken it away before GuardianGate: it stays away
    [InlineData(null, true)]   // no note (installed by an older version): given back, as before
    public void TheTimeZoneRightIsOnlyGivenBackIfItWasThere(bool? usersHadIt, bool giveBack) =>
        Assert.Equal(giveBack, SystemHardening.ShouldGiveBack(usersHadIt));
}

public class AtomicFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("gg-atomic-").FullName;
    private string PathOf(string name) => Path.Combine(_dir, name);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    public record Box(int Value);

    [Fact]
    public void WriteThenReadLeavesNoTempFile()
    {
        AtomicFile.Write(PathOf("a.json"), JsonSerializer.Serialize(new Box(1)));
        AtomicFile.Write(PathOf("a.json"), JsonSerializer.Serialize(new Box(2)));
        Assert.Equal(2, AtomicFile.ReadJson<Box>(PathOf("a.json"))!.Value);
        Assert.False(File.Exists(PathOf("a.json.tmp")));
        Assert.True(File.Exists(PathOf("a.json.bak")));
    }

    [Fact]
    public void DamagedFileFallsBackToBackup()
    {
        AtomicFile.Write(PathOf("a.json"), JsonSerializer.Serialize(new Box(1)));
        AtomicFile.Write(PathOf("a.json"), JsonSerializer.Serialize(new Box(2)));
        File.WriteAllText(PathOf("a.json"), "{\"Value\": 3"); // cut off half way
        Assert.Equal(1, AtomicFile.ReadJson<Box>(PathOf("a.json"))!.Value);
    }

    [Fact]
    public void MissingFileGivesNull() => Assert.Null(AtomicFile.ReadJson<Box>(PathOf("none.json")));

    [Fact]
    public void ReaderHoldingTheFileDoesNotBlockAWrite()
    {
        AtomicFile.Write(PathOf("a.json"), JsonSerializer.Serialize(new Box(1)));
        using (new FileStream(PathOf("a.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            AtomicFile.Write(PathOf("a.json"), JsonSerializer.Serialize(new Box(2)));
        Assert.Equal(2, AtomicFile.ReadJson<Box>(PathOf("a.json"))!.Value);
    }
}

[Collection("data-dir")]
public class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-store-" + Guid.NewGuid().ToString("N"));
    private string Settings => Path.Combine(_dir, "settings.json");

    public SettingsStoreTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static FamilySettings One(string name) => new(new() { new ChildLink("id1", name, "S-1-5-21-1", 60) });

    [Fact]
    public void KeepsLastGoodSettingsWhenFilesAreDamaged()
    {
        var store = new SettingsStore();
        store.Save(One("Mia"));
        Assert.Equal("Mia", store.Load().Links[0].ChildName);
        File.WriteAllText(Settings, "garbage");
        File.WriteAllText(Settings + ".bak", "garbage");
        Assert.Equal("Mia", store.Load().Links[0].ChildName); // still enforcing, not "no children"
    }

    [Fact]
    public void FreshStoreUsesBackupWhenMainIsDamaged()
    {
        var store = new SettingsStore();
        store.Save(One("Old"));
        store.Save(One("New"));
        File.WriteAllText(Settings, "garbage");
        Assert.Equal("Old", new SettingsStore().Load().Links[0].ChildName);
    }

    [Fact]
    public void FreshStoreWithNothingReadableThrowsInsteadOfDroppingRules()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Settings, "garbage");
        Assert.Throws<InvalidDataException>(() => new SettingsStore().Load());
    }

    [Fact]
    public void AfterARestartTheLastGoodCopyIsUsedWhenMainAndBackupAreDamaged()
    {
        new SettingsStore().Save(One("Window"));
        Assert.False(File.Exists(Path.Combine(_dir, "settings.good.json"))); // only the service keeps the good copy
        var service = new SettingsStore(keepGoodCopy: true);
        service.Save(One("Mia"));
        Assert.Equal("Mia", service.Load().Links[0].ChildName);
        File.WriteAllText(Settings, "garbage");
        File.WriteAllText(Settings + ".bak", "garbage");
        Assert.Equal("Mia", new SettingsStore().Load().Links[0].ChildName); // a fresh start still has the rules
    }

    [Fact]
    public void NoFileMeansNoChildren() => Assert.Empty(new SettingsStore().Load().Links);

    [Fact]
    public void ParallelUpdatesAreNotLost()
    {
        var store = new SettingsStore();
        store.Save(new FamilySettings(new()));
        Parallel.For(0, 20, i => store.Update(s =>
            new FamilySettings(s.Links.Append(new ChildLink("c" + i, "Kid" + i, "S-1-5-21-" + i, 60)).ToList())));
        Assert.Equal(20, new SettingsStore().Load().Links.Count);
    }

    [Fact]
    public void TwoProgramsUpdatingAtOnceLoseNothing()
    {
        // Two stores stand for the service and the settings window: each has its own memory, only the file is shared.
        new SettingsStore().Save(new FamilySettings(new()));
        var service = new SettingsStore();
        var window = new SettingsStore();
        void Add(SettingsStore store, string who) { for (var i = 0; i < 50; i++) { var n = who + i; store.Update(s => s with { Links = s.Links.Append(new ChildLink(n, n, "S-1-5-21-" + n, 60)).ToList() }); } }
        Parallel.Invoke(() => Add(service, "a"), () => Add(window, "b"));
        Assert.Equal(100, new SettingsStore().Load().Links.Count);
    }

    [Fact]
    public void UsageStoreStartsEvenWhenItsFileIsDamaged()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "usage.json"), "garbage");
        var usage = new UsageStore();
        Assert.Equal(30, usage.Add("S-1-5-21-1", new DateOnly(2026, 1, 1), 30));
    }
}

// The lock is a file in the data folder, which the child's programs cannot open. A named object in the session could
// be made first and kept by any program there, and then no setting would be saved.
[Collection("data-dir")]
public class CrossProcessLockTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-lock-" + Guid.NewGuid().ToString("N"));
    private string LockFile => Path.Combine(_dir, "locks", "Settings.lock");

    public CrossProcessLockTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    // The name the settings lock had for a test folder before (the real one was Global\GuardianGate.Settings).
    private string OldName()
    {
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(_dir).ToLowerInvariant())))[..16];
        return $@"Local\GuardianGate.Settings.{hash}";
    }

    [Fact]
    public void AProgramHoldingTheOldLockNameDoesNotStopASave()
    {
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
            using var squat = new Mutex(true, OldName());
            held.Set();
            release.Wait();
            squat.ReleaseMutex();
        });
        holder.Start();
        held.Wait();
        try
        {
            var watch = Stopwatch.StartNew();
            new SettingsStore().Update(s => s with { LocalLink = true });
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"the save took {watch.Elapsed}");
            Assert.True(new SettingsStore().Load().LocalLink);
        }
        finally { release.Set(); holder.Join(); }
    }

    [Fact]
    public async Task ALockFileHeldElsewhereMakesRunWaitAndThenGoOn()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LockFile)!);
        var other = new FileStream(LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var watch = Stopwatch.StartNew();
        var letGo = Task.Run(async () => { await Task.Delay(300); other.Dispose(); });
        Assert.Equal(7, CrossProcessLock.Run("Settings", () => 7));
        Assert.True(watch.ElapsedMilliseconds >= 250, $"it went on after {watch.ElapsedMilliseconds} ms");
        await letGo;
    }

    [Fact]
    public void ALockFileHeldPastTheWaitGivesTimeout()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LockFile)!);
        using var other = new FileStream(LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var before = CrossProcessLock.Wait;
        CrossProcessLock.Wait = TimeSpan.FromMilliseconds(200);
        try { Assert.Throws<TimeoutException>(() => CrossProcessLock.Run("Settings", () => 0)); }
        finally { CrossProcessLock.Wait = before; }
    }

    [Fact]
    public void ANestedRunOfTheSameNameGoesStraightIn()
    {
        var before = CrossProcessLock.Wait;
        CrossProcessLock.Wait = TimeSpan.FromSeconds(1);
        try { Assert.Equal(3, CrossProcessLock.Run("Settings", () => CrossProcessLock.Run("Settings", () => 3))); }
        finally { CrossProcessLock.Wait = before; }
    }

    [Fact]
    public void TheLockIsAFileInTheDataFolderHeldWhileTheWorkRuns()
    {
        CrossProcessLock.Run("Settings", () =>
        {
            Assert.True(File.Exists(LockFile));
            Assert.ThrowsAny<IOException>(() => new FileStream(LockFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite).Dispose());
        });
        using (new FileStream(LockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } // let go afterwards
    }

    [Fact]
    public void TheLockUsesNoNamedObject()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", "CrossProcessLock.cs"));
        Assert.DoesNotContain("Mutex", source);
        Assert.DoesNotContain("Global\\", source);
    }
}

public class RelayEnvelopeTests
{
    [Fact]
    public void UnwrapsPhoneEnvelope()
    {
        var inner = """{"type":"update-child","childId":"ab","locked":true}""";
        var raw = JsonSerializer.Serialize(new { from = "p1234abcd", msg = inner });
        Assert.Equal(inner, RelayEnvelope.Unwrap(raw, out var from));
        Assert.Equal("p1234abcd", from);
        Assert.Equal("update-child", RelayEnvelope.TypeOf(inner));
    }

    [Fact]
    public void BareMessageFromOlderRelayIsKept()
    {
        var raw = """{"type":"get-state","reqId":1}""";
        Assert.Equal(raw, RelayEnvelope.Unwrap(raw, out var from));
        Assert.Null(from);
    }

    [Fact]
    public void JunkIsPassedThroughForTheHandlerToRefuse()
    {
        Assert.Equal("not json", RelayEnvelope.Unwrap("not json", out _));
        Assert.Equal("?", RelayEnvelope.TypeOf("not json"));
    }
}

public class UsageCountingTests
{
    [Theory]
    [InlineData(true, false, true)]   // on screen
    [InlineData(true, true, false)]   // behind the lock screen (Win+L)
    [InlineData(false, false, false)] // disconnected or switched away
    public void OnlyUnlockedActiveSessionsCount(bool active, bool locked, bool counts) =>
        Assert.Equal(counts, RuleEngine.CountsAsUse(new UserSession(2, "kid", "PC", "S-1-5-21-1", active, locked)));
}

// Uses a scratch key under HKCU as a stand-in for the child's registry hive.
public class WebFilterRegistryTests : IDisposable
{
    private readonly string _root = @"Software\GuardianGateTests\" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _hive;
    private const string Edge = @"Software\Policies\Microsoft\Edge";
    private const string Chrome = @"Software\Policies\Google\Chrome";

    public WebFilterRegistryTests() { _hive = Registry.CurrentUser.CreateSubKey(_root); }
    public void Dispose()
    {
        _hive.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
        RemoveEmptyParent();
    }

    // The shared parent key goes too once the last test has removed its own key.
    internal static void RemoveEmptyParent(string parent = @"Software\GuardianGateTests")
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(parent))
                if (k == null || !MayRemove(k.SubKeyCount, k.ValueCount)) return;
            Registry.CurrentUser.DeleteSubKey(parent, throwOnMissingSubKey: false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
    }

    // Only a key with nothing left in it is removed: another test may still be using its own key below it.
    internal static bool MayRemove(int subKeys, int values) => subKeys == 0 && values == 0;

    [Fact]
    public void LeavesOtherBrowserPoliciesAlone()
    {
        using (var k = _hive.CreateSubKey(Edge)) k.SetValue("HomepageLocation", "https://school.example");

        WebFilterApplier.ApplyTo(_hive, new WebFilterSettings(Blocked: new() { "bad.com" }));
        using (var k = _hive.OpenSubKey(Edge)!)
        {
            Assert.Equal("https://school.example", k.GetValue("HomepageLocation"));
            using var list = k.OpenSubKey("URLBlocklist")!;
            Assert.Equal("bad.com", list.GetValue("1"));
            Assert.Equal(1, k.GetValue("InPrivateModeAvailability"));
        }

        WebFilterApplier.ApplyTo(_hive, null); // unlink or filter off
        using (var k = _hive.OpenSubKey(Edge)!)
        {
            Assert.Equal("https://school.example", k.GetValue("HomepageLocation"));
            Assert.Null(k.OpenSubKey("URLBlocklist"));
            Assert.Null(k.GetValue("InPrivateModeAvailability"));
        }
        Assert.Null(_hive.OpenSubKey(Chrome)); // the empty key we created is tidied up
    }

    [Fact]
    public void ShorterListDoesNotKeepOldEntries()
    {
        WebFilterApplier.ApplyTo(_hive, new WebFilterSettings(Blocked: new() { "a.com", "b.com", "c.com" }));
        WebFilterApplier.ApplyTo(_hive, new WebFilterSettings(Blocked: new() { "a.com" }));
        using var list = _hive.OpenSubKey(Chrome + @"\URLBlocklist")!;
        Assert.Single(list.GetValueNames());
    }
}

// The tests above leave no empty HKCU\Software\GuardianGateTests behind (no registry needed for this check).
public class RegistryCleanupTests
{
    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 0, false)]
    [InlineData(0, 1, false)]
    public void OnlyAnEmptyParentKeyIsRemoved(int subKeys, int values, bool removed) =>
        Assert.Equal(removed, WebFilterRegistryTests.MayRemove(subKeys, values));
}
