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

Logs: Event Viewer, Windows Logs, Application, source `GuardianGate`.

Not in this version: the phone connection, website filter, on-request screenshot and "ask for more time" on the PC. The agent only enforces time limit, bedtime and lock.
