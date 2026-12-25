# GuardianGate

An open parental control for Windows: the child knows it is there and sees the rules. The parent sets it up on the child's PC and manages it from a phone.

## What it does
- **Time a day and bedtime**, with a different plan for each weekday and dates with other rules (holidays, birthdays, an exam day). A bedtime past midnight belongs to the evening it starts on.
- **The child's PC shows it openly**: time left in the tray, a note 10, 5 and 1 minute before the end, and a full-screen notice when time is up.
- **The parent can step in on the child's PC**: on that notice, the parent's Windows password unlocks the PC, adds 15, 30 or 60 minutes, or skips bedtime for one night.
- **Activity for the parent**: time per day and per app, and when a parent stepped in or the child tried to get around the notice. Only app names are kept, and the child is told.
- **Websites** in Edge and Chrome per child: a block list or "only these sites", safe search, no private windows.
- **A web filter for the whole PC** (optional): dangerous sites, or also adult content, in every browser and app, through Cloudflare's free family DNS. Browsers' own "secure DNS" is turned off so it cannot be skipped.
- **A direct link on the home Wi-Fi** (optional) for the installed phone app: at home it talks to the PC directly, also without internet. Every message is still end-to-end encrypted; see [`app/NATIVE.md`](app/NATIVE.md).
- **Hard to get around**: works in Safe Mode, children cannot change the time zone, time behind the lock screen does not count, and closing the notice signs the child out. Turning it off, changing settings or uninstalling needs the administrator's password.
- **A phone app for the parent**: time left, lock and unlock, more time, no bedtime tonight, the weekly plan, websites and the 7-day report, from home or away. It is a web app served by the relay: open it on the phone and add it to the home screen.
- **Notifications on the phone**, also while the app is closed: time is up, bedtime, the notice was got around, wrong parent passwords, a parent password was used. Each phone picks which ones it wants; they are end-to-end encrypted like everything else.
- **Works offline**: the rules run on the PC, so protection keeps working without internet; only the phone needs it. The phone connects through a small relay, so nothing has to be opened on the home network.

- **Problem reports**: if something goes wrong, GuardianGate writes a short report (version, Windows version, the error; no passwords, rules or names). The parent screens show it with **Copy** and **Copy and open GitHub**, and Settings, Protection lists the recent ones. Please paste it into a [new issue](https://github.com/DGaberstein/GuardianGate/issues/new/choose).

What it does not do: no hidden screenshots, no keystroke logging, no reading chats.

## What it looks like
| Setup | Settings: children and rules | Settings: activity |
|---|---|---|
| ![Setup wizard](docs/screens/1-setup-welcome.png) | ![Children and rules](docs/screens/3-settings-children.png) | ![Activity](docs/screens/4-settings-activity.png) |
| **The child's PC: time is up** | **The child's window** | **Protection** |
| ![Time is up](docs/screens/7-child-time-is-up.png) | ![Child window](docs/screens/6-child-window.png) | ![Protection](docs/screens/5-settings-protection.png) |

To try every screen yourself without installing anything: `GuardianGate-Setup.exe --preview`. It uses sample children, needs no administrator rights and changes nothing on the PC. The phone app's preview is at https://api.guardiangate.gaberstein.dev/app/#demo.

## Install
Download `GuardianGate-Setup.exe` from the latest [Actions run](../../actions) (Artifacts) or a Release, and run it on the child's PC while signed in as the administrator. Setup asks which accounts belong to children and what their rules are. Afterwards, **Start menu, GuardianGate** opens the settings, and **Settings, Apps** can uninstall it. Both need the administrator's password.

To connect a phone: on the PC, open GuardianGate settings, Phones, Pair a phone, and scan the QR code with the phone's camera. Messages between phone and PC are end-to-end encrypted: each phone's key travels in its QR code and the relay never sees it.

Everything can be done in the screens: setup, the settings window on the PC and the phone app. The `gg` command does the same from a terminal, for advanced use.

Step-by-step testing, including what to try as the child: [`installer/TESTING.md`](installer/TESTING.md).

## How it fits together
| Folder | What it is | State |
|---|---|---|
| `service/` | `GuardianGate.exe`, C# .NET 8: the Windows service, the setup and settings windows, the child's screen, and the `gg` command | Working; the version is in `service/GuardianGate.Service.csproj` |
| `service.Tests/` | xUnit tests: rules and weekly plan, parent sign-in, sign-out decisions, activity and reports, settings upgrades, the rules editor, web filter, phone commands | Run by `build-release.ps1` |
| `relay/` | Cloudflare Worker and Durable Objects: pairs phones with the PC by an 8-character code, passes messages, tells phones whether the PC is online, and serves the phone app at `/app/` | Deployed at https://api.guardiangate.gaberstein.dev |
| `app/` | React + Vite phone app for the parent (English/German, light/dark), as a web app and as an installed app (Capacitor, `app/NATIVE.md`). `#demo` shows the design preview with sample data | Connected to the PC through the relay, or directly at home |
| `tools/` | `phone-sim.mjs`, a command-line stand-in for the phone, for testing | |
| `installer/` | `build-release.ps1` and the testing guide | |
| `design/` | early design sketches | |

One program does every job on the PC, chosen by how it is started: by Windows as the service, double-clicked as setup or settings, by the service as the child's screen in their session, or as `gg` on the command line.

Settings live in `C:\ProgramData\GuardianGate`, readable only by administrators. Each settings file has a version number: a new version reads older files as they are, and keeps fields it does not know yet, so updating never loses rules.

## Build it yourself
Needs the .NET 8 SDK (a newer SDK works too; with only a newer runtime installed, run `set DOTNET_ROLL_FORWARD=Major` first) and Node 20.
```powershell
./installer/build-release.ps1        # tests, then dist/GuardianGate-Setup.exe and a zip
cd app;   npm install; npm run dev   # phone app preview on http://127.0.0.1:5173
cd relay; npm install; npm run deploy  # builds the phone app into relay/public/app, then deploys
# once, for notifications: node scripts/make-vapid.mjs, then npx wrangler secret put VAPID_PRIVATE_JWK
```

## Roadmap
1. Notifications in the installed phone app (Firebase / Apple push), and opening it from the QR code
2. One daily time shared across several PCs
3. Firefox in the per-child website rules
4. A signed setup file, so Windows shows no warning
