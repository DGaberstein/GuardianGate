using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Win32;

namespace GuardianGate.Service;

// A web filter for the whole PC: every account, every browser and app. It points the PC's network adapters at
// Cloudflare's free filtering DNS and stops browsers from going around it with their own "secure DNS"
// (browser policies, and a firewall rule that blocks well-known public DNS servers while the filter is on).
// Standard accounts cannot change DNS settings. The original settings are kept and put back when it is off.
// VPNs and secure-DNS servers that are not on the list still go around it.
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
    private static string PolicyBackupPath => Path.Combine(ProtectedFolder.Dir, "dns-policy-backup.json");

    public const string EdgePolicy = @"SOFTWARE\Policies\Microsoft\Edge", ChromePolicy = @"SOFTWARE\Policies\Google\Chrome",
        FirefoxPolicy = @"SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS";

    // One browser policy value as it was before the filter was turned on. Text and Number both null: it was not there.
    public record PolicyValue(string Path, string Name, string? Text, int? Number);
    public record PolicyBackup(List<PolicyValue> Values, bool FirefoxKeyExisted);
    // Set a value (Text or Number), delete it (both null), or with Name null: delete the key when it is empty.
    // OnlyIf: only when the value is exactly this now (GuardianGate's own value, when there is no backup).
    public record PolicyAction(string Path, string? Name, string? Text, int? Number, object? OnlyIf = null);

    // The values GuardianGate writes while the filter is on.
    private static readonly (string Path, string Name, object Value)[] OwnPolicies =
    {
        (EdgePolicy, "DnsOverHttpsMode", "off"), (ChromePolicy, "DnsOverHttpsMode", "off"),
        (FirefoxPolicy, "Enabled", 0), (FirefoxPolicy, "Locked", 1),
    };

    // What turning the filter off does to the browser policies: exactly the earlier values come back. Without a
    // backup (a filter turned on by an older version) only values that are still GuardianGate's own are removed.
    public static List<PolicyAction> RestoreActions(PolicyBackup? saved)
    {
        if (saved == null)
            return OwnPolicies.Select(p => new PolicyAction(p.Path, p.Name, null, null, p.Value))
                .Append(new PolicyAction(FirefoxPolicy, null, null, null)).ToList();
        var actions = saved.Values.Select(v => new PolicyAction(v.Path, v.Name, v.Text, v.Number)).ToList();
        if (!saved.FirefoxKeyExisted) actions.Add(new PolicyAction(FirefoxPolicy, null, null, null));
        return actions;
    }

    // Well-known public DNS servers (also used for DNS over HTTPS), blocked by the firewall while the filter is on,
    // so a browser or app with its own secure DNS cannot simply use them. Never the filter's own 1.1.1.2 / 1.1.1.3.
    public static readonly string[] ResolverBlockList =
    {
        "1.1.1.1", "1.0.0.1", "2606:4700:4700::1111", "2606:4700:4700::1001",                 // Cloudflare (unfiltered)
        "8.8.8.8", "8.8.4.4", "2001:4860:4860::8888", "2001:4860:4860::8844",                 // Google
        "9.9.9.9", "149.112.112.112", "2620:fe::fe", "2620:fe::9",                            // Quad9
        "208.67.222.222", "208.67.220.220", "2620:119:35::35", "2620:119:53::53",             // OpenDNS
        "94.140.14.14", "94.140.15.15", "2a10:50c0::ad1:ff", "2a10:50c0::ad2:ff",             // AdGuard
    };
    public const string ResolverBlockRule = "GuardianGate secure DNS block";
    private static bool? _blockOn;              // what this program last did with the rule (null: not yet)
    private static DateTime _blockChecked = DateTime.MinValue;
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
        }
        // Off: every adapter in the backup gets its DNS back, also ones that are down or unplugged right now.
        if (servers == null)
            foreach (var (id, saved) in backup.ToList())
            {
                var change = Restore(id, saved);
                backup.Remove(id); backupChanged = true;
                changes.Add(change);
            }
        if (backupChanged) { ProtectedFolder.Ensure(); AtomicFile.Write(BackupPath, JsonSerializer.Serialize(backup)); }
        BrowserSecureDns(off: servers != null);
        ResolverBlock(on: servers != null, changes);
        return changes;
    }

    // An adapter Windows knows (up or down) is set with netsh; one that only has its registry entry gets the
    // registry value back; one that is gone completely is dropped from the backup.
    private static string Restore(string id, Saved saved)
    {
        var nic = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Id == id);
        int? index = null;
        try { index = nic?.GetIPProperties().GetIPv4Properties()?.Index; } catch (NetworkInformationException) { }
        if (nic != null && index != null)
        {
            SetServers("ipv4", index.Value, Parse(saved.V4));
            if (nic.Supports(NetworkInterfaceComponent.IPv6)) SetServers("ipv6", index.Value, Parse(saved.V6));
            return $"{nic.Name}: DNS restored";
        }
        var found = false;
        foreach (var (root, value) in new[] { (V4Key, saved.V4), (V6Key, saved.V6) })
        {
            using var k = Registry.LocalMachine.OpenSubKey(root + id, writable: true);
            if (k == null) continue;
            found = true;
            k.SetValue("NameServer", string.Join(",", Parse(value)), RegistryValueKind.String);
        }
        return found ? $"adapter {id}: DNS restored in the registry (not connected now)" : $"adapter {id} no longer exists; its DNS backup was dropped";
    }

    // The firewall block for public secure-DNS servers: added while the filter is on (checked again every
    // 10 minutes), removed when it is off.
    private static void ResolverBlock(bool on, List<string> changes)
    {
        if (on)
        {
            if (_blockOn == true && DateTime.UtcNow - _blockChecked < TimeSpan.FromMinutes(10)) return;
            _blockChecked = DateTime.UtcNow;
            if (!ResolverBlockExists())
            {
                Netsh("advfirewall", "firewall", "add", "rule", $"name={ResolverBlockRule}", "dir=out", "action=block",
                    "remoteip=" + string.Join(",", ResolverBlockList));
                changes.Add("public secure-DNS servers blocked");
            }
            _blockOn = true;
        }
        else if (_blockOn != false)
        {
            RemoveResolverBlock();
            _blockOn = false;
        }
    }

    public static void RemoveResolverBlock() => Netsh("advfirewall", "firewall", "delete", "rule", $"name={ResolverBlockRule}");

    public static bool ResolverBlockExists()
    {
        var psi = new ProcessStartInfo(NetshExe) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "advfirewall", "firewall", "show", "rule", $"name={ResolverBlockRule}" }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        return p.ExitCode == 0; // netsh returns 1 when no rule has that name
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
        var psi = new ProcessStartInfo(NetshExe) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
    }

    // netsh from System32 by its full path, never one found first on the PATH.
    internal static string NetshExe => Path.Combine(Environment.SystemDirectory, "netsh.exe");

    // Browsers can send DNS over HTTPS to a server of their choice, which would skip the filter. These
    // machine-wide policies turn that off in Edge, Chrome and Firefox while the filter is on. The values that
    // were there before are saved first (dns-policy-backup.json) and put back exactly when the filter is off.
    private static void BrowserSecureDns(bool off)
    {
        if (off)
        {
            if (!File.Exists(PolicyBackupPath))
            {
                ProtectedFolder.Ensure();
                AtomicFile.Write(PolicyBackupPath, JsonSerializer.Serialize(ReadPolicies()));
            }
            foreach (var (path, name, value) in OwnPolicies)
            {
                using var k = Registry.LocalMachine.CreateSubKey(path);
                if (value is int n) k.SetValue(name, n, RegistryValueKind.DWord); else k.SetValue(name, (string)value, RegistryValueKind.String);
            }
            return;
        }
        var saved = File.Exists(PolicyBackupPath) ? AtomicFile.ReadJson<PolicyBackup>(PolicyBackupPath) : null;
        foreach (var a in RestoreActions(saved)) Run(a);
        if (File.Exists(PolicyBackupPath)) File.Delete(PolicyBackupPath);
    }

    private static PolicyBackup ReadPolicies()
    {
        var values = new List<PolicyValue>();
        foreach (var (path, name, _) in OwnPolicies)
        {
            using var k = Registry.LocalMachine.OpenSubKey(path);
            var v = k?.GetValue(name);
            values.Add(new PolicyValue(path, name, v as string, v is int n ? n : null));
        }
        using var ff = Registry.LocalMachine.OpenSubKey(FirefoxPolicy);
        return new PolicyBackup(values, ff != null);
    }

    private static void Run(PolicyAction a)
    {
        if (a.Name == null)
        {
            using (var k = Registry.LocalMachine.OpenSubKey(a.Path))
                if (k == null || k.ValueCount > 0 || k.SubKeyCount > 0) return;
            Registry.LocalMachine.DeleteSubKey(a.Path, throwOnMissingSubKey: false);
            return;
        }
        using var key = Registry.LocalMachine.OpenSubKey(a.Path, writable: true);
        if (a.OnlyIf != null && !Equals(key?.GetValue(a.Name), a.OnlyIf)) return;
        if (a.Text != null || a.Number != null)
        {
            using var w = key ?? Registry.LocalMachine.CreateSubKey(a.Path);
            if (a.Number is int n) w.SetValue(a.Name, n, RegistryValueKind.DWord); else w.SetValue(a.Name, a.Text!, RegistryValueKind.String);
        }
        else key?.DeleteValue(a.Name, throwOnMissingValue: false);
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

    // GuardianGate's own secure-DNS policies are still there (a parent's own values do not count).
    public static bool BrowserPoliciesLeft()
    {
        if (File.Exists(PolicyBackupPath)) return true;
        foreach (var (path, name, value) in OwnPolicies.Where(p => p.Path != FirefoxPolicy))
        {
            using var k = Registry.LocalMachine.OpenSubKey(path);
            if (Equals(k?.GetValue(name), value)) return true;
        }
        using var ff = Registry.LocalMachine.OpenSubKey(FirefoxPolicy);
        return ff != null && Equals(ff.GetValue("Enabled"), 0) && Equals(ff.GetValue("Locked"), 1);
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
