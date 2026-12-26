using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace GuardianGate.Service;

// Per child: sites to block, or "only these sites", plus safe search and no private windows.
public record WebFilterSettings(
    bool On = true,
    List<string>? Blocked = null,
    List<string>? OnlyAllowed = null,   // when set and not empty, everything else is blocked
    bool SafeSearch = true,
    bool NoPrivateWindows = true)
{
    // Fields written by a newer version are kept as they are (like ChildLink.Extra).
    [System.Text.Json.Serialization.JsonExtensionData] public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; init; }

    // The "only these sites" list while "block these sites" is chosen, so switching back finds it again.
    // Never used for the browser rules; missing in older files.
    public List<string>? KeptOnlyAllowed { get; init; }
}

// Turns the settings into browser policy values. Pure logic, so it can be tested without a registry.
public static class WebFilterPolicy
{
    private static readonly Regex Host = new(@"^(?=.{1,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$", RegexOptions.Compiled);

    // Accepts "Example.com", "https://www.example.com/page", "*.example.com" and returns "example.com" (www is dropped,
    // subdomains are covered by the browser's own matching). Returns null when it is not a usable domain.
    public static string? NormalizeDomain(string input)
    {
        var s = (input ?? "").Trim().ToLowerInvariant();
        s = Regex.Replace(s, @"^[a-z]+://", "");
        s = s.Split('/', '?', '#')[0].Split(':')[0];
        if (s.StartsWith("*.")) s = s[2..];
        if (s.StartsWith("www.")) s = s[4..];
        return Host.IsMatch(s) ? s : null;
    }

    // Browsers that do not read the Edge and Chrome policies, so the website rules do not apply in them.
    // Matched on whole words of the app name the child's window reports (file description or process name).
    private static readonly Regex OtherBrowser = new(@"\b(firefox|brave|opera|vivaldi|tor browser|chromium)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsOtherBrowser(string? appName) => !string.IsNullOrWhiteSpace(appName) && OtherBrowser.IsMatch(appName);

    public static List<string> CleanList(IEnumerable<string>? raw) =>
        (raw ?? Enumerable.Empty<string>()).Select(NormalizeDomain).Where(d => d != null).Select(d => d!).Distinct().Order().ToList();

    public record Plan(List<string> Blocklist, List<string> Allowlist, bool SafeSearch, bool NoPrivate);

    public static Plan? Build(WebFilterSettings? w)
    {
        if (w == null || !w.On) return null;
        var allow = CleanList(w.OnlyAllowed);
        var block = allow.Count > 0 ? new List<string> { "*" } : CleanList(w.Blocked);
        return new Plan(block, allow, w.SafeSearch, w.NoPrivateWindows);
    }

    // The values GuardianGate manages in one browser's policy key: the two lists and the DWORD switches.
    public record Snapshot(List<string> Blocklist, List<string> Allowlist, Dictionary<string, int> Values);

    // What the key should hold for this plan (null plan: none of our values).
    public static Snapshot Expected(Plan? plan, bool edge)
    {
        var values = new Dictionary<string, int>();
        if (plan?.SafeSearch == true)
        {
            values["ForceGoogleSafeSearch"] = 1;
            if (edge) values["ForceBingSafeSearch"] = 2;
            values["ForceYouTubeRestrict"] = 2;
        }
        if (plan?.NoPrivate == true) values[edge ? "InPrivateModeAvailability" : "IncognitoModeAvailability"] = 1;
        return new Snapshot(plan?.Blocklist ?? new(), plan?.Allowlist ?? new(), values);
    }

    // True when the key already holds exactly what the plan asks for, so nothing is rewritten (no gap in the lists).
    public static bool Same(Plan? plan, bool edge, Snapshot read)
    {
        var want = Expected(plan, edge);
        return want.Blocklist.SequenceEqual(read.Blocklist) && want.Allowlist.SequenceEqual(read.Allowlist)
            && want.Values.Count == read.Values.Count && want.Values.All(kv => read.Values.TryGetValue(kv.Key, out var v) && v == kv.Value);
    }
}

// Writes the plan into the child's own registry hive, where a standard user cannot change it
// (the Policies key is writable only by administrators). Edge and Chrome both read these policies.
// Firefox and other browsers are not covered.
public static class WebFilterApplier
{
    private static readonly string[] Browsers = { @"Software\Policies\Microsoft\Edge", @"Software\Policies\Google\Chrome" };

    // Returns false when the child's registry is not loaded (nobody is signed in), so the caller retries on the next tick.
    public static bool Apply(string sid, WebFilterSettings? settings)
    {
        using var hive = Registry.Users.OpenSubKey(sid, writable: true);
        if (hive == null) return false;
        // Checked again every few minutes; only rewritten when something changed it.
        var plan = WebFilterPolicy.Build(settings);
        if (Browsers.All(path => WebFilterPolicy.Same(plan, path.EndsWith("Edge"), Read(hive, path)))) return true;
        ApplyTo(hive, settings);
        return true;
    }

    // Our values as they are in the registry now.
    public static WebFilterPolicy.Snapshot Read(RegistryKey hive, string path)
    {
        using var key = hive.OpenSubKey(path);
        var values = new Dictionary<string, int>();
        if (key == null) return new(new(), new(), values);
        foreach (var name in ManagedValues)
            if (key.GetValue(name) is int v) values[name] = v;
        return new(ReadList(key, "URLBlocklist"), ReadList(key, "URLAllowlist"), values);
    }

    private static List<string> ReadList(RegistryKey parent, string name)
    {
        using var k = parent.OpenSubKey(name);
        if (k == null) return new();
        return k.GetValueNames().Select(n => (ok: int.TryParse(n, out var i), i, n)).OrderBy(x => x.ok ? x.i : int.MaxValue)
            .Select(x => k.GetValue(x.n)?.ToString() ?? "").ToList();
    }

    // Only the values GuardianGate manages are removed and rewritten. Any other browser policy a parent set stays.
    private static readonly string[] ManagedLists = { "URLBlocklist", "URLAllowlist" };
    private static readonly string[] ManagedValues =
        { "ForceGoogleSafeSearch", "ForceBingSafeSearch", "ForceYouTubeRestrict", "InPrivateModeAvailability", "IncognitoModeAvailability" };

    public static void ApplyTo(RegistryKey hive, WebFilterSettings? settings)
    {
        var plan = WebFilterPolicy.Build(settings);
        foreach (var path in Browsers)
        {
            var edge = path.EndsWith("Edge");
            using (var existing = hive.OpenSubKey(path, writable: true))
            {
                if (existing != null)
                {
                    foreach (var list in ManagedLists) existing.DeleteSubKeyTree(list, throwOnMissingSubKey: false);
                    foreach (var value in ManagedValues) existing.DeleteValue(value, throwOnMissingValue: false);
                }
            }
            if (plan == null)
            {
                using (var left = hive.OpenSubKey(path))
                    if (left == null || left.ValueCount > 0 || left.SubKeyCount > 0) continue;
                hive.DeleteSubKey(path, throwOnMissingSubKey: false); // tidy up an empty key we created
                continue;
            }
            using var key = hive.CreateSubKey(path);
            WriteList(key, "URLBlocklist", plan.Blocklist);
            WriteList(key, "URLAllowlist", plan.Allowlist);
            if (plan.SafeSearch)
            {
                key.SetValue("ForceGoogleSafeSearch", 1, RegistryValueKind.DWord);
                if (edge) key.SetValue("ForceBingSafeSearch", 2, RegistryValueKind.DWord);
                key.SetValue("ForceYouTubeRestrict", 2, RegistryValueKind.DWord);
            }
            if (plan.NoPrivate)
                key.SetValue(edge ? "InPrivateModeAvailability" : "IncognitoModeAvailability", 1, RegistryValueKind.DWord);
        }
    }

    private static void WriteList(RegistryKey parent, string name, List<string> items)
    {
        if (items.Count == 0) return;
        using var k = parent.CreateSubKey(name);
        for (var i = 0; i < items.Count; i++) k.SetValue((i + 1).ToString(), items[i], RegistryValueKind.String);
    }
}
