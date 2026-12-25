using System.Net;
using System.Text.Json.Nodes;
using GuardianGate.Service;
using Xunit;

namespace GuardianGate.Service.Tests;

public class DnsFilterTests
{
    [Fact]
    public void LevelsUseCloudflareFamilyDns()
    {
        Assert.Equal(new[] { "1.1.1.2", "1.0.0.2" }, DnsFilter.ServersFor(DnsFilter.Malware)!.V4);
        Assert.Equal(new[] { "1.1.1.3", "1.0.0.3" }, DnsFilter.ServersFor(DnsFilter.Family)!.V4);
        Assert.Equal("2606:4700:4700::1113", DnsFilter.ServersFor(DnsFilter.Family)!.V6[0]);
        Assert.Null(DnsFilter.ServersFor(DnsFilter.Off));
        Assert.Null(DnsFilter.ServersFor("nonsense"));
        Assert.Equal(DnsFilter.Off, DnsFilter.Normalize(null));
        Assert.Equal(DnsFilter.Off, DnsFilter.Normalize("strict"));
    }

    [Theory]
    [InlineData("1.1.1.3,1.0.0.3", true)]
    [InlineData("1.1.1.3 1.0.0.3", true)]
    [InlineData("1.1.1.3", false)]
    [InlineData("", false)]
    [InlineData("8.8.8.8,1.1.1.3", false)]
    public void RecognisesTheFilterServers(string registryValue, bool matches) =>
        Assert.Equal(matches, DnsFilter.Matches(registryValue, DnsFilter.ServersFor(DnsFilter.Family)!.V4));

    [Theory]
    [InlineData("1.1.1.3,1.0.0.3", "", true, false)]  // IPv6 adapter with only IPv4 filtered: names still resolve around it
    [InlineData("1.1.1.3,1.0.0.3", "2606:4700:4700::1113,2606:4700:4700::1003", true, true)]
    [InlineData("1.1.1.3,1.0.0.3", "", false, true)]  // adapter without IPv6
    [InlineData("", "2606:4700:4700::1113,2606:4700:4700::1003", true, false)]
    public void TheFilterCheckLooksAtIPv6Too(string v4, string v6, bool hasV6, bool inPlace) =>
        Assert.Equal(inPlace, DnsFilter.InPlaceFor(v4, v6, hasV6, DnsFilter.ServersFor(DnsFilter.Family)!));

    [Fact]
    public void TurningTheFilterOffPutsBackTheEarlierBrowserPolicies()
    {
        var saved = new DnsFilter.PolicyBackup(new()
        {
            new(DnsFilter.EdgePolicy, "DnsOverHttpsMode", "secure", null),   // the parent had set this
            new(DnsFilter.ChromePolicy, "DnsOverHttpsMode", null, null),     // nothing there before
            new(DnsFilter.FirefoxPolicy, "Enabled", null, null),
            new(DnsFilter.FirefoxPolicy, "Locked", null, null),
        }, FirefoxKeyExisted: false);
        var actions = DnsFilter.RestoreActions(saved);
        Assert.Equal(new DnsFilter.PolicyAction[]
        {
            new(DnsFilter.EdgePolicy, "DnsOverHttpsMode", "secure", null),
            new(DnsFilter.ChromePolicy, "DnsOverHttpsMode", null, null),
            new(DnsFilter.FirefoxPolicy, "Enabled", null, null),
            new(DnsFilter.FirefoxPolicy, "Locked", null, null),
            new(DnsFilter.FirefoxPolicy, null, null, null), // the Firefox key was ours: removed when empty
        }, actions);
    }

    [Fact]
    public void AFirefoxKeyThatWasThereStaysWithItsValues()
    {
        var saved = new DnsFilter.PolicyBackup(new()
        {
            new(DnsFilter.FirefoxPolicy, "Enabled", null, 1),
            new(DnsFilter.FirefoxPolicy, "Locked", null, null),
        }, FirefoxKeyExisted: true);
        Assert.Equal(new DnsFilter.PolicyAction[]
        {
            new(DnsFilter.FirefoxPolicy, "Enabled", null, 1),
            new(DnsFilter.FirefoxPolicy, "Locked", null, null),
        }, DnsFilter.RestoreActions(saved));
    }

    [Fact]
    public void WithoutABackupOnlyGuardianGatesOwnValuesAreRemoved()
    {
        var actions = DnsFilter.RestoreActions(null);
        Assert.All(actions.Where(a => a.Name != null), a => Assert.NotNull(a.OnlyIf));
        Assert.Contains(new DnsFilter.PolicyAction(DnsFilter.EdgePolicy, "DnsOverHttpsMode", null, null, "off"), actions);
        Assert.Contains(new DnsFilter.PolicyAction(DnsFilter.FirefoxPolicy, "Locked", null, null, 1), actions);
    }

    [Fact]
    public void TheSecureDnsBlockNeverBlocksTheFilterItself()
    {
        var list = DnsFilter.ResolverBlockList;
        foreach (var ip in new[] { "1.1.1.1", "1.0.0.1", "8.8.8.8", "8.8.4.4", "9.9.9.9", "149.112.112.112", "208.67.222.222", "208.67.220.220", "94.140.14.14", "94.140.15.15",
                                   "2606:4700:4700::1111", "2001:4860:4860::8888", "2620:fe::fe" })
            Assert.Contains(ip, list);
        foreach (var level in new[] { DnsFilter.Malware, DnsFilter.Family })
            foreach (var ip in DnsFilter.ServersFor(level)!.V4.Concat(DnsFilter.ServersFor(level)!.V6))
                Assert.DoesNotContain(ip, list);
        Assert.All(list, ip => Assert.True(IPAddress.TryParse(ip, out _), ip));
    }
    [Theory]
    [InlineData("192.168.1.20", true)] [InlineData("10.0.0.5", true)] [InlineData("172.16.0.1", true)] [InlineData("172.31.255.1", true)]
    [InlineData("172.32.0.1", false)] [InlineData("8.8.8.8", false)] [InlineData("100.64.0.1", false)] [InlineData("127.0.0.1", false)]
    public void PrivateAddresses(string ip, bool isPrivate) => Assert.Equal(isPrivate, DnsFilter.IsPrivateAddress(IPAddress.Parse(ip)));

    [Fact]
    public void HomeLinkListensOnlyOnPrivateAddresses()
    {
        var urls = LocalLink.PrivateUrls(new[] { IPAddress.Parse("192.168.1.20"), IPAddress.Parse("84.12.3.4"), IPAddress.Parse("fe80::1"), IPAddress.Parse("10.0.0.2") });
        Assert.Equal(new[] { "ws://10.0.0.2:47190/gg/", "ws://192.168.1.20:47190/gg/" }, urls);
    }
}

[Collection("data-dir")]
public class DnsSettingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-dns-" + Guid.NewGuid().ToString("N"));
    public DnsSettingTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void PhoneCanSetTheWholePcFilter()
    {
        var store = new SettingsStore();
        var h = new CommandHandler(store, () => new(), (_, _) => 0);
        Assert.Equal("off", h.State()["dnsFilter"]!.GetValue<string>());
        var s = h.Handle("""{"type":"set-dns","level":"family","reqId":3}""");
        Assert.Equal("family", s["dnsFilter"]!.GetValue<string>());
        Assert.Equal("family", new SettingsStore().Load().DnsFilter);
        Assert.Equal("error", h.Handle("""{"type":"set-dns","level":"everything"}""")["type"]!.GetValue<string>());
    }

    [Fact]
    public void OlderSettingsMeanFilterAndHomeLinkOff()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), """{"Links":[],"Version":2}""");
        var s = new SettingsStore().Load();
        Assert.Null(s.DnsFilter);
        Assert.False(s.LocalLink);
        new SettingsStore().Update(x => x with { LocalLink = true, DnsFilter = "malware" });
        var again = new SettingsStore().Load();
        Assert.True(again.LocalLink);
        Assert.Equal("malware", again.DnsFilter);
    }
}

public class HomeLinkAdmitTests
{
    [Fact]
    public void OnlyPairedPhonesAreLetIn()
    {
        var bound = new[] { "p1", "p2" };
        Assert.True(LocalLink.Admit("p1", bound));
        Assert.False(LocalLink.Admit("p3", bound)); // a stranger, even one holding a pairing key from a QR code
        Assert.False(LocalLink.Admit(null, bound));
        Assert.False(LocalLink.Admit("p1", Array.Empty<string>()));
    }

    [Fact]
    public void TenRefusedMessagesBlockThatAddressForTenMinutes()
    {
        var at = new DateTime(2026, 11, 9, 15, 0, 0);
        var limit = new LocalLink.Limiter();
        for (var i = 0; i < 9; i++) limit.Refused("192.168.1.50", at.AddSeconds(i));
        Assert.False(limit.Blocked("192.168.1.50", at.AddSeconds(10)));
        limit.Refused("192.168.1.50", at.AddSeconds(10));
        Assert.True(limit.Blocked("192.168.1.50", at.AddSeconds(11)));
        Assert.False(limit.Blocked("192.168.1.51", at.AddSeconds(11))); // only that address
        Assert.True(limit.Blocked("192.168.1.50", at.AddMinutes(10)));
        Assert.False(limit.Blocked("192.168.1.50", at.AddMinutes(10).AddSeconds(11)));
    }

    [Fact]
    public void RefusalsSpreadOverMoreThanTenMinutesDoNotBlock()
    {
        var at = new DateTime(2026, 11, 9, 15, 0, 0);
        var limit = new LocalLink.Limiter();
        for (var i = 0; i < 20; i++) limit.Refused("10.0.0.9", at.AddMinutes(i * 2));
        Assert.False(limit.Blocked("10.0.0.9", at.AddMinutes(40)));
    }
}

[Collection("data-dir")]
public class PhoneLastSeenTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gg-last-" + Guid.NewGuid().ToString("N"));
    public PhoneLastSeenTests() { Environment.SetEnvironmentVariable("GUARDIANGATE_DATA", _dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void OnlyPairedPhonesAreNotedAndRemovedOnesAreDropped()
    {
        PhoneLastSeen.Note("p1", "lock", true, null, new[] { "p1", "p2" });
        PhoneLastSeen.Note("p2", "lock", true, null, new[] { "p1", "p2" });
        PhoneLastSeen.Note("stranger", "?", false, "wrong key", new[] { "p1", "p2" });
        Assert.Null(PhoneLastSeen.For("stranger"));
        Assert.NotNull(PhoneLastSeen.For("p1"));
        PhoneLastSeen.Note("p2", "unlock", true, null, new[] { "p2" }); // p1 was removed
        Assert.Null(PhoneLastSeen.For("p1"));
        Assert.Equal("unlock", PhoneLastSeen.For("p2")!.Type);
    }

    [Fact]
    public void ThePhoneListShowsPhonesKnownOnlyOnThisPc()
    {
        var relay = new List<RelayConfigStore.PhoneInfo> { new("p1", "Mum", 1, true), new("p9", "Old", 2, false) };
        var list = PhoneList.Merge(relay, new[] { "p1", "p2" });
        Assert.Equal(new[] { "p1", "p9", "p2" }, list.Select(p => p.Info.Id));
        Assert.True(list.Single(p => p.Info.Id == "p1").OnRelay);
        Assert.False(list.Single(p => p.Info.Id == "p2").OnRelay);
        Assert.True(list.Single(p => p.Info.Id == "p9").OnRelay);
    }
}
