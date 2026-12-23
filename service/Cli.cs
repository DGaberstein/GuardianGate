using System.Text.Json;

namespace GuardianGate.Service;

// Setup commands for running GuardianGate without the phone app (for example on a test PC).
// Run from an administrator prompt. The service picks up changes within 30 seconds.
public static class Cli
{
    public static readonly string[] Commands = { "list-accounts", "link", "unlink", "lock", "unlock", "status", "web", "relay-setup", "relay-invite",
        "phones", "phone-remove", "check", "sessions", "restore-system", "help" };

    public static int Run(string[] args)
    {
        try { return RunCommand(args); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException
                                       || ex is System.Runtime.InteropServices.COMException { HResult: unchecked((int)0x80070005) }
                                       || ex is System.ComponentModel.Win32Exception { NativeErrorCode: 5 })
        {
            return Fail("Access denied. Run this in an administrator PowerShell (right-click, Run as administrator).");
        }
        catch (HttpRequestException ex)
        {
            return Fail($"Could not reach the relay: {ex.Message}");
        }
    }

    private static int RunCommand(string[] args)
    {
        var accounts = new AccountService();
        var store = new SettingsStore();
        var cmd = args[0];
        var opt = ParseOptions(args.Skip(1));

        switch (cmd)
        {
            case "help":
                Console.WriteLine(Help);
                return 0;

            case "list-accounts":
                foreach (var a in accounts.ListAccounts())
                    Console.WriteLine($"{a.Name,-24} {(a.IsAdministrator ? "ADMIN   " : "standard")} {a.Sid}");
                return 0;

            case "link":
            {
                if (!opt.TryGetValue("user", out var user)) return Fail("Missing --user <windows account name>");
                var acct = accounts.ListAccounts().FirstOrDefault(a => a.Name.Equals(user, StringComparison.OrdinalIgnoreCase));
                if (acct == null) return Fail($"No enabled local account named '{user}'. Try: list-accounts");
                if (acct.IsAdministrator)
                    Console.WriteLine($"WARNING: '{acct.Name}' is an administrator and can switch the protection off. Use a standard account.");

                var limit = int.Parse(opt.GetValueOrDefault("limit", "120"));
                TimeOnly? bs = null, be = null;
                if (opt.TryGetValue("bedtime", out var bt))
                {
                    var parts = bt.Split('-');
                    if (parts.Length != 2) return Fail("--bedtime must look like 21:00-07:00");
                    bs = TimeOnly.Parse(parts[0]); be = TimeOnly.Parse(parts[1]);
                }
                var name = opt.GetValueOrDefault("name", acct.Name);
                var settings = store.Load();
                var links = settings.Links.Where(l => l.Sid != acct.Sid).ToList();
                links.Add(new ChildLink(Guid.NewGuid().ToString("N")[..8], name, acct.Sid, limit,
                    BedtimeOn: bs != null, BedtimeStart: bs, BedtimeEnd: be));
                store.Save(new FamilySettings(links));
                Console.WriteLine($"Linked {acct.Name} as '{name}': {limit} min a day" + (bs != null ? $", bedtime {bs:HH\\:mm}-{be:HH\\:mm}" : ", no bedtime"));
                return 0;
            }

            case "unlink":
            case "lock":
            case "unlock":
            {
                if (!opt.TryGetValue("user", out var user)) return Fail("Missing --user <windows account name>");
                var acct = accounts.ListAccounts().FirstOrDefault(a => a.Name.Equals(user, StringComparison.OrdinalIgnoreCase));
                if (acct == null) return Fail($"No enabled local account named '{user}'.");
                var settings = store.Load();
                if (!settings.Links.Any(l => l.Sid == acct.Sid)) return Fail($"'{user}' is not linked.");
                var links = cmd == "unlink"
                    ? settings.Links.Where(l => l.Sid != acct.Sid).ToList()
                    : settings.Links.Select(l => l.Sid == acct.Sid ? l with { Locked = cmd == "lock" } : l).ToList();
                store.Save(new FamilySettings(links));
                if (cmd == "unlink") try { WebFilterApplier.Apply(acct.Sid, null); } catch { }
                Console.WriteLine($"{cmd} done for {user}");
                return 0;
            }

            case "web":
            {
                if (!opt.TryGetValue("user", out var user)) return Fail("Missing --user");
                var acct = accounts.ListAccounts().FirstOrDefault(a => a.Name.Equals(user, StringComparison.OrdinalIgnoreCase));
                var settings = store.Load();
                var link = acct == null ? null : settings.Links.FirstOrDefault(l => l.Sid == acct.Sid);
                if (link == null) return Fail($"'{user}' is not linked. Use: link --user {user}");
                var w = link.Web ?? new WebFilterSettings();
                if (opt.TryGetValue("block", out var b)) w = w with { Blocked = WebFilterPolicy.CleanList(b.Split(',')) };
                if (opt.TryGetValue("only", out var o)) w = w with { OnlyAllowed = WebFilterPolicy.CleanList(o.Split(',')) };
                if (opt.TryGetValue("safesearch", out var ss)) w = w with { SafeSearch = ss == "on" };
                if (opt.TryGetValue("private-windows", out var pw)) w = w with { NoPrivateWindows = pw == "off" };
                if (opt.TryGetValue("filter", out var f)) w = w with { On = f == "on" };
                store.Save(new FamilySettings(settings.Links.Select(l => l.Sid == acct!.Sid ? l with { Web = w } : l).ToList()));
                Console.WriteLine($"Web filter for {user}: {(w.On ? "on" : "off")}, blocked: {string.Join(' ', w.Blocked ?? new())}, " +
                                  $"only-allowed: {string.Join(' ', w.OnlyAllowed ?? new())}, safe search {(w.SafeSearch ? "on" : "off")}, " +
                                  $"private windows {(w.NoPrivateWindows ? "blocked" : "allowed")}. Applies the next time the child is signed in (within 30 s).");
                return 0;
            }

            case "relay-setup":
            {
                var url = opt.GetValueOrDefault("url", "https://guardiangate-relay.dgaberstein.workers.dev");
                if (RelayConfigStore.Load() != null && !opt.ContainsKey("force"))
                    return Fail("Already set up. Use relay-invite for a new phone code, or add --force to start over.");
                var code = RelayConfigStore.CreateFamilyAsync(url).GetAwaiter().GetResult();
                Console.WriteLine($"Relay set up. Pairing code for the phone (valid 10 minutes): {code}");
                return 0;
            }

            case "relay-invite":
            {
                var cfg = RelayConfigStore.Load();
                if (cfg == null) return Fail("Run relay-setup first.");
                Console.WriteLine($"Pairing code (valid 10 minutes): {RelayConfigStore.NewInviteAsync(cfg).GetAwaiter().GetResult()}");
                return 0;
            }

            case "phones":
            {
                var cfg = RelayConfigStore.Load();
                if (cfg == null) return Fail("Run relay-setup first.");
                var phones = RelayConfigStore.ListPhonesAsync(cfg).GetAwaiter().GetResult();
                if (phones.Count == 0) Console.WriteLine("No phones paired.");
                foreach (var p in phones)
                {
                    var added = p.AddedAt is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime.ToString("yyyy-MM-dd HH:mm") : "before this version";
                    Console.WriteLine($"{p.Id,-12} {p.Name,-24} paired {added}{(p.Online ? ", online now" : "")}");
                }
                return 0;
            }

            case "phone-remove":
            {
                if (!opt.TryGetValue("id", out var id)) return Fail("Missing --id <phone id>. See: phones");
                var cfg = RelayConfigStore.Load();
                if (cfg == null) return Fail("Run relay-setup first.");
                if (!RelayConfigStore.RevokePhoneAsync(cfg, id).GetAwaiter().GetResult()) return Fail($"No phone with id '{id}'. See: phones");
                Console.WriteLine($"Phone {id} removed. It can no longer connect.");
                return 0;
            }

            case "check":
            {
                var ok = true;
                void Line(bool good, string text) { ok &= good; Console.WriteLine($"{(good ? "OK  " : "FIX ")} {text}"); }
                var hs = SystemHardening.Check();
                Line(hs.SafeModeProtected, hs.SafeModeProtected ? "Service also runs in Safe Mode" : "Service does not run in Safe Mode (start the service to fix)");
                Line(!hs.UsersCanChangeTimeZone, hs.UsersCanChangeTimeZone ? "Standard users can change the time zone (start the service to fix)" : "Standard users cannot change the time zone");
                var all = accounts.ListAccounts();
                foreach (var l in store.Load().Links)
                {
                    var a = all.FirstOrDefault(x => x.Sid == l.Sid);
                    if (a == null) Line(false, $"{l.ChildName}: linked account no longer exists");
                    else Line(!a.IsAdministrator, a.IsAdministrator ? $"{l.ChildName} ({a.Name}) is an administrator and can switch protection off" : $"{l.ChildName} ({a.Name}) is a standard account");
                }
                return ok ? 0 : 2;
            }

            case "sessions":
                foreach (var s in SessionApi.List())
                    Console.WriteLine($"#{s.Id,-3} {s.Domain}\\{s.User,-20} {(s.Active ? "active" : "not active")}{(s.Locked ? ", locked" : "")}  counts: {(RuleEngine.CountsAsUse(s) ? "yes" : "no")}");
                return 0;

            case "restore-system":
                SystemHardening.Undo();
                Console.WriteLine("Safe Mode entry removed and the time zone right given back to standard users.");
                return 0;

            case "status":
            {
                var day = DateOnly.FromDateTime(DateTime.Now);
                var usage = new UsageStore();
                var settings = store.Load();
                if (settings.Links.Count == 0) Console.WriteLine("No linked accounts.");
                foreach (var l in settings.Links)
                    Console.WriteLine($"{l.ChildName}: used {usage.Get(l.Sid, day) / 60} of {l.DailyLimitMinutes} min today" +
                                      $"{(l.Locked ? ", LOCKED" : "")}" +
                                      $"{(l.BedtimeOn ? $", bedtime {l.BedtimeStart:HH\\:mm}-{l.BedtimeEnd:HH\\:mm}" : "")}");
                return 0;
            }
        }
        return Fail("Unknown command. Try: help");
    }

    private static int Fail(string msg) { Console.Error.WriteLine(msg); return 1; }

    private static Dictionary<string, string> ParseOptions(IEnumerable<string> args)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var list = args.ToList();
        for (var i = 0; i < list.Count; i++)
            if (list[i].StartsWith("--") && i + 1 < list.Count) d[list[i][2..]] = list[++i];
        return d;
    }

    private const string Help = @"GuardianGate commands (run as administrator)
  list-accounts                                  show local accounts
  link --user NAME [--name Display] [--limit 120] [--bedtime 21:00-07:00]
  unlink --user NAME
  lock --user NAME | unlock --user NAME
  web --user NAME [--block a.com,b.com] [--only a.com,b.com] [--safesearch on|off] [--private-windows on|off] [--filter on|off]
  relay-setup [--url https://...]                connect this PC to the relay, prints a phone pairing code
  relay-invite                                   new pairing code for another phone
  phones                                         list paired phones
  phone-remove --id ID                           unpair a phone (for example a lost one)
  status                                         today's use per linked child
  check                                          is this PC protected? (Safe Mode, time zone, account types)
  sessions                                       signed-in sessions and whether their time counts
  restore-system                                 undo the Safe Mode and time zone changes (the uninstaller runs this)";
}
