# GuardianGate

An open (not hidden) parental control for Windows. The child knows it is there. The parent manages it from a phone.

| Folder | What it is | State |
|---|---|---|
| `agent/` | C# .NET 8 Windows service: daily time limit, bedtime, lock now, ends the child's session | Working. Unit tested. Set up with the `gg` command. |
| `agent.Tests/` | xUnit tests for the rule engine | 9 passing |
| `relay/` | Cloudflare Worker + Durable Object that pairs phone and PC and forwards messages | Smoke tested locally. Not deployed. |
| `app/` | React + Vite phone app and child PC window (English/German, dark/light) | UI works with sample data. Not yet connected to the agent or relay. |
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
1. Agent talks to the relay; the app controls the agent
2. Website filter
3. Screenshot on request with notice
4. Shared daily time across several PCs
