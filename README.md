# GuardianGate

An open parental control for Windows: the child knows it is there and sees the rules. The parent sets it up on the child's PC and will manage it from a phone.

## What it does
- **Time a day and bedtime**, with a different plan for each weekday and dates with other rules (holidays, birthdays, an exam day). A bedtime past midnight belongs to the evening it starts on.
- **The child's PC shows it openly**: time left in the tray, a note 10, 5 and 1 minute before the end, and a full-screen notice when time is up.
- **The parent can step in on the child's PC**: on that notice, the parent's Windows password unlocks the PC, adds 15, 30 or 60 minutes, or skips bedtime for one night.
- **Activity for the parent**: time per day and per app, and when a parent stepped in or the child tried to get around the notice. Only app names are kept, and the child is told.
- **Websites** in Edge and Chrome: a block list or "only these sites", safe search, no private windows.
- **Hard to get around**: works in Safe Mode, children cannot change the time zone, time behind the lock screen does not count, and closing the notice signs the child out. Turning it off, changing settings or uninstalling needs the administrator's password.
- **Works offline**: the rules run on the PC. A phone connects through a small relay; nothing has to be opened on the home network.

What it does not do: no hidden screenshots, no keystroke logging, no reading chats.

## Install
Download `GuardianGate-Setup.exe` from the latest [Actions run](../../actions) (Artifacts) or a Release, and run it on the child's PC while signed in as the administrator. Setup asks which accounts belong to children and what their rules are. Afterwards, **Start menu, GuardianGate** opens the settings, and **Settings, Apps** can uninstall it. Both need the administrator's password.

Step-by-step testing, including what to try as the child: [`installer/TESTING.md`](installer/TESTING.md).

## How it fits together
| Folder | What it is | State |
|---|---|---|
| `service/` | `GuardianGate.exe`, C# .NET 8: the Windows service, the setup and settings windows, the child's screen, and the `gg` command | Working; version 0.4.0 |
| `service.Tests/` | xUnit tests: rules and weekly plan, parent sign-in, sign-out decisions, activity and reports, settings upgrades, the rules editor, web filter, phone commands | Run by `build-release.ps1` |
| `relay/` | Cloudflare Worker and Durable Object that pairs phones with the PC, passes messages and tells phones whether the PC is online. Browsers sign in through the WebSocket protocol list | Deployed at https://guardiangate-relay.dgaberstein.workers.dev |
| `app/` | React + Vite phone app (English/German, light/dark) | Screens done with sample data; not connected yet |
| `tools/` | `phone-sim.mjs`, a stand-in for the phone until the app is connected | |
| `installer/` | `build-release.ps1` and the testing guide | |
| `design/` | early design sketches | |

One program does every job on the PC, chosen by how it is started: by Windows as the service, double-clicked as setup or settings, by the service as the child's screen in their session, or as `gg` on the command line.

Settings live in `C:\ProgramData\GuardianGate`, readable only by administrators. Each settings file has a version number: a new version reads older files as they are, and keeps fields it does not know yet, so updating never loses rules.

## Build it yourself
Needs the .NET 8 SDK (a newer SDK works too; with only a newer runtime installed, run `set DOTNET_ROLL_FORWARD=Major` first) and Node 20.
```powershell
./installer/build-release.ps1        # tests, then dist/GuardianGate-Setup.exe and a zip
cd app;   npm install; npm run dev   # phone app preview on http://127.0.0.1:5173
cd relay; npm install; npx wrangler dev
```

## Roadmap
1. Phone app connected to the relay (the PC side is ready)
2. Web filter for Firefox and DNS category lists
3. Screenshot on request, with a notice on the child's PC
4. One daily time shared across several PCs
5. A signed setup file, so Windows shows no warning
