# Privacy

GuardianGate is made so that what happens on the child's PC stays there. The child is told what is kept.

What it never does: no screenshots, no keystroke logging, no reading chats or messages, no list of visited websites,
no advertising and no usage statistics.

## On the child's PC

Everything below is in `C:\ProgramData\GuardianGate`, which only Windows itself (SYSTEM) and administrators can read.

- **Settings**: the children (name, Windows account), their rules, website lists, the parent PIN as a salted hash, and
  the keys of the paired phones and which notifications each phone wants.
- **Activity**: per child and day the minutes used, the names of the apps used and for how long, and events such as
  "more time given" or "the notice was closed". The phone app shows the last 7 days; older days are removed after 14.
  The Today page also shows whether the child is signed in and at the PC at this moment and, unless a parent turns
  it off, the name of the app in front: the name only, as in the report, never a window title.
- **Problem reports and logs**: the GuardianGate version, the Windows version and the error. Every Windows account name,
  every child's name, the PC name and the user folder are taken out. Reports are never sent by themselves; the parent can copy one into a GitHub issue.

## Between the PC and the phone

Phone and PC talk through a small relay on Cloudflare (`api.guardiangate.gaberstein.dev`), or directly on the home
Wi-Fi when the installed app and the home link are on.

Every message, notifications included, is end-to-end encrypted (AES-256-GCM). The key is made on the PC and reaches the
phone only inside the QR code, after the `#`, which browsers do not send to any server. The relay cannot read the
messages: not the children's names, the rules, the times or the app names.

## What the relay keeps

- A random family id, and SHA-256 hashes of the PC's and each phone's access token (not the tokens themselves).
- For each paired phone: a short id, the name typed when pairing (for example "Anna's phone") and when it was paired.
- For phones with notifications on: the push address given by the phone's push service (Google, Mozilla, Apple or
  Microsoft) and its keys. The notification content itself is encrypted as above.
- While a phone is being paired: a hash of the pairing code and the number of tries, for at most 10 minutes.
- When the PC was last connected, and when the family was created.
- For the limits on pairing tries and new families: the caller's IP address with a count, for up to one day.

A family whose PC has not connected for 30 days and that has no phone is removed. Uninstalling GuardianGate with its
data removes the family from the relay. Cloudflare, which runs the relay, sees IP addresses as any web host does.

## On the phone

The app keeps the pairing (family id, key and token), the language and theme and, when the app lock is on, a hash of
its code. Unpairing removes them.

## Other services the PC contacts

- **GitHub**, to look for updates (about every 6 hours) and download them. GitHub sees the PC's IP address.
- **Cloudflare's family DNS** (`1.1.1.2` / `1.1.1.3`), only when the whole-PC web filter is on. It answers the PC's
  website look-ups, as any DNS server does.
