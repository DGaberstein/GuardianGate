using System.Reflection;
using System.Text.Json.Nodes;
using GuardianGate.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GuardianGate.Service.Tests;

// The "now" line of the parent's Today page: whether a child is signed in and at the PC, and the name of the app
// in front. The name only, and not at all when the parent turned it off.
[Collection("data-dir")]
public class LiveNowTests : IDisposable
{
    private const string Kai = "S-1-5-21-5", Mia = "S-1-5-21-6", Pin = "482916";
    private const int Session = 3;
    private static readonly DateTime T0 = new(2026, 11, 9, 16, 0, 0); // Monday afternoon
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-live-" + Guid.NewGuid().ToString("N"));
    private readonly FakePcHost _host = new() { Now = T0 };
    private readonly SettingsStore _store = new();
    private readonly UsageStore _usage;
    private readonly ChildSessions _children = new();
    private readonly LiveNow _live = new();
    private readonly RulesWorker _worker;

    public LiveNowTests()
    {
        Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir);
        _store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", Kai, 60, BedtimeOn: false), new ChildLink("mia", "Mia", Mia, 60, BedtimeOn: false) }));
        _usage = new UsageStore();
        _host.AccountList.Add(new WinAccount("Kai", Kai, false));
        _host.AccountList.Add(new WinAccount("Mia", Mia, false));
        _host.SessionList.Add(new UserSession(Session, "Kai", "PC", Kai, Active: true));
        _worker = new RulesWorker(NullLogger<RulesWorker>.Instance, _host, _store, _usage, _children, new ActivityStore(), new Alerts(), _live);
    }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static string Source(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "service", file));
    private string LivePath => Path.Combine(_dir, "live.json");
    private DateTime Utc => _host.Now.ToUniversalTime();

    // The child's window says which app is in front; then the rules make their pass.
    private void Pass(string? app = "Minecraft", int seconds = 0)
    {
        _host.Now = T0.AddSeconds(seconds);
        if (app != null) _children.Report(Session, Kai, overlayShown: false, overlayInFront: false, _host.Now, app: app);
        _worker.RunTick(5);
    }

    // What a phone is told about Kai (the service answers phones from its memory).
    private CommandHandler Phone() => new(_store, () => _host.AccountList, _usage.Get, () => _host.Now, live: _live.For);
    private JsonNode? KaiNow() => Phone().State()["children"]![0]!["now"];

    [Fact]
    public void AtThePcTheParentSeesTheAppInFront()
    {
        Pass();
        Assert.Equal(new LiveChild(true, true, "Minecraft"), _live.For(Kai));
        var now = KaiNow()!;
        Assert.True(now["signedIn"]!.GetValue<bool>());
        Assert.True(now["atPc"]!.GetValue<bool>());
        Assert.Equal("Minecraft", now["app"]!.GetValue<string>());
        Assert.True(Phone().State()["showAppNow"]!.GetValue<bool>());

        Pass("Microsoft Edge", 5);
        Assert.Equal("Microsoft Edge", KaiNow()!["app"]!.GetValue<string>());
    }

    [Fact]
    public void WithTheChoiceOffNoAppNameIsKeptOrSent()
    {
        _store.Update(s => s with { ShowAppNow = false });
        Pass();
        Assert.Equal(new LiveChild(true, true, null), _live.For(Kai)); // at the PC, and that is all
        Assert.Null(KaiNow()!["app"]);
        Assert.True(KaiNow()!["atPc"]!.GetValue<bool>());
        Assert.False(Phone().State()["showAppNow"]!.GetValue<bool>());
        Assert.DoesNotContain("Minecraft", File.ReadAllText(LivePath));
    }

    [Fact]
    public void TurningTheChoiceOffHidesTheNameAtOnce()
    {
        Pass();
        Assert.Equal("Minecraft", KaiNow()!["app"]!.GetValue<string>());
        // before the next pass of the rules: the answer to the change itself no longer names the app
        var pc = new CommandHandler(_store, () => _host.AccountList, _usage.Get, () => _host.Now, pcWindow: true, live: _live.For);
        var off = pc.Handle("""{"type":"set-options","showAppNow":false}""");
        Assert.False(off["showAppNow"]!.GetValue<bool>());
        Assert.Null(off["children"]![0]!["now"]!["app"]);
        Assert.True(off["children"]![0]!["now"]!["atPc"]!.GetValue<bool>());
        Pass(seconds: 5);
        Assert.Null(_live.For(Kai)!.App);
        // and on again
        Assert.True(pc.Handle("""{"type":"set-options","showAppNow":true}""")["showAppNow"]!.GetValue<bool>());
        Pass(seconds: 10);
        Assert.Equal("Minecraft", KaiNow()!["app"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(true, true)]   // behind the lock screen (Win+L)
    [InlineData(false, false)] // behind the sign-in screen: another account is on the screen
    public void AwayFromThePcNoAppIsNamed(bool active, bool locked)
    {
        _host.SessionList[0] = _host.SessionList[0] with { Active = active, Locked = locked };
        Pass(); // the child's window may still say which app is in front
        Assert.Equal(new LiveChild(true, false, null), _live.For(Kai));
        var now = KaiNow()!;
        Assert.True(now["signedIn"]!.GetValue<bool>());
        Assert.False(now["atPc"]!.GetValue<bool>());
        Assert.Null(now["app"]);
    }

    [Fact]
    public void WithoutASessionTheChildIsNotSignedIn()
    {
        Pass();
        Assert.Equal(new LiveChild(false, false, null), _live.For(Mia)); // Mia has no session
        _host.SessionList.Clear();
        Pass(app: null, seconds: 5);
        Assert.Equal(new LiveChild(false, false, null), _live.For(Kai));
        Assert.False(KaiNow()!["signedIn"]!.GetValue<bool>());

        // a child that is no longer linked is no longer known
        _store.Update(s => s with { Links = s.Links.Where(l => l.Sid != Mia).ToList() });
        Pass(app: null, seconds: 10);
        Assert.Null(_live.For(Mia));
    }

    [Fact]
    public void WhenTheChildsWindowIsSilentTheAppIsNotGuessed()
    {
        Pass();
        Pass(app: null, seconds: 60); // no word from the window for a minute
        Assert.Equal(new LiveChild(true, true, null), _live.For(Kai));
    }

    [Fact]
    public void TwoSessionsOfOneChildCountAsAtThePcWhenOneIs()
    {
        _host.SessionList[0] = _host.SessionList[0] with { Active = false };
        _host.SessionList.Add(new UserSession(Session + 1, "Kai", "PC", Kai, Active: true));
        _children.Report(Session + 1, Kai, overlayShown: false, overlayInFront: false, _host.Now, app: "Paint");
        Pass(app: null);
        Assert.Equal(new LiveChild(true, true, "Paint"), _live.For(Kai));
    }

    [Fact]
    public void TheSettingsWindowReadsWhatTheServiceWroteDown()
    {
        _host.Now = DateTime.Now; // the settings window compares with the PC's clock
        _children.Report(Session, Kai, overlayShown: false, overlayInFront: false, _host.Now, app: "Minecraft");
        _worker.RunTick(5);
        Assert.True(File.Exists(LivePath));
        Assert.Equal(new LiveChild(true, true, "Minecraft"), LiveFile.For(Kai));
        Assert.Equal(new LiveChild(false, false, null), LiveFile.For(Mia));
        Assert.Null(LiveFile.For("S-1-5-21-999"));

        // the handler of the settings window, as PcBridge makes it
        var window = new CommandHandler(_store, () => _host.AccountList, UsageStore.Fresh, () => _host.Now, ActivityStore.Fresh, pcWindow: true, live: LiveFile.For);
        Assert.Equal("Minecraft", window.State()["children"]![0]!["now"]!["app"]!.GetValue<string>());
        Assert.Contains("pcWindow: true, live: Preview.On ? Preview.SampleLive : LiveFile.For);", Source("PcBridge.cs"));
    }

    [Fact]
    public void AFileThatIsTooOldSaysNothingAboutNow()
    {
        Pass();
        Assert.Equal(new LiveChild(true, true, "Minecraft"), LiveFile.For(Kai, Utc));
        Assert.Equal(new LiveChild(true, true, "Minecraft"), LiveFile.For(Kai, Utc.AddSeconds(90)));
        // the service writes at least every 30 seconds: after 90 it is not running, and nothing is better than something old
        Assert.Null(LiveFile.For(Kai, Utc.AddSeconds(91)));
        Assert.Null(LiveFile.For(Kai, Utc.AddHours(-1))); // the clock was set back: wait for the next writing
        Assert.Equal(TimeSpan.FromSeconds(90), LiveFile.MaxAge);

        // without the file there is no line, and the state says so with an empty "now"
        File.Delete(LivePath);
        File.Delete(LivePath + ".bak");
        Assert.Null(LiveFile.For(Kai, Utc));
        var window = new CommandHandler(_store, () => _host.AccountList, (_, _) => 0, () => _host.Now, pcWindow: true, live: sid => LiveFile.For(sid, Utc));
        var kai = window.State()["children"]![0]!.AsObject();
        Assert.True(kai.ContainsKey("now"));
        Assert.Null(kai["now"]);
    }

    [Fact]
    public void TheFileIsWrittenWhenItChangedAndAtLeastEveryThirtySeconds()
    {
        DateTime Written() => JsonNode.Parse(File.ReadAllText(LivePath))!["At"]!.GetValue<DateTime>().ToUniversalTime();
        Pass();
        Assert.Equal(T0.ToUniversalTime(), Written());
        for (var s = 5; s <= 25; s += 5) Pass(seconds: s);
        Assert.Equal(T0.ToUniversalTime(), Written()); // nothing changed: not written again
        Pass(seconds: 30);
        Assert.Equal(T0.AddSeconds(30).ToUniversalTime(), Written()); // still running: written again
        Pass("Paint", 35);
        Assert.Equal(T0.AddSeconds(35).ToUniversalTime(), Written()); // another app: written at once
        Assert.Contains("Paint", File.ReadAllText(LivePath));
        Assert.Equal(TimeSpan.FromSeconds(30), LiveNow.WriteEvery);
        Assert.True(LiveNow.WriteEvery < LiveFile.MaxAge);
    }

    [Fact]
    public void TheRulesGoOnWhenTheFileCannotBeWritten()
    {
        Directory.CreateDirectory(LivePath); // something is in the way: live.json cannot be written
        Pass();
        Pass(seconds: 5);
        Assert.Equal(10, _usage.Get(Kai, DateOnly.FromDateTime(T0)));        // both passes counted the time
        Assert.Equal(new LiveChild(true, true, "Minecraft"), _live.For(Kai)); // the phones are answered from memory
        Assert.Null(LiveFile.For(Kai, Utc));                                  // the settings window shows no line
        Assert.Empty(_host.Reports);

        // out of the way again: the next pass writes the file
        Directory.Delete(LivePath);
        Pass(seconds: 10);
        Assert.Equal(new LiveChild(true, true, "Minecraft"), LiveFile.For(Kai, Utc));
    }

    [Fact]
    public void ASettingsFileWithoutTheChoiceMeansOn()
    {
        File.WriteAllText(Path.Combine(_dir, "settings.json"),
            "{\"Links\":[{\"ChildId\":\"kai\",\"ChildName\":\"Kai\",\"Sid\":\"" + Kai + "\",\"DailyLimitMinutes\":60,\"BedtimeOn\":false}],\"Version\":2}");
        File.Delete(Path.Combine(_dir, "settings.json.bak"));
        var store = new SettingsStore();
        Assert.Null(store.Load().ShowAppNow);
        var worker = new RulesWorker(NullLogger<RulesWorker>.Instance, _host, store, _usage, _children, new ActivityStore(), new Alerts(), _live);
        _children.Report(Session, Kai, overlayShown: false, overlayInFront: false, _host.Now, app: "Minecraft");
        worker.RunTick(5);
        Assert.Equal("Minecraft", _live.For(Kai)!.App);
        var state = new CommandHandler(store, () => _host.AccountList, _usage.Get, () => _host.Now, live: _live.For).State();
        Assert.True(state["showAppNow"]!.GetValue<bool>());

        // a handler that is told nothing (gg, an older caller) sends an empty "now": the state only gains fields
        var plain = new CommandHandler(store, () => _host.AccountList, _usage.Get, () => _host.Now).State()["children"]![0]!.AsObject();
        Assert.True(plain.ContainsKey("now"));
        Assert.Null(plain["now"]);

        // saved, the choice is in the file and an older version keeps it
        store.Update(s => s with { ShowAppNow = false });
        Assert.False(JsonNode.Parse(File.ReadAllText(Path.Combine(_dir, "settings.json")))!["ShowAppNow"]!.GetValue<bool>());
        Assert.False(new SettingsStore().Load().ShowAppNow);
    }

    [Fact]
    public void TheChoiceIsMadeInTheSettingsWindowOrFromAPhoneWithThePin()
    {
        var pc = new CommandHandler(_store, () => _host.AccountList, _usage.Get, () => _host.Now, pcWindow: true);
        Assert.False(pc.Handle("""{"type":"set-options","showAppNow":false}""")["showAppNow"]!.GetValue<bool>());
        Assert.False(_store.Load().ShowAppNow);
        Assert.Equal("invalid value", pc.Handle("""{"type":"set-options","showAppNow":"no"}""")["error"]!.GetValue<string>());
        // the other option of that command is left alone
        Assert.Null(_store.Load().SignOutAfterMinutes);

        // neither the settings window nor a phone: refused, as for the other option
        var other = new CommandHandler(_store, () => _host.AccountList, _usage.Get, () => _host.Now);
        Assert.Equal("pc-only", other.Handle("""{"type":"set-options","showAppNow":true}""")["error"]!.GetValue<string>());
        Assert.False(_store.Load().ShowAppNow);

        // a phone: only with the parent PIN (PhonePinTests has the wrong tries)
        Assert.Equal("needs-pin", other.Handle("""{"type":"set-options","showAppNow":true}""", fromPhone: true, phoneId: "p1")["error"]!.GetValue<string>());
        _store.Update(s => s with { ParentPin = ParentPin.Hash(Pin) });
        Assert.Equal("pin-required", other.Handle("""{"type":"set-options","showAppNow":true}""", fromPhone: true, phoneId: "p1")["error"]!.GetValue<string>());
        Assert.False(_store.Load().ShowAppNow);
        Assert.True(other.Handle($$"""{"type":"set-options","showAppNow":true,"pin":"{{Pin}}"}""", fromPhone: true, phoneId: "p1")["showAppNow"]!.GetValue<bool>());
        Assert.True(_store.Load().ShowAppNow);
    }

    // The command has two options. A message with both is taken whole or not at all: one value that cannot be used
    // saves neither.
    [Fact]
    public void AnOptionsMessageWithOneBadValueChangesNothing()
    {
        var pc = new CommandHandler(_store, () => _host.AccountList, _usage.Get, () => _host.Now, pcWindow: true);
        foreach (var bad in new[]
        {
            """{"type":"set-options","signOutAfterMinutes":30,"showAppNow":"no"}""",    // a good time, a choice that is no yes or no
            """{"type":"set-options","signOutAfterMinutes":900,"showAppNow":false}""",  // a time that is too long, a good choice
            """{"type":"set-options","signOutAfterMinutes":"soon","showAppNow":false}""",
            """{"type":"set-options","showAppNow":false,"signOutAfterMinutes":-1}""",
        })
        {
            Assert.Equal("invalid value", pc.Handle(bad)["error"]!.GetValue<string>());
            Assert.Null(_store.Load().SignOutAfterMinutes);
            Assert.Null(_store.Load().ShowAppNow);
        }

        // both good: both are saved and the answer has both
        var both = pc.Handle("""{"type":"set-options","signOutAfterMinutes":30,"showAppNow":false}""");
        Assert.Equal(30, both["signOutAfterMinutes"]!.GetValue<int>());
        Assert.False(both["showAppNow"]!.GetValue<bool>());
        Assert.Equal(30, _store.Load().SignOutAfterMinutes);
        Assert.False(_store.Load().ShowAppNow);

        // one alone leaves the other as it is
        pc.Handle("""{"type":"set-options","showAppNow":true}""");
        Assert.Equal(30, _store.Load().SignOutAfterMinutes);
        Assert.True(_store.Load().ShowAppNow);
        pc.Handle("""{"type":"set-options","signOutAfterMinutes":0}""");
        Assert.Equal(0, _store.Load().SignOutAfterMinutes);
        Assert.True(_store.Load().ShowAppNow);
        // and a message with neither changes nothing
        Assert.Equal("state", pc.Handle("""{"type":"set-options"}""")["type"]!.GetValue<string>());
        Assert.Equal(0, _store.Load().SignOutAfterMinutes);
        Assert.True(_store.Load().ShowAppNow);
    }

    [Fact]
    public void TheRulesAndBothLinksToThePhonesShareOneLiveNow()
    {
        // as Program.cs registers them: the rules fill it, the relay link and the home link answer the phones from it
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<AccountService>();
        services.AddSingleton(_ => new SettingsStore());
        services.AddSingleton<UsageStore>();
        services.AddSingleton<ActivityStore>();
        services.AddSingleton<Alerts>();
        services.AddSingleton<LiveNow>();
        services.AddSingleton<ChildSessions>();
        services.AddSingleton<IPcHost>(_host);
        services.AddSingleton<RulesWorker>();
        services.AddSingleton<RelayClient>();
        services.AddSingleton<LocalLink>();
        using var provider = services.BuildServiceProvider();
        var live = provider.GetRequiredService<LiveNow>();
        foreach (var part in new object[] { provider.GetRequiredService<RulesWorker>(), provider.GetRequiredService<RelayClient>(), provider.GetRequiredService<LocalLink>() })
            Assert.Same(live, part.GetType().GetField("_live", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(part));

        Assert.Contains("builder.Services.AddSingleton<LiveNow>();", Source("Program.cs"));
        Assert.Contains("activity: _activity.Get, live: _live.For);", Source("RelayClient.cs"));
        Assert.Contains("activity: _activity.Get, live: _live.For);", Source("LocalLink.cs"));
    }

    [Fact]
    public void ThePreviewShowsASampleAndNeverWhatHappensOnThisPc()
    {
        Assert.Equal(new LiveChild(true, true, "Minecraft"), Preview.SampleLive(Preview.KaiSid));
        Assert.Equal(new LiveChild(false, false, null), Preview.SampleLive(Preview.MiaSid));
        Assert.Null(Preview.SampleLive(Kai));
    }

    [Fact]
    public void OnlyTheNameOfTheAppIsKept()
    {
        // the child's window sends the name of the program in front, never the title of its window; the service
        // shortens it and takes control characters out before it is kept or sent
        var requests = new ChildRequests(_store, (_, _) => 0, () => _host.AccountList, new NoPasswords(), _children, () => _host.Now);
        requests.Handle(Kai, Session, JsonNode.Parse("""{"type":"status","app":"  Minecraft\u0007 "}""")!.AsObject());
        _worker.RunTick(5);
        Assert.Equal("Minecraft", _live.For(Kai)!.App);
        var window = Source("ChildWindow.cs");
        Assert.Contains("[\"app\"] = _block.Visible ? null : ForegroundApp.Name(),", window);
        var front = window[window.IndexOf("internal static class ForegroundApp", StringComparison.Ordinal)..window.IndexOf("internal sealed class WarningToast", StringComparison.Ordinal)];
        Assert.DoesNotContain("GetWindowText", front);
        Assert.DoesNotContain("MainWindowTitle", front);
    }

    private sealed class NoPasswords : IPasswordCheck { public string? Check(string user, string password) => null; }
}
