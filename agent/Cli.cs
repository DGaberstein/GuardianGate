using System.Text.Json;

namespace GuardianGate.Agent;

// Setup commands for running the agent without the phone app (for example on a test PC).
// Run from an administrator prompt. The service picks up changes within 30 seconds.
public static class Cli
{
    public static readonly string[] Commands = { "list-accounts", "link", "unlink", "lock", "unlock", "status", "help" };

    public static int Run(string[] args)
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
                store.Save(new AgentSettings(links));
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
                store.Save(new AgentSettings(links));
                Console.WriteLine($"{cmd} done for {user}");
                return 0;
            }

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

    private const string Help = @"GuardianGate agent commands (run as administrator)
  list-accounts                                  show local accounts
  link --user NAME [--name Display] [--limit 120] [--bedtime 21:00-07:00]
  unlink --user NAME
  lock --user NAME | unlock --user NAME
  status                                         today's use per linked child";
}
