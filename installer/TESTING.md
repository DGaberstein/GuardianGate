# Testing GuardianGate on a child PC

Use a test PC (or a VM) first. You need two Windows accounts on it: your own **administrator** account and a **standard** account for the child.

1. Unzip the release. Open PowerShell as administrator in that folder.
2. If scripts are blocked: `Set-ExecutionPolicy -Scope Process Bypass`
3. `.\install.ps1`
4. Open a **new** administrator PowerShell:
   - `gg list-accounts` shows accounts; the child must say `standard`.
   - `gg link --user kid --name "Kid" --limit 2 --bedtime 21:00-07:00` (2 minutes makes testing quick).
   - `gg status`
5. Sign in as the child and use the PC. A shield icon in the tray shows the time left; warnings appear at 10, 5 and 1 minute. When the limit is reached, a full-screen "Your time is up" screen appears (see below). If no parent unlocks it within 3 minutes, the child goes back to the sign-in screen. Signing back in shows the screen again.
6. `gg lock --user kid` ends the session at once; `gg unlock --user kid` allows it again.
7. Remove everything: `.\uninstall.ps1 -RemoveData`

## The "time is up" screen and the parent password
When time is up, at bedtime, or when a parent locked the PC, the child sees a full-screen message on every monitor.
- **Parent: unlock or more time** asks for a parent account (any administrator on this PC) and its Windows password. Then choose **+15 / +30 / +60 min**, **Unlock** or **No bedtime tonight**.
- The password is checked by the GuardianGate service, never stored. After 5 wrong tries there is a 1-minute wait, which doubles with each further wrong try (up to 30 minutes).
- Every parent sign-in and every change is written to the log, with the parent's name.
- From the tray icon, a parent can also give more time before it runs out (**Parent: more time**).
- A parent who only uses Windows Hello (PIN or face) still needs the account's real password here. For a Microsoft account, that is the Microsoft account password.

Things to try (the child should **not** get more PC time):
- Alt+F4 on the screen: nothing happens.
- Ctrl+Shift+Esc and end the GuardianGate task: within about 15 seconds the child is signed out.
- Alt+Tab or the Start menu to get to another window: if the screen is not back in front within about 8 seconds, the child is signed out.
- Wait 3 minutes without a parent: the child is signed out.

Changing settings, uninstalling or stopping the service still needs the administrator account; the child's screen can only unlock, add time or skip bedtime.

## Weekly plan and exceptions
- `gg schedule --user kid` shows the plan for every day and the coming exceptions.
- `gg schedule --user kid --days fri --limit 180 --bedtime 22:00-08:00` gives Friday its own rules. `--days` takes `fri`, `mon-thu`, `sat,sun`, `weekend`, `all` (German works too: `fr`, `mo-do`).
- `gg schedule --user kid --days fri --clear` puts Friday back on the everyday rules.
- `gg exception --user kid --from 24.12.2026 --to 26.12.2026 --limit 300 --bedtime off --note Christmas` sets different rules on those dates. `--limit 0` means no PC that day.
- `gg exception --user kid --remove 24.12.2026` removes it.
- `gg extra --user kid --minutes 30` gives more time today; `gg extra --user kid --no-bedtime-tonight` skips bedtime for one night.
- A bedtime that crosses midnight belongs to the evening it starts: with Friday 22:00-08:00, Saturday 07:30 is still bedtime.
- `gg link` on an already linked child changes the everyday rules and keeps the plan, exceptions and web filter.

## Website filter (Edge and Chrome)
- `gg web --user kid --block tiktok.com,example.com` blocks those sites and their subdomains.
- `gg web --user kid --only wikipedia.org,school.edu` allows only those sites, everything else is blocked.
- Safe search (Google, Bing, YouTube restricted) and "no private/Incognito windows" are on by default. Change with `--safesearch off` or `--private-windows on`.
- The rules are written when the child is signed in and take effect within 30 seconds (restart the browser to be sure). Check at `edge://policy` or `chrome://policy` in the child's session.
- Not covered: Firefox and other browsers, apps that do not use a browser. Keep the child on a standard account so they cannot install others to Program Files.

## Phone connection (relay)
The relay is already deployed at https://guardiangate-relay.dgaberstein.workers.dev
1. `gg relay-setup` prints a 6-digit pairing code (valid 10 minutes). GuardianGate keeps an outgoing connection to the relay.
2. Pair the test phone simulator on any computer with Node: `node tools/phone-sim.mjs pair <relayUrl> <familyId> <code>`.
   The family id is in `C:\ProgramData\GuardianGate\relay.json` (admin only).
3. `node tools/phone-sim.mjs send type=get-state`, or `type=update-child childId=<id> locked=true`.
The phone app UI is not wired to this yet.

### Remove a phone
- `gg phones` lists paired phones with their id, name and whether they are online.
- `gg phone-remove --id p1a2b3c4d` unpairs one (for example a lost phone). Its connection closes at once and its token stops working.
- The GuardianGate log names the phone behind every change ("Phone p1a2b3c4d sent update-child").

## Protection checks
Run `gg check` after installing. Every line should start with `OK`.

- **Safe Mode.** On the sign-in screen, hold Shift and click Restart, then Troubleshoot, Advanced options, Startup Settings, Restart, 4 (Safe Mode). Sign in as the child: the time limit still applies. (Network commands from the phone do not work in plain Safe Mode; choose 5 to test with networking.)
- **Time zone.** Sign the child out and back in (the change applies from the next sign-in). In Settings, Time & language, the child can no longer change the time zone. If it changes anyway, the log shows `TAMPER CHECK: time zone changed`.
- **Locked PC.** Sign in as the child, press Win+L and wait a few minutes. `gg status` shows no extra minutes. `gg sessions` shows `locked` and `counts: no` while it is locked.
- **Damaged settings.** If `settings.json` is ever damaged, GuardianGate uses `settings.json.bak`, or the last rules it loaded, so the rules keep applying.

`uninstall.ps1` gives Windows back its defaults (no Safe Mode entry, the time zone can be changed again).

## Updating an existing test PC
Run `install.ps1` from the new version. It keeps everything in `C:\ProgramData\GuardianGate`: linked children, rules, used time, the relay connection and paired phones. The first time the new version saves, it keeps a copy of the old settings as `settings.v0.json`. Settings a newer version adds are kept if you go back to an older one.

Deploy the relay (`cd relay; npx wrangler deploy`) at the same time as you update the PC. The new relay and the new PC version only work with each other. Existing families and phones carry over. Phones paired before this version keep working and show up as "Phone" in `gg phones`.

Logs: Event Viewer, Windows Logs, Application, source `GuardianGate`.

Not in this version: the phone app UI wired to the relay, on-request screenshot, and the setup wizard (install still uses `install.ps1` and `gg`).
