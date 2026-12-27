# Security

GuardianGate runs as a Windows service on a family PC and talks to the parent's phone through a relay. If you find a
way around it or into it, please tell us privately first, so it can be fixed before others can use it.

## How to report

Use GitHub's private vulnerability reporting:
https://github.com/DGaberstein/GuardianGate/security/advisories/new

Please do not open a public issue for a security hole. Include what you did, what happened, the GuardianGate version
(Settings, Protection) and the Windows version. A problem report from Settings, Protection helps too; it holds no
passwords, rules or names.

You get an answer within a week. When the fix is released, the advisory is published and you are credited if you
want to be.

## What is in scope

- The service, the child's window and notice, the setup and the settings windows (`service/`).
- Updates: anything that makes a PC install a setup file that was not signed with the GuardianGate release key.
- The phone app (`app/`) and the relay (`relay/`): reading or changing another family's data, pairing without the QR
  code, a phone doing more than it may (for example removing a child without the parent PIN).
- The home Wi-Fi link: reaching it from outside the home network, or without a paired phone.
- A standard child account getting around the rules: more time, ending the notice, turning the service off, changing
  the settings.
- The build and release files (`.github/workflows/`, `installer/`).

## What is known and not a hole

These are written down here or in the README and cannot be fixed inside Windows alone:

- A child account that is a Windows administrator can turn everything off.
- Someone who can start the PC from a USB stick or change the BIOS/UEFI settings can get around it.
- Website rules per child work in Edge and Chrome only; other browsers are reported to the parent, not blocked.
- GuardianGate's window in a child's session runs as the child, so Windows lets the child's own programs reach into
  it. A program put into it can say that the notice is up without showing it. That gains the wait for a parent each
  time (3 minutes for the first two times a day, 30 seconds after that); then the PC goes to the sign-in screen,
  and the day's report says so. The time itself is counted by the service, not by that window.
- A VPN, or a secure-DNS server that is not on the block list, can go around the whole-PC web filter.

## Supported versions

Only the newest release gets fixes. PCs update themselves unless the parent switched that off.
