using System.Text.Json;

namespace GuardianGate.Service;

// Setup commands for running GuardianGate without the phone app (for example on a test PC).
// Run from an administrator prompt. The service picks up changes within 30 seconds.
public static class Cli
{
    public static readonly string[] Commands = { "list-accounts", "link", "unlink", "lock", "unlock", "status", "web", "relay-setup", "relay-invite",
        "phones", "phone-remove", "check", "sessions", "restore-system", "schedule", "exception", "extra", "report", "dns", "help" };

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

                if (!int.TryParse(opt.GetValueOrDefault("limit", "120"), out var limit) || limit < 0 || limit > 1440)
                    return Fail("--limit must be minutes from 0 to 1440");
                bool? bedOn = null; TimeOnly? bs = null, be = null;
                if (opt.TryGetValue("bedtime", out var bt))
                {
                    if (!ScheduleText.TryParseBedtime(bt, out var on, out bs, out be)) return Fail("--bedtime must look like 21:00-07:00, or off");
                    bedOn = on;
                }
                var name = opt.GetValueOrDefault("name", acct.Name);
                // Linking again changes name, everyday limit and bedtime, and keeps the weekly plan, exceptions and web filter.
                var settings = store.Update(s =>
                {
                    var isNew = s.Links.All(l => l.Sid != acct.Sid);
                    return s with { Links = CommandHandler.Upsert(s.Links, acct.Sid, name, limit, bedOn ?? (isNew ? false : null), bs, be) };
                });
                var link = settings.Links.First(l => l.Sid == acct.Sid);
                Console.WriteLine($"Linked {acct.Name} as '{name}': every day {ScheduleText.Describe(new DayRule(link.DailyLimitMinutes, link.BedtimeOn, link.BedtimeStart, link.BedtimeEnd))}");
                if (link.Week != null || link.Exceptions is { Count: > 0 }) Console.WriteLine($"The weekly plan and exceptions are kept. See: schedule --user {acct.Name}");
                return 0;
            }

            case "schedule":
            {
                if (!opt.TryGetValue("user", out var user)) return Fail("Missing --user");
                var sid = LinkedSid(accounts, store, user);
                if (sid == null) return Fail($"'{user}' is not linked. Use: link --user {user}");

                if (opt.TryGetValue("days", out var daysText))
                {
                    var days = ScheduleText.ParseDays(daysText);
                    if (days == null) return Fail("--days must look like fri, mon-thu, sat,sun, weekend or all");
                    var clear = opt.ContainsKey("clear");
                    int? limit = null; bool? bedOn = null; TimeOnly? bs = null, be = null;
                    if (opt.TryGetValue("limit", out var lt))
                    {
                        if (!int.TryParse(lt, out var v) || v < 0 || v > 1440) return Fail("--limit must be minutes from 0 to 1440");
                        limit = v;
                    }
                    if (opt.TryGetValue("bedtime", out var bt))
                    {
                        if (!ScheduleText.TryParseBedtime(bt, out var on, out bs, out be)) return Fail("--bedtime must look like 22:00-08:00, or off");
                        bedOn = on;
                    }
                    if (!clear && limit == null && bedOn == null) return Fail("Give --limit, --bedtime or --clear");
                    store.Update(s => s with { Links = s.Links.Select(l =>
                    {
                        if (l.Sid != sid) return l;
                        var week = new Dictionary<DayOfWeek, DayRule>(l.Week ?? new());
                        var everyday = new DayRule(l.DailyLimitMinutes, l.BedtimeOn, l.BedtimeStart, l.BedtimeEnd);
                        foreach (var d in days)
                        {
                            if (clear) { week.Remove(d); continue; }
                            var cur = week.TryGetValue(d, out var r) ? r : everyday;
                            week[d] = cur with
                            {
                                LimitMinutes = limit ?? cur.LimitMinutes,
                                BedtimeOn = bedOn ?? cur.BedtimeOn,
                                BedtimeStart = bedOn == true ? bs : cur.BedtimeStart,
                                BedtimeEnd = bedOn == true ? be : cur.BedtimeEnd,
                            };
                        }
                        return l with { Week = week.Count == 0 ? null : week };
                    }).ToList() });
                }
                PrintSchedule(store.Load().Links.First(l => l.Sid == sid));
                return 0;
            }

            case "exception":
            {
                if (!opt.TryGetValue("user", out var user)) return Fail("Missing --user");
                var sid = LinkedSid(accounts, store, user);
                if (sid == null) return Fail($"'{user}' is not linked. Use: link --user {user}");
                var today = DateOnly.FromDateTime(DateTime.Now);

                if (opt.TryGetValue("remove", out var rm))
                {
                    var date = ScheduleText.ParseDate(rm);
                    if (date == null) return Fail("--remove needs a date like 2026-12-24 or 24.12.2026");
                    var removed = 0;
                    store.Update(s => s with { Links = s.Links.Select(l =>
                    {
                        if (l.Sid != sid || l.Exceptions == null) return l;
                        var keep = l.Exceptions.Where(e => !(e.From <= date && date <= e.To)).ToList();
                        removed = l.Exceptions.Count - keep.Count;
                        return l with { Exceptions = keep };
                    }).ToList() });
                    Console.WriteLine(removed == 0 ? $"No exception covers {date:yyyy-MM-dd}." : $"Removed {removed} exception(s).");
                    PrintSchedule(store.Load().Links.First(l => l.Sid == sid));
                    return 0;
                }

                if (!opt.TryGetValue("from", out var fromText)) return Fail("Missing --from <date>. Example: exception --user Kai --from 24.12.2026 --to 26.12.2026 --limit 300 --note Christmas");
                var from = ScheduleText.ParseDate(fromText);
                var to = opt.TryGetValue("to", out var toText) ? ScheduleText.ParseDate(toText) : from;
                if (from == null || to == null) return Fail("Dates must look like 2026-12-24 or 24.12.2026");
                if (to < from) return Fail("--to is before --from");
                if (to.Value.DayNumber - from.Value.DayNumber >= ScheduleText.MaxExceptionDays) return Fail("An exception can be at most one year long");
                if (to < today) return Fail("That date is already over");

                int? exLimit = null; bool? exBed = null; TimeOnly? exStart = null, exEnd = null;
                if (opt.TryGetValue("limit", out var el))
                {
                    if (!int.TryParse(el, out var v) || v < 0 || v > 1440) return Fail("--limit must be minutes from 0 to 1440 (0 = no PC that day, 1440 = no limit)");
                    exLimit = v;
                }
                if (opt.TryGetValue("bedtime", out var eb))
                {
                    if (!ScheduleText.TryParseBedtime(eb, out var on, out exStart, out exEnd)) return Fail("--bedtime must look like 23:00-09:00, or off");
                    exBed = on;
                }
                if (exLimit == null && exBed == null) return Fail("Give --limit and/or --bedtime for the exception");
                var note = opt.GetValueOrDefault("note");
                if (note?.Length > 60) note = note[..60];

                var tooMany = false;
                store.Update(s => s with { Links = s.Links.Select(l =>
                {
                    if (l.Sid != sid) return l;
                    var basis = RuleEngine.RuleFor(l with { Exceptions = null }, from.Value);
                    var rule = basis with
                    {
                        LimitMinutes = exLimit ?? basis.LimitMinutes,
                        BedtimeOn = exBed ?? basis.BedtimeOn,
                        BedtimeStart = exBed == true ? exStart : basis.BedtimeStart,
                        BedtimeEnd = exBed == true ? exEnd : basis.BedtimeEnd,
                    };
                    var list = ScheduleText.Tidy(l.Exceptions ?? new(), today);
                    if (list.Count >= ScheduleText.MaxExceptions) { tooMany = true; return l; }
                    list.Add(new DayException(from.Value, to.Value, rule, note));
                    return l with { Exceptions = list };
                }).ToList() });
                if (tooMany) return Fail($"There are already {ScheduleText.MaxExceptions} exceptions. Remove one first.");
                PrintSchedule(store.Load().Links.First(l => l.Sid == sid));
                return 0;
            }

            case "unlink":
            case "lock":
            case "unlock":
            {
                if (!opt.TryGetValue("user", out var user)) return Fail("Missing --user <windows account name>");
                var acct = accounts.ListAccounts().FirstOrDefault(a => a.Name.Equals(user, StringComparison.OrdinalIgnoreCase));
                if (acct == null) return Fail($"No enabled local account named '{user}'.");
                var linked = true;
                store.Update(settings =>
                {
                    if (!settings.Links.Any(l => l.Sid == acct.Sid)) { linked = false; return settings; }
                    return settings with
                    {
                        Links = cmd == "unlink"
                            ? settings.Links.Where(l => l.Sid != acct.Sid).ToList()
                            : settings.Links.Select(l => l.Sid == acct.Sid ? l with { Locked = cmd == "lock" } : l).ToList(),
                    };
                });
                if (!linked) return Fail($"'{user}' is not linked.");
                if (cmd == "unlink") try { WebFilterApplier.Apply(acct.Sid, null); } catch { }
                Console.WriteLine($"{cmd} done for {user}");
                return 0;
            }

            case "web":
            {
                if (!opt.TryGetValue("user", out var user)) return Fail("Missing --user");
                var acct = accounts.ListAccounts().FirstOrDefault(a => a.Name.Equals(user, StringComparison.OrdinalIgnoreCase));
                WebFilterSettings? changed = null;
                store.Update(settings =>
                {
                    var link = acct == null ? null : settings.Links.FirstOrDefault(l => l.Sid == acct.Sid);
                    if (link == null) return settings;
                    var web = link.Web ?? new WebFilterSettings();
                    if (opt.TryGetValue("block", out var b)) web = web with { Blocked = WebFilterPolicy.CleanList(b.Split(',')) };
                    if (opt.TryGetValue("only", out var o)) web = web with { OnlyAllowed = WebFilterPolicy.CleanList(o.Split(',')) };
                    if (opt.TryGetValue("safesearch", out var ss)) web = web with { SafeSearch = ss == "on" };
                    if (opt.TryGetValue("private-windows", out var pw)) web = web with { NoPrivateWindows = pw == "off" };
                    if (opt.TryGetValue("filter", out var f)) web = web with { On = f == "on" };
                    changed = web;
                    return settings with { Links = settings.Links.Select(l => l.Sid == acct!.Sid ? l with { Web = web } : l).ToList() };
                });
                if (changed is not { } w) return Fail($"'{user}' is not linked. Use: link --user {user}");
                Console.WriteLine($"Web filter for {user}: {(w.On ? "on" : "off")}, blocked: {string.Join(' ', w.Blocked ?? new())}, " +
                                  $"only-allowed: {string.Join(' ', w.OnlyAllowed ?? new())}, safe search {(w.SafeSearch ? "on" : "off")}, " +
                                  $"private windows {(w.NoPrivateWindows ? "blocked" : "allowed")}. Applies the next time the child is signed in (within 30 s).");
                return 0;
            }

            case "relay-setup":
            {
                var url = opt.GetValueOrDefault("url", RelayHosts.Primary);
                if (RelayConfigStore.Load() != null && !opt.ContainsKey("force"))
                    return Fail("Already set up. Use relay-invite for a new phone code, or add --force to start over.");
                if (opt.ContainsKey("force")) RelayConfigStore.Forget();
                PrintPairing(RelayConfigStore.NewPairingAsync(url).GetAwaiter().GetResult());
                return 0;
            }

            case "relay-invite":
            {
                var cfg = RelayConfigStore.Load();
                if (cfg == null) return Fail("Run relay-setup first.");
                PrintPairing(RelayConfigStore.NewPairingAsync(cfg).GetAwaiter().GetResult());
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

            case "extra":
            {
                if (!opt.TryGetValue("user", out var user)) return Fail("Missing --user");
                var sid = LinkedSid(accounts, store, user);
                if (sid == null) return Fail($"'{user}' is not linked. Use: link --user {user}");
                var now = DateTime.Now;
                var today = DateOnly.FromDateTime(now);
                int? minutes = null;
                if (opt.TryGetValue("minutes", out var mt))
                {
                    if (!int.TryParse(mt, out var v) || v < -240 || v > 240) return Fail("--minutes must be from -240 to 240");
                    minutes = v;
                }
                bool? skip = opt.ContainsKey("no-bedtime-tonight") ? true : opt.ContainsKey("bedtime-tonight") ? false : null;
                if (minutes == null && skip == null) return Fail("Give --minutes 30, --no-bedtime-tonight or --bedtime-tonight");
                // gg reads the used time from the service's file, which can be a little behind.
                var used = new UsageStore().Get(sid, today) + UsageStore.FileLagSeconds;
                var taken = 0;
                store.Update(s => s with { Links = s.Links.Select(l =>
                {
                    if (l.Sid != sid) return l;
                    if (minutes > 0)
                    {
                        // Time taken away today is given back first; the rest is extra time (no cap for the administrator).
                        l = RuleEngine.GiveBack(l, today, minutes.Value, out var back);
                        l = l with { ExtraMinutes = RuleEngine.ExtraToday(l, today) + minutes.Value - back, ExtraDate = today };
                    }
                    else if (minutes < 0) l = RuleEngine.TakeAway(l, today, -minutes.Value, used, out taken);
                    if (skip != null) l = l with { BedtimeSkipDate = skip.Value ? RuleEngine.TonightDate(l, now) : null };
                    return l;
                }).ToList() });
                var link = store.Load().Links.First(l => l.Sid == sid);
                if (minutes < 0)
                    Console.WriteLine(taken == -minutes ? $"{link.ChildName}: {taken} min less today"
                        : RuleEngine.RuleFor(link, today).LimitMinutes >= 24 * 60 ? $"{link.ChildName}: nothing taken, today has no limit"
                        : $"{link.ChildName}: {taken} of {-minutes} min taken; the time used and {RuleEngine.WrapUp(link)} min to finish up stay");
                Console.WriteLine($"{link.ChildName}: {RuleEngine.LimitMinutes(link, today)} min today" +
                                  (link.BedtimeSkipDate == RuleEngine.TonightDate(link, now) ? ", no bedtime tonight" : ""));
                return 0;
            }

            case "dns":
            {
                var level = args.Length > 1 ? args[1].ToLowerInvariant() : null;
                if (level != null && !DnsFilter.Levels.Contains(level)) return Fail("Use: dns off | dns malware | dns family");
                if (level != null) store.Update(s => s with { DnsFilter = level });
                var now = DnsFilter.Normalize(store.Load().DnsFilter);
                Console.WriteLine($"Web filter for the whole PC: {now}" + (level != null ? ". The service applies it within a minute." : ""));
                return 0;
            }

            case "report":
            {
                if (!opt.TryGetValue("user", out var user)) return Fail("Missing --user");
                var sid = LinkedSid(accounts, store, user);
                if (sid == null) return Fail($"'{user}' is not linked.");
                var days = int.TryParse(opt.GetValueOrDefault("days", "7"), out var n) ? Math.Clamp(n, 1, ActivityStore.KeepDays) : 7;
                var usage = new UsageStore();
                var report = new CommandHandler(store, accounts.ListAccounts, usage.Get, activity: new ActivityStore().Get)
                    .Report(store.Load().Links.First(l => l.Sid == sid), days);
                foreach (var d in report["days"]!.AsArray())
                {
                    var apps = string.Join(", ", d!["apps"]!.AsArray().Take(4).Select(a => $"{a!["app"]} {a["minutes"]} min"));
                    var events = string.Join(", ", d["events"]!.AsObject().Select(e => $"{e.Key} {e.Value}"));
                    Console.WriteLine($"{d["date"]}  {d["usedMinutes"],4} of {d["limitMinutes"],4} min  {apps}{(events.Length > 0 ? "  [" + events + "]" : "")}");
                }
                return 0;
            }

            case "status":
            {
                var day = DateOnly.FromDateTime(DateTime.Now);
                var usage = new UsageStore();
                var settings = store.Load();
                if (settings.Links.Count == 0) Console.WriteLine("No linked accounts.");
                var now = DateTime.Now;
                foreach (var l in settings.Links)
                {
                    var used = usage.Get(l.Sid, day);
                    var rule = RuleEngine.RuleFor(l, day, out var source, out var note);
                    var why = source switch { RuleEngine.RuleSource.Exception => $" (exception{(note != null ? ": " + note : "")})", RuleEngine.RuleSource.Week => $" ({day.DayOfWeek} plan)", _ => "" };
                    Console.WriteLine($"{l.ChildName}: used {used / 60} of {RuleEngine.LimitMinutes(l, day)} min today{why}, " +
                                      $"{RuleEngine.MinutesLeft(l, used, now)} min left" +
                                      (rule.BedtimeOn ? $", bedtime {rule.Start:HH\\:mm}-{rule.End:HH\\:mm}" : ", no bedtime") +
                                      (l.BedtimeSkipDate == RuleEngine.TonightDate(l, now) ? " (skipped tonight)" : "") +
                                      (l.Locked ? ", LOCKED" : ""));
                }
                return 0;
            }
        }
        return Fail("Unknown command. Try: help");
    }

    private static int Fail(string msg) { Console.Error.WriteLine(msg); return 1; }

    private static void PrintPairing((string Code, string Link) p)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine("Scan this with the phone's camera (valid 10 minutes, works once):");
        Console.WriteLine();
        Console.Write(QrCode.EncodeText(p.Link).ToConsoleText());
        Console.WriteLine();
        Console.WriteLine($"Code: {RelayConfigStore.FormatCode(p.Code)}");
        Console.WriteLine($"Or open this link on the phone: {p.Link}");
        Console.WriteLine("The part after # is the phone's key: do not share it with anyone else.");
    }

    private static string? LinkedSid(AccountService accounts, SettingsStore store, string user)
    {
        var acct = accounts.ListAccounts().FirstOrDefault(a => a.Name.Equals(user, StringComparison.OrdinalIgnoreCase));
        return acct != null && store.Load().Links.Any(l => l.Sid == acct.Sid) ? acct.Sid : null;
    }

    private static void PrintSchedule(ChildLink l)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        Console.WriteLine($"Weekly plan for {l.ChildName}:");
        foreach (var d in ScheduleText.WeekOrder)
        {
            var custom = l.Week != null && l.Week.ContainsKey(d);
            var r = custom ? l.Week![d] : new DayRule(l.DailyLimitMinutes, l.BedtimeOn, l.BedtimeStart, l.BedtimeEnd);
            Console.WriteLine($"  {d,-10} {ScheduleText.Describe(r)}{(custom ? "" : "  (everyday rules)")}");
        }
        var ex = ScheduleText.Tidy(l.Exceptions ?? new(), today);
        Console.WriteLine(ex.Count == 0 ? "No exceptions." : "Exceptions:");
        foreach (var e in ex)
            Console.WriteLine($"  {e.From:yyyy-MM-dd}{(e.To != e.From ? $" to {e.To:yyyy-MM-dd}" : ""),-15} {ScheduleText.Describe(e.Rule)}{(e.Note != null ? "  " + e.Note : "")}");
    }

    private static Dictionary<string, string> ParseOptions(IEnumerable<string> args)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var list = args.ToList();
        for (var i = 0; i < list.Count; i++)
        {
            // "--key value"; a "--key" followed by another option or nothing is a switch (--clear, --force).
            if (!list[i].StartsWith("--")) continue;
            var hasValue = i + 1 < list.Count && !list[i + 1].StartsWith("--");
            d[list[i][2..]] = hasValue ? list[++i] : "";
        }
        return d;
    }

    private const string Help = @"GuardianGate commands (run as administrator)
  list-accounts                                  show local accounts
  link --user NAME [--name Display] [--limit 120] [--bedtime 21:00-07:00]
  unlink --user NAME
  lock --user NAME | unlock --user NAME
  schedule --user NAME                           show the weekly plan and exceptions
  schedule --user NAME --days fri --limit 180 [--bedtime 22:00-08:00|off]
                                                 own rules for some days (fri, mon-thu, sat,sun, weekend, all; also German: fr, mo-do)
  schedule --user NAME --days fri --clear        that day goes back to the everyday rules
  exception --user NAME --from 24.12.2026 [--to 26.12.2026] [--limit 300] [--bedtime 23:00-09:00|off] [--note Christmas]
                                                 different rules on dates (holidays, exam day). --limit 0 = no PC, 1440 = no limit
  exception --user NAME --remove 24.12.2026      remove the exception on that date
  extra --user NAME --minutes 30                 more time today
  extra --user NAME --minutes -30                less time today (today only; the child keeps the time used and
                                                 5 minutes to finish up, or what Rules says: 1 minute or nothing)
  extra --user NAME --no-bedtime-tonight         no bedtime for tonight only (--bedtime-tonight undoes it)
  report --user NAME [--days 7]                  time per day and per app, sign-outs and parent unlocks
  dns [off|malware|family]                       web filter for the whole PC (every account): dangerous sites, or also adult content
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
