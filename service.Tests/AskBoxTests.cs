using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

// The child's request is kept on disk: the settings window (another process) sees and answers it.
[Collection("data-dir")]
public class AskBoxTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-ask-" + Guid.NewGuid().ToString("N"));
    private readonly string _sid = "S-1-5-21-" + Random.Shared.Next(100000, 999999);

    public AskBoxTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void ARequestIsKeptInAFileAndAnsweredFromThere()
    {
        Assert.Null(AskBox.Send(_sid, 30, "homework", "maths", DateTime.Now));
        Assert.True(File.Exists(Path.Combine(_dir, "asks.json")));
        // Another process only has the file: what it reads is the waiting request.
        var text = File.ReadAllText(Path.Combine(_dir, "asks.json"));
        Assert.Contains("pending", text);
        Assert.Equal("pending", AskBox.For(_sid)!.Status);
        Assert.True(AskBox.Answer(_sid, 30));
        Assert.Equal("approved", AskBox.Json(_sid)!["status"]!.GetValue<string>());
        Assert.Equal(30, AskBox.Json(_sid)!["given"]!.GetValue<int>());
        Assert.False(AskBox.Answer(_sid, 30)); // nothing waiting any more
    }

    [Fact]
    public void TheDayCountSurvives()
    {
        var now = DateTime.Now;
        for (var i = 0; i < AskBox.MaxPerDay; i++)
        {
            Assert.Null(AskBox.Send(_sid, 15, "game", null, now));
            AskBox.Withdraw(_sid);
        }
        Assert.Equal(0, AskBox.Left(_sid, DateOnly.FromDateTime(now)));
        Assert.Equal("limit", AskBox.Send(_sid, 15, "game", null, now));
        Assert.Contains("\"Count\":3", File.ReadAllText(Path.Combine(_dir, "asks.json")));
    }

    [Fact]
    public void AnAnswerWithNoMinutesIsANo()
    {
        Assert.Null(AskBox.Send(_sid, 60, "call", null, DateTime.Now));
        Assert.Equal("pending", AskBox.Send(_sid, 60, "call", null, DateTime.Now));
        Assert.True(AskBox.Answer(_sid, 0));
        Assert.Equal("denied", AskBox.For(_sid)!.Status);
        AskBox.Dismiss(_sid);
        Assert.Null(AskBox.For(_sid));
    }
}
