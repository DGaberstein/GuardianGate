using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Win32;

namespace GuardianGate.Service;

// A web filter for the whole PC: every account, every browser and app. It points the PC's network adapters at
// Cloudflare's free filtering DNS and stops browsers from going around it with their own "secure DNS".
// Standard accounts cannot change DNS settings. The original settings are kept and put back when it is off.
public static class DnsFilter
{
    public const string Off = "off", Malware = "malware", Family = "family";
    public static readonly string[] Levels = { Off, Malware, Family };

    public record Servers(string[] V4, string[] V6);

    public static Servers? ServersFor(string? level) => level switch
    {
        Malware => new(new[] { "1.1.1.2", "1.0.0.2" }, new[] { "2606:4700:4700::1112", "2606:4700:4700::1002" }),
        Family => new(new[] { "1.1.1.3", "1.0.0.3" }, new[] { "2606:4700:4700::1113", "2606:4700:4700::1003" }),
        _ => null,
    };

    public static string Normalize(string? level) => Levels.Contains(level) ? level! : Off;

    // The registry lists static DNS servers as "a,b" or "a b"; empty means "from the network (DHCP)".
    public static string[] Parse(string? value) =>
        (value ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);

    public static bool Matches(string? current, string[] wanted) => Parse(current).SequenceEqual(wanted, StringComparer.OrdinalIgnoreCase);

    private record Saved(string V4, string V6);
    private static string BackupPath => Path.Combine(ProtectedFolder.Dir, "dns-backup.json");
    private const string V4Key = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\";
    private const string V6Key = @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\";

    // Adapters that carry real traffic: up, not loopback or tunnels.
    private static IEnumerable<NetworkInterface> Adapters() => NetworkInterface.GetAllNetworkInterfaces().Where(n =>
        n.OperationalStatus == OperationalStatus.Up &&
        n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) &&
        n.Supports(NetworkInterfaceComponent.IPv4));

    private static string ReadNameServer(string root, string id)
    {
        using var k = Registry.LocalMachine.OpenSubKey(root + id);
        return k?.GetValue("NameServer") as string ?? "";
    }

    // Brings the PC in line with the chosen level. Cheap when nothing changed (it only reads the registry),
    // so the service calls it every minute: a new adapter (USB Wi-Fi, a hotspot) gets the filter too.
    public static List<string> Apply(string? level)
    {
        Preview.Guard(Txt.S("changing the DNS settings", "DNS-Einstellungen ändern"));
        var changes = new List<string>();
        var servers = ServersFor(Normalize(level));
        var backup = AtomicFile.ReadJson<Dictionary<string, Saved>>(BackupPath) ?? new();
        var backupChanged = false;

        foreach (var nic in Adapters())
        {
            var id = nic.Id;
            int index;
            try { index = nic.GetIPProperties().GetIPv4Properties().Index; } catch (NetworkInformationException) { continue; }
            var v4 = ReadNameServer(V4Key, id);
            var v6 = ReadNameServer(V6Key, id);

            if (servers != null)
            {
                if (InPlaceFor(v4, v6, nic.Supports(NetworkInterfaceComponent.IPv6), servers)) continue;
                if (!backup.ContainsKey(id)) { backup[id] = new Saved(v4, v6); backupChanged = true; }
                SetServers("ipv4", index, servers.V4);
                if (nic.Supports(NetworkInterfaceComponent.IPv6)) SetServers("ipv6", index, servers.V6);
                changes.Add($"{nic.Name}: filter DNS");
            }
            else if (backup.TryGetValue(id, out var saved))
            {
                SetServers("ipv4", index, Parse(saved.V4));
                if (nic.Supports(NetworkInterfaceComponent.IPv6)) SetServers("ipv6", index, Parse(saved.V6));
                backup.Remove(id); backupChanged = true;
                changes.Add($"{nic.Name}: DNS restored");
            }
        }
        if (backupChanged) { ProtectedFolder.Ensure(); AtomicFile.Write(BackupPath, JsonSerializer.Serialize(backup)); }
        BrowserSecureDns(off: servers != null);
        return changes;
    }

    // An empty list means "from the network" again.
    private static void SetServers(string family, int index, string[] servers)
    {
        if (servers.Length == 0) { Netsh("interface", family, "set", "dnsservers", $"name={index}", "source=dhcp"); return; }
        Netsh("interface", family, "set", "dnsservers", $"name={index}", "source=static", $"address={servers[0]}", "register=primary", "validate=no");
        for (var i = 1; i < servers.Length; i++)
            Netsh("interface", family, "add", "dnsservers", $"name={index}", $"address={servers[i]}", $"index={i + 1}", "validate=no");
    }

    private static void Netsh(params string[] args)
    {
        var psi = new ProcessStartInfo("netsh.exe") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
    }

    // Browsers can send DNS over HTTPS to a server of their choice, which would skip the filter. These
    // machine-wide policies turn that off in Edge, Chrome and Firefox while the filter is on.
    private static void BrowserSecureDns(bool off)
    {
        foreach (var path in new[] { @"SOFTWARE\Policies\Microsoft\Edge", @"SOFTWARE\Policies\Google\Chrome" })
        {
            if (off) { using var k = Registry.LocalMachine.CreateSubKey(path); k.SetValue("DnsOverHttpsMode", "off"); }
            else { using var k = Registry.LocalMachine.OpenSubKey(path, writable: true); k?.DeleteValue("DnsOverHttpsMode", throwOnMissingValue: false); }
        }
        const string firefox = @"SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS";
        if (off)
        {
            using var k = Registry.LocalMachine.CreateSubKey(firefox);
            k.SetValue("Enabled", 0, RegistryValueKind.DWord);
            k.SetValue("Locked", 1, RegistryValueKind.DWord);
        }
        else Registry.LocalMachine.DeleteSubKeyTree(firefox, throwOnMissingSubKey: false);
    }

    // An adapter whose static DNS is exactly one of GuardianGate's filter sets.
    private static bool IsOwnSet(string value)
    {
        var set = Parse(value);
        return set.Length > 0 && new[] { Malware, Family }.Any(l => set.SequenceEqual(ServersFor(l)!.V4, StringComparer.OrdinalIgnoreCase)
                                                                    || set.SequenceEqual(ServersFor(l)!.V6, StringComparer.OrdinalIgnoreCase));
    }

    public static bool UsesOwnServers() => Adapters().Any(n => IsOwnSet(ReadNameServer(V4Key, n.Id)) || IsOwnSet(ReadNameServer(V6Key, n.Id)));

    // Leftover clean-up when the backup is gone: adapters still set to the filter go back to "from the network".
    public static void ClearOwnServers()
    {
        foreach (var nic in Adapters())
        {
            int index;
            try { index = nic.GetIPProperties().GetIPv4Properties().Index; } catch (NetworkInformationException) { continue; }
            if (IsOwnSet(ReadNameServer(V4Key, nic.Id))) SetServers("ipv4", index, Array.Empty<string>());
            if (IsOwnSet(ReadNameServer(V6Key, nic.Id))) SetServers("ipv6", index, Array.Empty<string>());
        }
    }

    public static bool BrowserPoliciesLeft()
    {
        foreach (var path in new[] { @"SOFTWARE\Policies\Microsoft\Edge", @"SOFTWARE\Policies\Google\Chrome" })
        {
            using var k = Registry.LocalMachine.OpenSubKey(path);
            if (k?.GetValue("DnsOverHttpsMode") != null) return true;
        }
        using var ff = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS");
        return ff != null;
    }

    // Whether this PC currently uses the filter servers (for the check list).
    public static bool InPlace(string? level)
    {
        var servers = ServersFor(Normalize(level));
        if (servers == null) return true;
        return Adapters().All(n => InPlaceFor(ReadNameServer(V4Key, n.Id), ReadNameServer(V6Key, n.Id), n.Supports(NetworkInterfaceComponent.IPv6), servers));
    }

    // One adapter is filtered when its IPv4 servers are the filter's and, if it has IPv6, its IPv6 servers too.
    internal static bool InPlaceFor(string? v4, string? v6, bool hasV6, Servers s) => Matches(v4, s.V4) && (!hasV6 || Matches(v6, s.V6));

    // 10.x, 172.16-31.x and 192.168.x: addresses only used inside a home or office network.
    public static bool IsPrivateAddress(System.Net.IPAddress a)
    {
        if (a.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = a.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }
}
