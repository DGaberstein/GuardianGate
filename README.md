# GuardianGate

An open parental control for Windows: the child knows it is there and sees the rules. The parent sets it up on the child's PC and manages it from a phone.

## What it does
- **Time a day and bedtime**, with a different plan for each weekday and dates with other rules (holidays, birthdays, an exam day). A bedtime past midnight belongs to the evening it starts on.
- **The child's PC shows it openly**: time left in the tray, a note with a sound 10 and 5 minutes, 1 minute and 30 seconds before the end (on the screen in use), and a full-screen notice when time is up.
- **The parent can step in on the child's PC**: on that notice, the parent PIN (set in Settings, Protection) unlocks the PC, adds 15, 30 or 60 minutes, or skips bedtime for one night. The PIN can do nothing else. While no PIN is set, the parent's Windows password works there instead. The phone can always answer too.
- **Activity for the parent**: time per day and per app, and when a parent stepped in or the child tried to get around the notice. Only app names are kept, and the child is told. The phone app shows the last 7 days; the PC keeps 14 days and then removes them. Used time is saved every 30 seconds, so a power cut can lose up to 30 seconds of it.
- **Websites** in Edge and Chrome per child: a block list or "only these sites", safe search, no private windows.
- **A web filter for the whole PC** (optional): dangerous sites, or also adult content, for the whole PC through Cloudflare's family DNS; Edge, Chrome and Firefox cannot use their own secure DNS, and the firewall blocks well-known public DNS servers (Cloudflare 1.1.1.1, Google, Quad9, OpenDNS, AdGuard) while it is on. Turning it off puts back the DNS and browser settings that were there before. VPNs and secure-DNS servers that are not on that list can still go around it.
- **A direct link on the home Wi-Fi** (optional) for the installed phone app: at home it talks to the PC directly, also without internet. Every message is still end-to-end encrypted; see [`app/NATIVE.md`](app/NATIVE.md).
- **Hard to get around**: works in Safe Mode, children cannot change the time zone, time behind the lock screen does not count, and closing the notice sends the child to the sign-in screen. If GuardianGate's own window on the child's screen is kept from running for two minutes, the parent's phones are told and the 7-day report says so. The child's programs stay open there for 10 minutes (the parent can choose 0 to 60 in Settings, Protection), then GuardianGate signs the child out for real and closes them. Turning it off, changing settings or uninstalling needs the administrator's password.
- **A phone app for the parent**: time left, whether the child is at the PC right now and which app is open (its name only; a parent can turn that off), lock and unlock, more time, less time for today (the child keeps the time already used and 5 minutes to finish up, so the end never comes as a surprise; the parent can choose 1 minute or nothing), no bedtime tonight, the weekly plan, websites and the 7-day report, which also names a browser without the website rules, a clock set back and GuardianGate's window being kept from running, from home or away. A change made on the PC or a minute of time used is on the phone within seconds. Changes that take protection away (removing or adding a child, turning the whole-PC filter off, when the child's programs are closed) and the choice whether the app in front is named also need the parent PIN that was set on the PC; without a PIN they can only be made on the PC. The app itself can be locked with a code (Family, Lock this app). It is a web app served by the relay: open it on the phone and add it to the home screen.
- **Notifications on the phone**, also while the app is closed: the child asks for more time, time is up, bedtime, the notice was got around, wrong parent passwords, a parent password was used, another browser was used. Each phone picks which ones it wants. A problem that gets in the way of the rules is always told: the settings cannot be read, a child has an administrator account, the clock was set back, or GuardianGate's window on the child's screen is kept from running. All of them are end-to-end encrypted like everything else.
- **Works offline**: the rules run on the PC, so protection keeps working without internet; only the phone needs it. The phone connects through a small relay, so nothing has to be opened on the home network.

- **Problem reports**: if something goes wrong, GuardianGate writes a short report (version, Windows version, the error; no passwords, rules or names). The parent screens show it with **Copy** and **Copy and open GitHub**, and Settings, Protection lists the recent ones. Please paste it into a [new issue](https://github.com/DGaberstein/GuardianGate/issues/new/choose).

What it does not do: no hidden screenshots, no keystroke logging, no reading chats.

## What it looks like
| Settings: today | Settings: weekly plan | Settings: last 7 days |
|---|---|---|
| ![Today](docs/screens/w1-settings-today.png) | ![Weekly plan](docs/screens/w2-settings-rules.png) | ![Last 7 days](docs/screens/w3-settings-report.png) |
| **Settings: websites** | **Settings: pairing a phone** | **Settings: protection** |
| ![Websites](docs/screens/w6-settings-web.png) | ![Pairing a phone](docs/screens/w8-settings-pairing.png) | ![Protection](docs/screens/w5-settings-protection.png) |
| **Setup** | **The child's PC: time is up** | **The child's window** |
| ![Setup wizard](docs/screens/1-setup-welcome.png) | ![Time is up](docs/screens/7-child-time-is-up.png) | ![Child window](docs/screens/6-child-window.png) |
| **Phone app: today** | **Phone app: weekly plan** | **Phone app: last 7 days** |
| ![Phone app, today](docs/screens/p1-phone-today.png) | ![Phone app, weekly plan](docs/screens/p2-phone-rules.png) | ![Phone app, last 7 days](docs/screens/p4-phone-report.png) |

All pictures are made by `GuardianGate.exe --preview-shots docs/screens` with one sample family (Kai and Mia) and a fixed sample date, so a picture only changes when its screen does. `--only <name or group>` takes just the named pictures; nothing appears on the desktop while they are taken. The menus of the two icons beside the clock (`t1-tray-parent.png`, `t2-tray-child.png`) are drawn without being opened. The phone app's pages, its pairing screen (`p6-phone-pairing.png`) and the demo (`d1-demo.png`) are the app's own pages, shown by the program with its sample family. The relay's start page (`r1-relay-start.png`) is written to a file first: `node tools/render-status-page.mjs <file>`, then set `GG_SHOT_RELAY_PAGE` to that file and take `--only relay`.

`GuardianGate.exe --preview-perf <file.json>` measures the same screens with the same sample family, also without showing anything on the desktop: how long each window takes to open, a tab change, what an open window costs while nothing happens (the settings window also while it is minimised), and whether every page fits at 11 screen sizes from a small phone to a 4K screen. It takes about 11 minutes (`--runs 1`: about 3). `node tools/perf-report.mjs <before.json> <after.json>` prints two runs side by side.

To try every screen yourself without installing anything: `GuardianGate-Setup.exe --preview`. It uses sample children, needs no administrator rights and changes nothing on the PC. The phone app's preview is at https://api.guardiangate.gaberstein.dev/app/#demo.

## Install
Download `GuardianGate-Setup.exe` from the [latest release](https://github.com/DGaberstein/GuardianGate/releases/latest) or from https://guardiangate.gaberstein.dev/, and run it on the child's PC while signed in as the administrator. Setup asks which accounts belong to children and what their rules are. Afterwards, **Start menu, GuardianGate** opens the settings, and **Settings, Apps** can uninstall it. Both need the administrator's password.

To connect a phone: on the PC, open GuardianGate settings, Phones, Pair a phone, and scan the QR code with the phone's camera. Messages between phone and PC are end-to-end encrypted: each phone's key travels in its QR code and the relay never sees it.

Everything can be done in the screens: setup, the settings window on the PC and the phone app. The `gg` command does the same from a terminal, for advanced use.

Step-by-step testing, including what to try as the child: [`installer/TESTING.md`](installer/TESTING.md).

## Make the PC itself safe
GuardianGate runs on Windows, so someone who can start the PC from a USB stick or change the firmware settings can get around it. On the child's PC:
- Set a **BIOS/UEFI password** (the setup password, not only a power-on password), so the boot order and the clock cannot be changed.
- In the BIOS/UEFI, start **only from the internal disk**: no USB sticks or network boot.
- Turn on **BitLocker** (or Device encryption), so the disk cannot be read or changed from another system.
If the clock is set back anyway, GuardianGate keeps counting the day it knew, notes `TAMPER CHECK: clock went back` in its log and tells the parent's phones once.

## Updates
Updates arrive by themselves, also while the child is signed in and without anyone typing a password. A few minutes after the PC starts and then every 6 hours, the GuardianGate service asks GitHub for the newest release of this project. When it is newer, the service downloads `GuardianGate-Setup.exe` with its checksum and signature files, checks that the file matches its checksum and is signed with the GuardianGate release key, saves a copy of the settings and installs the new version. A setup file without a valid signature is never started. The children, rules, used time and paired phones stay as they are, and protection starts again with the same settings. To switch this off: Settings, Protection, **Install updates automatically**.

## Privacy, security and changes
- [`PRIVACY.md`](PRIVACY.md): what stays on the PC, what passes the relay (end-to-end encrypted) and what the relay keeps.
- [`SECURITY.md`](SECURITY.md): how to report a security hole privately, and what is in scope.
- [`CHANGELOG.md`](CHANGELOG.md): what changed in each version.

## How it fits together
| Folder | What it is | State |
|---|---|---|
| `service/` | `GuardianGate.exe`, C# .NET 8: the Windows service, the setup and settings windows, the child's screen, and the `gg` command | Working; the version is in `service/GuardianGate.Service.csproj` |
| `service.Tests/` | xUnit tests: rules and weekly plan, parent sign-in, sign-out decisions, activity and reports, settings upgrades, the rules editor, web filter, phone commands | Run by `build-release.ps1` |
| `relay/` | Cloudflare Worker and Durable Objects: pairs phones with the PC by an 8-character code, passes messages, tells phones whether the PC is online, and serves the phone app at `/app/` | Deployed at https://api.guardiangate.gaberstein.dev |
| `app/` | React + Vite phone app for the parent (English/German, always dark), as a web app and as an installed app (Capacitor, `app/NATIVE.md`). `#demo` shows the design preview with sample data | Connected to the PC through the relay, or directly at home |
| `tools/` | `phone-sim.mjs`, a command-line stand-in for the phone, for testing; `design-sync.mjs` for the look (see `design/`); `render-status-page.mjs` and `perf-report.mjs` for the pictures and the measuring run; `check-version.mjs` and `check-locks.mjs`, the build's checks of the version number and the lock files; `ReleaseSigner/`, which makes the release key and signs a release | |
| `installer/` | `build-release.ps1` and the testing guide | |
| `design/` | `gg.css`, the one look of every screen, taken from the website's stylesheet (a dated copy is in `design/website/`); `node tools/design-sync.mjs` carries it into the PC program and the relay. Also the early design sketches | The build stops when the program or the relay differs from `gg.css` |

One program does every job on the PC, chosen by how it is started: by Windows as the service, double-clicked as setup or settings, by the service as the child's screen in their session, or as `gg` on the command line.

Settings live in `C:\ProgramData\GuardianGate`, readable only by administrators. Each settings file has a version number: a new version reads older files as they are, and keeps fields it does not know yet, so updating never loses rules.

## Build it yourself
Needs the .NET 8 SDK (a newer SDK works too; with only a newer runtime installed, run `set DOTNET_ROLL_FORWARD=Major` first) and Node 22.
```powershell
./installer/build-release.ps1        # tests, then dist/GuardianGate-Setup.exe and a zip
cd app;   npm ci;      npm run dev   # phone app preview on http://127.0.0.1:5173
cd relay; npm ci;      npm run deploy  # builds the phone app into relay/public/app, then deploys
# once, for notifications: node scripts/make-vapid.mjs, then npx wrangler secret put VAPID_PRIVATE_JWK
```

## WebView2 Data Directory Permissions Fix (v0.6.1)

**Problem**: When the child user logs in, the child window runs as the child account, but the WebView2 data directory was created by the service (running as Admin/SYSTEM) with permissions that only allowed Admin/SYSTEM to write to it. This caused the "The data directory could not be created" error.

**Solution**: In `service/WebUi.cs`, when creating the WebView2 data folder, we now:
1. Explicitly add full control permissions for the current user (the child account running the window)
2. Used `WindowsIdentity.GetCurrent().Name` to get the current user's identity
3. Applied the permission with inheritance so child files/folders also get the correct permissions

**Code change** (line 182-197 in `WebUi.cs`):
```csharp
// Ensure the folder exists with permissions for the current user.
if (!Preview.On)
{
    Directory.CreateDirectory(data);
    try
    {
        var di = new DirectoryInfo(data);
        var security = di.GetAccessControl();
        // Add full control for the current user (this account is running the child window)
        var user = WindowsIdentity.GetCurrent().Name;
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, 
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, 
            PropagationFlags.None, AccessControlType.Allow));
        di.SetAccessControl(security);
    }
    catch { } // best effort: if this fails, WebView2 may still work or fail with its own error
}
```

**Package reference added** to `GuardianGate.Service.csproj`:
```xml
<PackageReference Include="System.Security.AccessControl" Version="6.0.0" />
```

**Build command after this fix**:
```powershell
.\installer\build-release.ps1
```

**Manual fix for existing installations**:
If you're seeing this error, delete the existing WebView2 folder before running the new setup:
```
C:\Users\<ChildUsername>\AppData\Local\GuardianGate\WebView2
```

Then install the new version - the folder will be created with the correct permissions.

## Releasing a signed update
Every update must be signed with the release key, which never goes to GitHub. The program has only its public half (`service/UpdateKey.cs`); while that is empty, PCs refuse every update.

1. Once: `installer\new-signing-key.ps1` makes the key. The private key is saved password-protected in `%USERPROFILE%\GuardianGate-signing` (never inside the repository) and the public key is written into `service/UpdateKey.cs`. Back up the key file and its password offline, then commit `service/UpdateKey.cs`.
2. Per release: push the tag `v<version>` (it must match `<Version>` in `service/GuardianGate.Service.csproj`, and the tag build fails while `service/UpdateKey.cs` has no public key). The build makes a **draft** release with `GuardianGate-Setup.exe` and its `.sha256`; PCs never install drafts.
3. Download the draft's setup file (or build it with `installer/build-release.ps1`), check that its sha256 matches the `.sha256` file, and run `installer\sign-release.ps1 -Exe <path to GuardianGate-Setup.exe>`. It writes `GuardianGate-Setup.exe.sig` and checks it against the key in `service/UpdateKey.cs`.
4. Upload `GuardianGate-Setup.exe.sig` to the draft and publish it.

PCs on a version before 0.6.0 take 0.6.0 with their older updater, which checks only the checksum. From 0.6.0 on, every update must be signed.

## Roadmap
1. Notifications in the installed phone app (Firebase / Apple push), and opening it from the QR code
2. One daily time shared across several PCs
3. Firefox in the per-child website rules
4. A signed setup file, so Windows shows no warning
