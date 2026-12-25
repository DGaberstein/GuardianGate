using System.Text.Json.Nodes;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class WebFilterTests
{
    [Theory]
    [InlineData("Example.COM", "example.com")]
    [InlineData("https://www.example.com/path?x=1", "example.com")]
    [InlineData("*.sub.example.org", "sub.example.org")]
    [InlineData("example.com:8080", "example.com")]
    public void Normalizes(string input, string expected) => Assert.Equal(expected, WebFilterPolicy.NormalizeDomain(input));

    [Theory]
    [InlineData("")] [InlineData("localhost")] [InlineData("not a domain")] [InlineData("a..com")] [InlineData("-bad.com")]
    public void RejectsJunk(string input) => Assert.Null(WebFilterPolicy.NormalizeDomain(input));

    [Fact]
    public void BlockListIsCleanedAndDeduplicated()
    {
        var plan = WebFilterPolicy.Build(new WebFilterSettings(Blocked: new() { "A.com", "www.a.com", "junk", "b.org" }))!;
        Assert.Equal(new[] { "a.com", "b.org" }, plan.Blocklist);
        Assert.Empty(plan.Allowlist);
    }

    [Fact]
    public void OnlyAllowedBlocksEverythingElse()
    {
        var plan = WebFilterPolicy.Build(new WebFilterSettings(Blocked: new() { "a.com" }, OnlyAllowed: new() { "school.edu" }))!;
        Assert.Equal(new[] { "*" }, plan.Blocklist);
        Assert.Equal(new[] { "school.edu" }, plan.Allowlist);
    }

    [Fact]
    public void OffMeansNoPlan() => Assert.Null(WebFilterPolicy.Build(new WebFilterSettings(On: false)));

    [Theory]
    [InlineData("Firefox", true)] [InlineData("Mozilla Firefox", true)] [InlineData("firefox", true)]
    [InlineData("Brave Browser", true)] [InlineData("Opera Internet Browser", true)] [InlineData("Opera GX Internet Browser", true)]
    [InlineData("Vivaldi", true)] [InlineData("Tor Browser", true)] [InlineData("Chromium", true)]
    [InlineData("Microsoft Edge", false)] [InlineData("Google Chrome", false)] [InlineData("Minecraft", false)]
    [InlineData("Operation Tango", false)] [InlineData("Notepad", false)] [InlineData("", false)]
    public void OtherBrowsersAreRecognised(string app, bool other) => Assert.Equal(other, WebFilterPolicy.IsOtherBrowser(app));

    [Fact]
    public void TheRegistryIsOnlyRewrittenWhenItDiffers()
    {
        var plan = WebFilterPolicy.Build(new WebFilterSettings(Blocked: new() { "a.com", "b.org" }))!;
        var edge = WebFilterPolicy.Expected(plan, edge: true);
        Assert.Equal(1, edge.Values["InPrivateModeAvailability"]);
        Assert.Equal(2, edge.Values["ForceBingSafeSearch"]);
        Assert.True(WebFilterPolicy.Same(plan, true, edge));
        var chrome = WebFilterPolicy.Expected(plan, edge: false);
        Assert.Equal(1, chrome.Values["IncognitoModeAvailability"]);
        Assert.False(chrome.Values.ContainsKey("ForceBingSafeSearch"));

        Assert.False(WebFilterPolicy.Same(plan, true, edge with { Blocklist = new() { "a.com" } }));
        var noPrivate = new Dictionary<string, int>(edge.Values); noPrivate.Remove("InPrivateModeAvailability");
        Assert.False(WebFilterPolicy.Same(plan, true, edge with { Values = noPrivate }));
        Assert.False(WebFilterPolicy.Same(null, true, edge)); // unlinked: our values must go
        Assert.True(WebFilterPolicy.Same(null, true, new WebFilterPolicy.Snapshot(new(), new(), new())));
    }
}

[Collection("data-dir")]
public class CommandHandlerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-test-" + Guid.NewGuid().ToString("N"));
    private static readonly WinAccount Kid = new("kid", "S-1-5-21-1", false);
    private static readonly DateTime Now = new(2026, 11, 9, 15, 0, 0);

    public CommandHandlerTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private CommandHandler Make(int usedSeconds = 0) =>
        new(new SettingsStore(), () => new() { Kid }, (_, _) => usedSeconds, () => Now);

    private static string Id(JsonObject state) => state["children"]![0]!["childId"]!.GetValue<string>();

    [Fact]
    public void LinkThenUpdateThenStateRoundTrip()
    {
        var h = Make(600);
        var s = h.Handle("""{"type":"link","user":"KID","name":"Mia","limitMinutes":90,"reqId":7}""");
        Assert.Equal("state", s["type"]!.GetValue<string>());
        Assert.Equal(7, s["reqId"]!.GetValue<int>());
        Assert.Equal(80, s["children"]![0]!["minutesLeft"]!.GetValue<int>());

        s = h.Handle("{\"type\":\"update-child\",\"childId\":\"" + Id(s) + "\",\"limitMinutes\":30,\"locked\":true,\"web\":{\"blocked\":[\"bad.com\",\"junk\"]}}");
        var c = s["children"]![0]!;
        Assert.Equal(30, c["limitMinutes"]!.GetValue<int>());
        Assert.Equal("Locked", c["status"]!.GetValue<string>());
        Assert.Equal("bad.com", c["web"]!["blocked"]![0]!.GetValue<string>());
        Assert.Single(c["web"]!["blocked"]!.AsArray());
    }

    [Fact]
    public void ExtraTimeAddsForToday()
    {
        var h = Make(0);
        var id = Id(h.Handle("""{"type":"link","user":"kid","limitMinutes":60}"""));
        var s = h.Handle($$"""{"type":"extra-time","childId":"{{id}}","minutes":30}""");
        Assert.Equal(90, s["children"]![0]!["minutesLeft"]!.GetValue<int>());
    }

    [Fact]
    public void UnknownThingsAreRefused()
    {
        var h = Make();
        Assert.Equal("error", h.Handle("not json")["type"]!.GetValue<string>());
        Assert.Equal("error", h.Handle("""{"type":"link","user":"nobody"}""")["type"]!.GetValue<string>());
        Assert.Equal("error", h.Handle("""{"type":"update-child","childId":"zzz"}""")["type"]!.GetValue<string>());
        Assert.Equal("error", h.Handle("""{"type":"format-disk"}""")["type"]!.GetValue<string>());
    }

    [Fact]
    public void BadTimeValueGivesErrorNotCrash()
    {
        var h = Make();
        var id = Id(h.Handle("""{"type":"link","user":"kid"}"""));
        Assert.Equal("error", h.Handle($$"""{"type":"update-child","childId":"{{id}}","bedtimeStart":"banana"}""")["type"]!.GetValue<string>());
    }
}
