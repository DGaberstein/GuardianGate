# Testing GuardianGate on a child PC

Use a test PC (or a VM) first. You need two Windows accounts on it: your own **administrator** account and a **standard** account for the child.

1. Unzip the release. Open PowerShell as administrator in that folder.
2. If scripts are blocked: `Set-ExecutionPolicy -Scope Process Bypass`
3. `.\install.ps1`
4. Open a **new** administrator PowerShell:
   - `gg list-accounts` shows accounts; the child must say `standard`.
   - `gg link --user kid --name "Kid" --limit 2 --bedtime 21:00-07:00` (2 minutes makes testing quick).
   - `gg status`
5. Sign in as the child and use the PC. After the limit is reached, the session is disconnected (back to the lock screen) within 30 seconds. Signing back in ends it again.
6. `gg lock --user kid` ends the session at once; `gg unlock --user kid` allows it again.
7. Remove everything: `.\uninstall.ps1 -RemoveData`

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
Install the new version on the PC and deploy the relay (`cd relay; npx wrangler deploy`) together: the new relay and the new PC version only work with each other. A PC that was connected to the relay before this version needs `gg relay-setup --force` and a new phone pairing. Phones paired before this version keep working and show up as "Phone" in `gg phones`.

Logs: Event Viewer, Windows Logs, Application, source `GuardianGate`.

Not in this version: the phone app UI wired to the relay, on-request screenshot and the "ask for more time" window on the PC.
