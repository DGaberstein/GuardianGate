using System.Text.Json.Nodes;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

// The settings window, the phones and the PC show the same numbers: the settings window reads the service's
// files as they are now, and the phones get the state when it changed.
[Collection("data-dir")]
public class InStepTests : IDisposable
{
    private const string Kai = "S-1-5-21-5";
    private static readonly DateTime Now = new(2026, 11, 9, 16, 0, 0); // a Monday afternoon
    private static readonly DateOnly Day = DateOnly.FromDateTime(Now);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-step-" + Guid.NewGuid().ToString("N"));
    private readonly SettingsStore _store = new();

    public InStepTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 120, BedtimeOn: false) }));
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static string Source(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", file));
    private static JsonNode Child(JsonObject state) => state["children"]![0]!;

    [Fact]
    public void TheSettingsWindowSeesTimeUsedAfterItWasOpened()
    {
        // the handler of the settings window, made once when the window opens (PcBridge)
        var window = new CommandHandler(_store, () => new() { new("Kai", Kai, false) }, UsageStore.Fresh, () => Now, ActivityStore.Fresh, pcWindow: true);
        Assert.Equal(0, Child(window.State())["usedMinutes"]!.GetValue<int>());
        Assert.Equal(120, Child(window.State())["minutesLeft"]!.GetValue<int>());

        // the service, another program, counts on and writes its files
        var usage = new UsageStore();
        var activity = new ActivityStore();
        usage.Add(Kai, Day, 25 * 60);
        usage.Flush();
        activity.AddApp(Kai, Day, "Minecraft", 25 * 60);
        activity.Flush();
        Assert.Equal(25, Child(window.State())["usedMinutes"]!.GetValue<int>());
        Assert.Equal(95, Child(window.State())["minutesLeft"]!.GetValue<int>());
        var report = window.Handle("""{"type":"get-report","childId":"kai","days":1}""");
        Assert.Equal(25, report["days"]![0]!["usedMinutes"]!.GetValue<int>());
        Assert.Equal("Minecraft", report["days"]![0]!["apps"]![0]!["app"]!.GetValue<string>());

        // and on again (the count gets a digit more, so the file differs also within one tick of the file clock)
        usage.Add(Kai, Day, 150 * 60);
        usage.Flush();
        Assert.Equal(175, Child(window.State())["usedMinutes"]!.GetValue<int>());
        Assert.Equal("OutOfTime", Child(window.State())["status"]!.GetValue<string>());

        var bridge = Source("PcBridge.cs");
        Assert.Contains("new CommandHandler(_store, _accounts.ListAccounts, UsageStore.Fresh,", bridge);
        Assert.Contains("activity: ActivityStore.Fresh, pcWindow: true);", bridge);
        Assert.DoesNotContain("new UsageStore()", bridge);    // a store of its own knows only the moment it was made
        Assert.DoesNotContain("new ActivityStore()", bridge);
    }

    [Fact]
    public void AFileIsReadAgainOnlyWhenItChanged()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "numbers.json");
        var file = new FreshFile<Dictionary<string, int>>(() => path);
        Assert.Null(file.Read(out var none));
        Assert.Equal(DateTime.MinValue, none);

        AtomicFile.Write(path, """{"a":1}""");
        Assert.Equal(1, file.Read(out var written)!["a"]);
        Assert.Equal(File.GetLastWriteTimeUtc(path), written);

        // other content with the same length and the same write time: the file is not read
        File.WriteAllText(path, """{"a":2}""");
        File.SetLastWriteTimeUtc(path, written);
        Assert.Equal(1, file.Read()!["a"]);
        // a new write time: read
        File.SetLastWriteTimeUtc(path, written.AddSeconds(2));
        Assert.Equal(2, file.Read()!["a"]);
        // a new length: read
        File.WriteAllText(path, """{"a":30}""");
        File.SetLastWriteTimeUtc(path, written.AddSeconds(2));
        Assert.Equal(30, file.Read()!["a"]);

        // not readable at this moment: what was read before stays, and the next look reads again
        File.WriteAllText(path, "{\"a\":");
        Assert.Equal(30, file.Read()!["a"]);
        File.WriteAllText(path, """{"a":400}""");
        Assert.Equal(400, file.Read()!["a"]);

        File.Delete(path);
        Assert.Null(file.Read());
    }

    [Fact]
    public void AnotherFolderIsNotAnsweredFromTheOldOne()
    {
        // the tests and the preview keep their files in a folder of their own
        Directory.CreateDirectory(_dir);
        var folder = _dir;
        var file = new FreshFile<Dictionary<string, int>>(() => Path.Combine(folder, "numbers.json"));
        AtomicFile.Write(Path.Combine(folder, "numbers.json"), """{"a":1}""");
        Assert.Equal(1, file.Read()!["a"]);
        folder = Path.Combine(_dir, "other");
        Assert.Null(file.Read());
    }

    [Fact]
    public void ThePhonesGetTheStateWhenItChangedAndNotOtherwise()
    {
        var usage = new UsageStore();
        var handler = new CommandHandler(_store, () => new() { new("Kai", Kai, false) }, usage.Get, () => Now);
        var feed = new StateFeed();
        Assert.True(feed.Changed(handler.State()));   // the first one after connecting
        Assert.False(feed.Changed(handler.State()));  // nothing new: nothing is sent
        Assert.False(feed.Changed(handler.State()));

        usage.Add(Kai, Day, 5);
        Assert.True(feed.Changed(handler.State()));   // the child's time runs: 119 minutes left
        usage.Add(Kai, Day, 50);
        Assert.False(feed.Changed(handler.State()));  // the same minute: nothing is sent
        usage.Add(Kai, Day, 5);
        Assert.True(feed.Changed(handler.State()));   // a minute of time used
        Assert.False(feed.Changed(handler.State()));

        // a change made on the PC itself: the settings window, gg, the child's screen
        _store.Update(s => s with { Links = s.Links.Select(l => l with { Locked = true }).ToList() });
        Assert.True(feed.Changed(handler.State()));
        Assert.False(feed.Changed(handler.State()));
    }

    [Fact]
    public void SealingTheStateForAPhoneDoesNotMakeTheNextOneNew()
    {
        var key = PhoneCrypto.NewKey();
        var file = new PhoneKeyFile(new() { ["p1"] = PhoneCrypto.ToBase64Url(key) }, new());
        var phones = new PhoneChannel("fam", () => file, f => file = f(file));
        var handler = new CommandHandler(_store, () => new() { new("Kai", Kai, false) }, (_, _) => 0, () => Now);
        var feed = new StateFeed();
        var state = handler.State();
        Assert.True(feed.Changed(state));
        Assert.NotNull(phones.Seal("p1", state)); // adds a time and an id, which differ every time
        Assert.NotNull(state["id"]);
        Assert.False(feed.Changed(handler.State()));
    }

    [Fact]
    public void ThePcLooksEveryFiveSecondsInsteadOfSendingEveryMinute()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), StateFeed.Every);
        var relay = Source("RelayClient.cs");
        Assert.Contains("if (!feed.Changed(state)) return;", relay);
        Assert.Contains("await Task.Delay(StateFeed.Every, linked.Token);", relay);
        Assert.DoesNotContain("TimeSpan.FromSeconds(60)", relay);
    }
}
