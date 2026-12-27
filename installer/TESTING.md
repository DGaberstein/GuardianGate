# Testing GuardianGate on a child PC

Use a test PC or a virtual machine first. Sign in with an **administrator** account; that is the parent account.

## 1. Install
1. Run `GuardianGate-Setup.exe`. Windows asks for permission (admin rights). If it says "Windows protected your PC", click **More info**, then **Run anyway**: the file is not signed yet.
2. **Welcome.** If your admin account has no password, setup asks you to set one. Without it, a child could pass the Windows admin prompt by clicking Yes.
3. **Children.** Tick your child's account, or click **+ New account for a child**. An administrator account can be turned into a standard account here (recommended).
4. **Rules.** Pick an age, then change any day: time a day, bedtime from and to. Add websites to block and days with other rules (holidays, birthdays).
5. **Install and protect.** The last page shows a check list. Every line should say **OK**; a line that says **Check** needs a look.

Children who were signed in during setup should sign out and in once.

Afterwards:
- **Start menu, GuardianGate** opens the settings. Windows asks for the admin password, also when opened from a child's account.
- **Settings, Apps** lists GuardianGate. **Uninstall** there needs the admin password as well.

## 2. What the child sees
- A shield icon in the tray: hover for time left, click for a small window.
- A note in the corner, with a sound, 10 and 5 minutes, 1 minute and 30 seconds before time runs out.
- When time is up, at bedtime, or when a parent locked the PC: a full-screen notice on every monitor.

For a quick test, give the child a short day: in settings, set today to 0:15 h, save, and sign in as the child.

## 3. The parent on the child's screen
On the full-screen notice, click **A parent is here**, type the parent PIN (or, while no PIN is set, pick the admin account and type its Windows password). Then choose **+15 / +30 / +60 min**, **Unlock** or **No bedtime tonight**. From the tray window a parent can give more time before it runs out.

- With a parent PIN (Settings, Protection, **Parent PIN for the child's screen**) the notice asks for the PIN only and shows no account names; a Windows password is refused there. Set a PIN, then check that the PIN works and the admin password does not. The PIN can only unlock, give more time or skip bedtime.
- Without a PIN, the GuardianGate service checks the password with Windows and does not store it. Only administrator accounts work.
- After 5 wrong tries there is a 1-minute wait, which doubles with every further wrong try (up to 30 minutes). Signing out and in again does not reset it; giving more time, unlocking or answering a request from the phone does.
- Every parent sign-in and change is written to the log, with the parent's name.
- A parent who only signs in with Windows Hello (PIN or face) still needs the account's real password here. For a Microsoft account, that is the Microsoft account password.

The child should **not** get more time with any of these:
- Alt+F4 on the notice: nothing happens.
- Ctrl+Shift+Esc and end the GuardianGate task: signed out within about 15 seconds.
- Alt+Tab or the Start menu to reach another window: signed out if the notice is not back in front within about 8 seconds.
- Wait 3 minutes without a parent: signed out to the sign-in screen. Signing in again shows the notice again.
- Open GuardianGate settings or uninstall from the child's account: Windows asks for the admin password.

## 4. Settings
The settings window has its pages in a menu on the left: **Today**, **Rules**, **Web**, **Week**, **Family**, **Phones** and **Protection**. It needs Microsoft's WebView2, which Windows 10 and 11 bring along. On a PC without it an older window opens instead, with the pages **Children and rules**, **Activity**, **Phones** and **Protection**: it has the weekly plan, the websites, the phones and the protection switches, but not the parent PIN, "Less time today" or the line about now.

**Rules, Web and Family**: the weekly plan and days with other rules for each child on **Rules**, websites on **Web**, and on **Family** the children with **+ Add a child** and **Remove**. **Save** applies within a few seconds.

**Week**: the last 7 days per child: time used against the limit, the apps used most, and events such as "+30 min from a parent" or "tried to get around the notice". Only app names are kept, never window titles or screens, and the child's tray window says that parents can see this.

**Phones**: **Pair a phone** shows a QR code (valid 10 minutes, works once). Scan it with the phone's camera: the GuardianGate app opens, asks for a name for the phone and connects. Then add the page to the home screen. Without a camera, **Copy link** and open the link on the phone. Messages are end-to-end encrypted with a key that is only in the QR code; the relay cannot read them. **Remove** beside a phone closes its connection and deletes its key; the phone then shows "This phone was removed". Phones paired before this version must pair again.

**Notifications.** Once per relay, make its push key: `cd relay`, `node scripts/make-vapid.mjs`, then `npx wrangler secret put VAPID_PRIVATE_JWK` and paste the printed line (it stays a Cloudflare secret, never in the repository), then `npm run deploy`. In the phone app, Family, **Turn on notifications**, allow them, and pick which ones. On an iPhone, first add the app to the home screen and open it from there (iOS 16.4 or newer). To test: give the child 0:15 h today and let it run out, or try a wrong parent password 5 times on the notice.

**Web filter for the whole PC.** Family, **Web filter for the whole PC**: pick **Dangerous sites** or **+ adult content** (in the older window it is on the Protection page). It applies at once to every account and browser, yours too. To check: in `cmd`, `nslookup example.com` shows the server `1.1.1.2` or `1.1.1.3`; an adult test site no longer opens. Choose **Off** (or uninstall) and the PC's earlier DNS settings come back. The phone app (Family) and `gg dns off|malware|family` do the same.

**Direct link on the home Wi-Fi** (for the installed phone app, see `app/NATIVE.md`). Phones, **Allow the direct link**. Windows adds a firewall rule for port 47190, only from the local network and only on a private (home) network. Open the installed app once through the relay so it learns the address; then switch the phone's mobile data off: the header shows "PC at home (Wi-Fi)". Turning it off removes the firewall rule.

On the PC, the **Today** page has **Lock now**, **+15/+30/+60 min** and **No bedtime tonight** for the child chosen at the top, and **Web** can **Only allow some** sites. (In the older window these are the **Today** card above the rules and **Allow only these sites** under **Websites**, and its Protection page lists who is signed in and whether their time counts.)

In the phone app, try: **Lock now** and **Unlock** (the child's notice appears or goes within seconds), **+15/+30/+60 min**, **No bedtime tonight**, changing a day in **Rules** and **Save**, a blocked site in **Web**, and the last 7 days under **Week**. Switch the PC off: the app shows "PC offline since …" and refuses changes until it is back.

**Less time today.** On the Today page (phone app and settings window), **−15/−30/−60 min** takes time away for today only; the weekly plan stays. Check on the child's PC: within a few seconds a note in the corner says "15 minutes less today" and how much is left, and the tray window shows the lower time. Give the child 20 minutes left and take 30 away: only about 15 go, the app says that the child keeps 5 minutes to finish up, and the notes at 5 minutes, 1 minute and 30 seconds still come before the notice. (The settings window and `gg` can keep one minute more than the phone: their used time can be half a minute behind the service.) Then **+15 min** gives the time back: the app says "+15 min for ... today", and the + buttons do this also when "Extra time per day, at most" is 0 (giving back is no extra time). In **Rules**, "When you take time away, … keeps" can be set to 1 minute or nothing; with "Nothing", taking away all the time left brings the notice at once. On a day without a limit the app says that there is nothing to take; a day that is given no limit after time was taken away has no limit either, and the page shows no "less than planned". The child's window lists under "What your parents can do" that time can be taken away for today. `gg extra --user Kai --minutes -30` does the same.

**The line about now.** Under the child's name the Today page says "At the PC now · <app>" while the child uses the PC, "Signed in, but away or behind the lock screen" after Win+L or after switching to another account, and "Not signed in" after the child signed out. It follows within a few seconds. Only the name of the app is shown, never the title of a window. Turn **Show which app is open right now** off (settings window: Protection; phone app: Family, with the parent PIN): the line then only says "At the PC now". With the PC off the line is not shown.

The numbers stay in step: leave the settings window open on the Today page while the child uses the PC and the time used counts up there too (it follows the service within about half a minute). A change made in the settings window or with `gg` shows in the phone app within a few seconds. Minimise the settings window for a few minutes and bring it back: the time used is up to date at once. While the window is minimised its page asks the program nothing; in Task Manager `GuardianGate.exe` and its `msedgewebview2.exe` processes use less processor time than while the window is open, though not none.

Without the phone, the simulator does the same from any computer with Node:
```
node tools/phone-sim.mjs pair "<link from Copy link>" "Test phone"
node tools/phone-sim.mjs send type=get-state
node tools/phone-sim.mjs send type=extra-time childId=<id from get-state> minutes=-15
```

**Protection**: the check list, **Turn protection off/on** and **Uninstall**. While protection is off there are no limits at all.

## 5. Protection checks
- **Safe Mode.** On the sign-in screen, hold Shift and click Restart, then Troubleshoot, Advanced options, Startup Settings, Restart, 4. Sign in as the child: the rules still apply. (Phones cannot reach the PC in plain Safe Mode; 5 is Safe Mode with networking.)
- **Time zone.** After signing in again, the child cannot change the time zone in Settings, Time & language. If it changes anyway, the log shows `TAMPER CHECK: time zone changed`.
- **Clock set back.** As the administrator, set the date one day back while the child's time is used up: the child still has no time, the log shows `TAMPER CHECK: clock went back`, the phones get one "clock was set back" notification and the 7-day report of that day says "PC clock set back". Set the date back to automatic afterwards.
- **GuardianGate's window ended.** As the child, end GuardianGate in Task Manager (Details, the `GuardianGate.exe` of the child's own account): it is back within about 20 seconds. End it again each time it comes back, for a little over two minutes: the log shows `TAMPER CHECK: the child's window is not running`, the phones get one notification that GuardianGate's window is not running, and the 7-day report of that day says "GuardianGate's window could not run". Both come once a day. The time still counts meanwhile, and when it is up the PC goes to the sign-in screen without the notice.
- **Locked PC.** Win+L on the child's account: the time stops counting.
- **Damaged settings.** If `settings.json` is damaged, GuardianGate uses `settings.json.bak`, or the last rules it loaded.
- **Websites.** Rules apply to Edge and Chrome while the child is signed in (restart the browser to be sure). Check at `edge://policy` or `chrome://policy`. Firefox and other browsers are not covered yet: while the website rules are on, the phones hear once a day when one is used, and the 7-day report names the minutes spent in it.

## 6. Updating
Updates arrive by themselves: a few minutes after start and then every 6 hours the service checks GitHub for a newer release, downloads `GuardianGate-Setup.exe` with its checksum file and its signature file `GuardianGate-Setup.exe.sig`, checks that the signature was made with the release key, saves a copy of the settings in `C:\ProgramData\GuardianGate\backup` and installs it. A release without a valid signature is never installed, and while `service/UpdateKey.cs` holds no public key the PC refuses every update (see README, Releasing a signed update). Nobody has to sign in or type a password. Switch: Protection, **Install updates automatically**. To check: after an update, the Protection page shows the new version and the children, rules, used time and phones are unchanged.

To update by hand, run the new `GuardianGate-Setup.exe`. It shows **Update GuardianGate** and keeps the children, rules, used time, phones and relay connection. A PC installed with the old `install.ps1` is updated the same way. Before the first save in a new format, the old settings are kept as `settings.v0.json`.

The relay passes the messages between phone and PC without reading them, and it still reads families and phones stored by older relay versions, so the PC and the relay do not have to be updated at the same time. Deploy the relay (`cd relay`, `npm run deploy`, which also builds the phone app) when a release changes it.

## 7. Uninstall
Settings, Apps, GuardianGate, Uninstall (or the button on the Protection page). The children's accounts stay. Safe Mode and time zone settings go back to the Windows defaults, and website rules are removed. Untick **Keep the rules and used time** to remove those too; this also deletes the family on the relay, so no paired phone can reach the PC again.

## Commands for advanced use
Setup also adds the `gg` command (in a new administrator prompt). Everything in the screens can be done with it as well:

| Command | What it does |
|---|---|
| `gg status` | today's time per child |
| `gg check` | the protection check list |
| `gg list-accounts`, `gg sessions` | accounts, and signed-in sessions with whether their time counts |
| `gg link --user Kai --limit 120 --bedtime 21:00-07:00` | link a child or change the everyday rules (keeps the weekly plan) |
| `gg schedule --user Kai --days fri --limit 180 --bedtime 22:00-08:00` | rules for some days (`mon-thu`, `sat,sun`, `weekend`, `all`; German too: `fr`, `mo-do`) |
| `gg exception --user Kai --from 24.12.2026 --to 26.12.2026 --limit 300 --bedtime off --note Christmas` | other rules on dates; `--remove 24.12.2026` removes them |
| `gg extra --user Kai --minutes 30`, `--minutes -30`, `--no-bedtime-tonight` | more time today, less time today (the child keeps the time used and the time to finish up), or no bedtime tonight |
| `gg lock --user Kai`, `gg unlock --user Kai` | lock now, unlock |
| `gg web --user Kai --block tiktok.com --only school.edu --safesearch on --private-windows off` | website rules |
| `gg report --user Kai --days 7` | time per day and per app, sign-outs and parent actions |
| `gg relay-setup`, `gg relay-invite` (prints the QR code), `gg phones`, `gg phone-remove --id <id>` | phones |

Logs: Event Viewer, Windows Logs, Application, source `GuardianGate`.

Not in this version: notifications in the installed phone app, and a screenshot on request.
