# GuardianGate

An open (not hidden) parental control for Windows. The child knows it is there. The parent manages it from a phone.

| Folder | What it is | State |
|---|---|---|
| `service/` | C# .NET 8 Windows service: daily time limit, bedtime, lock now, ends the child's session | Time limit, bedtime, lock, per-child website filter (Edge/Chrome policies), relay connection, phone removal, weekly plan with date exceptions, "time is up" screen on the child's PC with parent unlock by password. Runs in Safe Mode, blocks time zone changes, does not count locked-screen time, survives damaged settings files. Set up with the `gg` command; `gg check` confirms the protection. |
| `service.Tests/` | xUnit tests: rules, web filter, phone commands, safe file writes, relay envelope | |
| `tools/` | `phone-sim.mjs`: stand-in for the phone while the app is not wired up | |
| `relay/` | Cloudflare Worker + Durable Object that pairs phone and PC and forwards messages | Deployed: https://guardiangate-relay.dgaberstein.workers.dev (9/9 smoke test) |
| `app/` | React + Vite phone app and child PC window (English/German, dark/light) | UI works with sample data. Not yet connected to the PC service or relay. |
| `installer/` | Install, uninstall and release-build scripts | |

## Principles
- Open, not secret: no hidden screenshots, no keystroke logging, no reading chats.
- The child uses a standard Windows account; the parent keeps the administrator account.
- Time rules run on the PC itself, so they keep working offline.
- Screenshots (planned) only on request, with a visible notice on the child's PC.

## Install on a test PC
Download `GuardianGate-win-x64.zip` from the Actions run (Artifacts) or a Release, then follow `installer/TESTING.md`.

## Build it yourself
```powershell
./installer/build-release.ps1      # tests + self-contained exe + zip in dist/
cd app;   npm install; npm run dev # UI preview on http://127.0.0.1:5173
cd relay; npm install; npx wrangler dev
```

## Roadmap
1. App UI talks to the relay (PC side is done)
2. Web filter for Firefox / DNS category lists
3. Screenshot on request with notice
4. Shared daily time across several PCs
