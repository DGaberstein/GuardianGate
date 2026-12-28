using System.Text.Json.Nodes;
using System.Windows.Forms;

namespace GuardianGate.Service;

// What the settings page may ask the program for. The same commands as a paired phone ("phone": state, rules,
// lock, more time, web, report, children), plus what only the PC itself does: Windows accounts, pairing phones,
// protection, updates and problem reports. Runs as the administrator (the settings window asks for it).
internal sealed class PcBridge
{
    private readonly WebWindow _window;
    private readonly SettingsStore _store = new();
    private readonly AccountService _accounts = new();
    private readonly CommandHandler _handler;

    public PcBridge(WebWindow window)
    {
        _window = window;
        // In the preview the clock is the preview's (the sample moment while pictures are taken). Used time and
        // activity are the service's files as they are now, each time the page asks: the window stays in step.
        // What the children do right now is in the service's memory; this window reads what the service wrote down.
        _handler = new CommandHandler(_store, _accounts.ListAccounts, UsageStore.Fresh, now: Preview.On ? () => Preview.Now : null,
            activity: ActivityStore.Fresh, pcWindow: true, live: Preview.On ? Preview.SampleLive : LiveFile.For);
    }

    // What the page shows in its header, and whether it warns that the phones were unpaired (FolderNote).
    internal static JsonObject Info() => new()
    {
        ["version"] = SetupActions.Version,
        ["phonesUnpaired"] = FolderNote.PhonesNeedPairing(DateTime.UtcNow),
    };

    // Runs on the window's thread: UI work (clipboard, other windows) is allowed; slow work goes to the pool.
    public async Task<JsonNode?> Handle(string cmd, JsonObject args)
    {
        string? S(string k) => args[k]?.GetValue<string>();
        bool B(string k) => args[k]?.GetValue<bool>() ?? false;
        switch (cmd)
        {
            case "phone":
                return await Task.Run(() => (JsonNode)_handler.Handle(args.ToJsonString()));

            case "pc-info": return Info();

            case "free-accounts":
            {
                var me = SetupActions.CurrentUserSid;
                var linked = _store.Load().Links.Select(l => l.Sid).ToHashSet();
                var list = await Task.Run(_accounts.ListAccounts);
                var arr = new JsonArray();
                foreach (var a in list.Where(a => a.Sid != me && !linked.Contains(a.Sid) && !a.Sid.EndsWith("-500") && !a.Sid.EndsWith("-501")))
                    arr.Add(new JsonObject { ["sid"] = a.Sid, ["name"] = a.Name, ["isAdmin"] = a.IsAdministrator });
                return arr;
            }

            case "add-child":
            {
                var account = await Task.Run(() =>
                {
                    if (S("newName") is { Length: > 0 } name) return SetupActions.CreateChildAccount(name, S("password"));
                    var sid = S("sid") ?? throw new InvalidOperationException("no account");
                    var a = _accounts.ListAccounts().FirstOrDefault(x => x.Sid == sid) ?? throw new InvalidOperationException(Txt.S("This account no longer exists.", "Dieses Konto gibt es nicht mehr."));
                    if (a.IsAdministrator && B("makeStandard")) _accounts.DemoteToStandard(a.Sid);
                    return a;
                });
                var link = WeekModel.ToLink(new ChildLink(Guid.NewGuid().ToString("N")[..8], account.Name, account.Sid, 120, Web: new WebFilterSettings()),
                    Presets.Week(Presets.All[1]));
                _store.Update(s => s with { Links = s.Links.Where(l => l.Sid != account.Sid).Append(link).ToList() });
                return new JsonObject { ["name"] = account.Name };
            }

            case "phones":
            {
                var cfg = RelayConfigStore.Load();
                var result = new JsonObject { ["localLink"] = _store.Load().LocalLink, ["port"] = LocalLink.Port, ["phones"] = new JsonArray() };
                if (cfg == null) { result["note"] = Txt.S("This PC is not connected to the relay yet. Pair a phone to connect it.", "Dieser PC ist noch nicht mit dem Relay verbunden. Koppel ein Handy, um ihn zu verbinden."); return result; }
                List<RelayConfigStore.PhoneInfo> relayPhones;
                try { relayPhones = await RelayConfigStore.ListPhonesAsync(cfg); }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    relayPhones = new();
                    result["note"] = Txt.S("The relay could not be reached; only the phones known on this PC are shown.", "Das Relay ist nicht erreichbar; nur die auf diesem PC bekannten Handys werden gezeigt.");
                }
                var arr = (JsonArray)result["phones"]!;
                foreach (var (p, onRelay) in PhoneList.Merge(relayPhones, PhoneKeys.Load().Bound.Keys))
                {
                    var paired = p.AddedAt is long ms ? Txt.S("Paired ", "Gekoppelt ") + DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime.ToString("g") : null;
                    string? last = PhoneLastSeen.For(p.Id) is { } l
                        ? l.Ok ? Txt.S($"Last change: {l.Type} at {l.At:t}, done", $"Letzte Änderung: {l.Type} um {l.At:t}, erledigt")
                          : l.Why == "too old" ? Txt.S($"Refused at {l.At:t}: the phone's clock is off by more than 5 minutes", $"Abgelehnt um {l.At:t}: Die Uhr des Handys geht mehr als 5 Minuten falsch")
                          : Txt.S($"Did not work at {l.At:t}: {l.Why}", $"Hat um {l.At:t} nicht geklappt: {l.Why}")
                        : null;
                    if (!onRelay) paired = Txt.S("Paired, not on the relay", "Gekoppelt, nicht auf dem Relay");
                    arr.Add(new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["online"] = p.Online, ["onRelay"] = onRelay, ["paired"] = paired, ["last"] = last is null ? paired : $"{paired} · {last}" });
                }
                return result;
            }

            case "pair-phone":
            {
                var (code, link) = Preview.On
                    ? ("K7QF3MZP", RelayConfigStore.PairingLink(RelayHosts.Primary, "K7QF3MZP", new byte[32]))
                    : await RelayConfigStore.NewPairingAsync(RelayConfigStore.Load()?.RelayUrl ?? RelayHosts.Primary);
                using var bmp = QrPicture.Make(QrCode.EncodeText(link), 8);
                using var png = new MemoryStream();
                bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                return new JsonObject { ["code"] = RelayConfigStore.FormatCode(code), ["link"] = link, ["qr"] = "data:image/png;base64," + Convert.ToBase64String(png.ToArray()) };
            }

            case "remove-phone":
            {
                var id = S("id") ?? "";
                var cfg = RelayConfigStore.Load();
                if (cfg == null) { PhoneKeys.Remove(id); return new JsonObject { ["relay"] = "not-found" }; }
                // The key on this PC is removed first (inside RevokePhoneAsync); the relay may fail or not know it.
                try { return new JsonObject { ["relay"] = await RelayConfigStore.RevokePhoneAsync(cfg, id) ? "done" : "not-found" }; }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    PhoneKeys.Remove(id);
                    return new JsonObject { ["relay"] = "failed", ["error"] = ex.Message };
                }
            }

            case "set-local-link": _store.Update(s => s with { LocalLink = B("on") }); return true;
            case "set-auto-update": _store.Update(s => s with { AutoUpdate = B("on") }); return true;

            // The parent PIN for the child's screen. Only here, never in CommandHandler: a phone cannot set or remove it.
            case "set-pin":
            {
                var pin = S("pin") ?? "";
                if (!ParentPin.IsValid(pin)) throw new InvalidOperationException(Txt.S("The PIN needs 6 to 12 digits.", "Die PIN braucht 6 bis 12 Ziffern."));
                var hash = await Task.Run(() => ParentPin.Hash(pin));
                _store.Update(s => s with { ParentPin = hash });
                return true;
            }
            case "clear-pin": _store.Update(s => s with { ParentPin = null }); return true;

            case "protection":
            {
                var checks = await Task.Run(ProtectionChecks.Run);
                var reports = new JsonArray();
                foreach (var (path, at) in CrashLog.Recent())
                {
                    string text;
                    try { text = File.ReadAllText(path); } catch (Exception ex) { text = ex.Message; }
                    var part = text.Split('\n').FirstOrDefault(l => l.StartsWith("Part: "))?.Substring(6).Trim() ?? "";
                    var error = text.Split('\n').SkipWhile(l => l.Trim().Length > 0).Skip(1).FirstOrDefault()?.Trim() ?? "";
                    reports.Add(new JsonObject { ["path"] = path, ["title"] = at.ToString("g") + (part.Length > 0 ? " · " + part : ""), ["error"] = error.Length > 90 ? error[..90] + "…" : error, ["text"] = text });
                }
                bool on;
                try { on = SetupActions.ProtectionOn; } catch (Exception) { on = false; }
                return new JsonObject
                {
                    ["on"] = on, ["version"] = SetupActions.Version, ["autoUpdate"] = _store.Load().AutoUpdate != false,
                    ["pinSet"] = _store.Load().ParentPin != null,
                    ["signOutAfterMinutes"] = ChildSessions.SignOutAfterMinutes(_store.Load()),
                    ["showAppNow"] = _store.Load().ShowAppNow != false,
                    ["checks"] = new JsonArray(checks.Select(c => (JsonNode)new JsonObject { ["ok"] = c.Ok, ["text"] = c.Text }).ToArray()),
                    ["reports"] = reports,
                };
            }

            case "set-protection": await Task.Run(() => SetupActions.SetProtection(B("on"))); return true;

            case "open-uninstall":
                _window.BeginInvoke(() =>
                {
                    using var u = new UninstallForm();
                    u.ShowDialog(_window);
                    if (!Preview.On && !SetupActions.IsInstalled) _window.Close();
                });
                return true;

            case "copy": Clipboard.SetText(S("text") ?? ""); return true;
            case "report": CrashLog.Report(S("text") ?? ""); return true;
            case "window": _window.Command(S("what") ?? ""); return true;
        }
        throw new InvalidOperationException("unknown command " + cmd);
    }
}
