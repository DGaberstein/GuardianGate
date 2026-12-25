using System.Diagnostics;
using System.Text.Json.Nodes;
using GuardianGate.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GuardianGate.Service.Tests;

// Runs only when GG_E2E_RELAY points at a running relay (the build starts "wrangler dev" for it).
public sealed class E2EFactAttribute : FactAttribute
{
    public E2EFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GG_E2E_RELAY")))
            Skip = "set GG_E2E_RELAY to a running relay, e.g. http://127.0.0.1:8787";
    }
}

// The whole way: phone (tools/phone-sim.mjs, encrypted like the app) -> relay -> RelayClient -> CommandHandler.
[Collection("data-dir")]
public class RelayEndToEndTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-e2e-" + Guid.NewGuid().ToString("N"));
    private readonly string _sid = "S-1-5-21-" + Random.Shared.Next(100000, 999999);
    private string PhoneFile => Path.Combine(_dir, "phone.json");

    public RelayEndToEndTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "tools", "phone-sim.mjs"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("tools/phone-sim.mjs not found");
    }

    private (int Exit, string Out) Phone(params string[] args)
    {
        var root = RepoRoot();
        var psi = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = root };
        psi.ArgumentList.Add(Path.Combine(root, "tools", "phone-sim.mjs"));
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["GG_PHONE_FILE"] = PhoneFile;
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(40_000)) { p.Kill(); return (-1, "timeout"); }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }

    private JsonObject Send(params string[] args)
    {
        var (exit, output) = Phone(new[] { "send" }.Concat(args).ToArray());
        Assert.True(exit == 0, "phone-sim send failed: " + output);
        return JsonNode.Parse(output)!.AsObject();
    }

    private int ExtraToday(SettingsStore store) => RuleEngine.ExtraToday(store.Load().Links.Single(), DateOnly.FromDateTime(DateTime.Now));

    [E2EFact]
    public async Task PhoneRelayPcCountsOnceKeepsTheCapAndAnswersTheChild()
    {
        var relay = Environment.GetEnvironmentVariable("GG_E2E_RELAY")!.TrimEnd('/');
        var store = new SettingsStore();
        store.Save(new FamilySettings(new() { new ChildLink("kai", "Kai", _sid, 60) }));
        var (_, link) = await RelayConfigStore.NewPairingAsync(relay);

        var client = new RelayClient(NullLogger<RelayClient>.Instance, store, new AccountService(), new UsageStore(), new ActivityStore(), new Alerts());
        using var stop = new CancellationTokenSource();
        await client.StartAsync(stop.Token);
        try
        {
            var (pairExit, pairOut) = Phone("pair", link, "E2E phone");
            Assert.True(pairExit == 0, pairOut);

            // The PC may need a moment to connect.
            JsonObject? state = null;
            for (var i = 0; i < 10 && state == null; i++)
            {
                var (exit, output) = Phone("send", "type=get-state");
                if (exit == 0) state = JsonNode.Parse(output)!.AsObject(); else await Task.Delay(2000);
            }
            Assert.Equal("state", state!["type"]!.GetValue<string>());
            Assert.Equal(180, state["children"]![0]!["extraCapMinutes"]!.GetValue<int>());

            // The same command id twice ("Try again"): counted once.
            Send("type=extra-time", "childId=kai", "minutes=30", "cmdId=e2e-1");
            Send("type=extra-time", "childId=kai", "minutes=30", "cmdId=e2e-1");
            Assert.Equal(30, ExtraToday(store));

            // A recorded message sent again is refused (no answer).
            Send("type=get-state", "id=e2e-recorded");
            Assert.NotEqual(0, Phone("send", "type=get-state", "id=e2e-recorded").Exit);

            // The child asks on the PC; the parent answers on the phone.
            Assert.Null(AskBox.Send(_sid, 30, "homework", null, DateTime.Now));
            var answered = Send("type=answer-ask", "childId=kai", "minutes=30", "cmdId=e2e-2");
            Assert.Equal("approved", answered["children"]![0]!["ask"]!["status"]!.GetValue<string>());
            Assert.Equal(60, ExtraToday(store));

            // The cap holds.
            Send("type=extra-time", "childId=kai", "minutes=240", "cmdId=e2e-3");
            Assert.Equal(180, ExtraToday(store));
            var full = Send("type=extra-time", "childId=kai", "minutes=15", "cmdId=e2e-4");
            Assert.Equal("extra-cap", full["error"]!.GetValue<string>());
            Assert.Equal(180, ExtraToday(store));
        }
        finally
        {
            stop.Cancel();
            await client.StopAsync(CancellationToken.None);
        }
    }
}
