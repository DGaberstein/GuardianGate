# Changes

## 0.6.0

The version number jumps to 0.6.0 so that it is above every earlier build. Settings, rules, used time and paired
phones from earlier versions are kept.

### Updates
- Updates are signed with a release key kept off GitHub; a PC never starts a setup file without a valid signature.
- An update that does not start is rolled back to the version before, and the settings backups are removed by date.
- The service unpacks its own files into a folder only Windows and administrators can write.
- One version number for the whole project; a release build stops when the tag says something else.

### The child's PC
- A parent PIN, set in Settings, Protection, unlocks the PC, gives more time or skips bedtime on the child's screen.
  It can do nothing else. Without a PIN the Windows administrator password works as before. Wrong tries are counted
  on disk, and the typed account name is never sent or logged.
- After time is up the child is really signed out after a time the parent chooses (10 minutes unless changed).
- The notice checks every screen and virtual desktop, follows screen changes and says what is true.
- Warnings at 10, 5 and 1 minute and 30 seconds, each once, with a sound, on the screen in use.
- When a parent takes time away, a note in the corner tells the child at once how much, and what is left.
- The child's window says when GuardianGate is not answering, shows the website rule that is really set, and shows
  names in any script.
- A clock set back does not start a new day; the parent hears about it.
- When GuardianGate's window on the child's screen is kept from running for 2 minutes (ended again and again, held
  still, or its place taken by another program), the parent's phones are told and the 7-day report says so, once a
  day. The time still counts meanwhile, and the PC still goes to the sign-in screen when it is up.
- GuardianGate takes no startup hook from the environment (`DOTNET_STARTUP_HOOKS`), so no file can be loaded into
  its windows that way.
- Browser rules and system protection are checked again on a timer. Setup warns about accounts without rules and
  about children with administrator accounts.
- Turning the whole-PC filter off puts back exactly the DNS and browser settings that were there; public secure-DNS
  servers are blocked while it is on. Other browsers are named honestly, and the parent hears when one is used.

### The phone app and the settings window
- A command counts once, even after a retry; extra time has a daily cap per child (3 hours unless changed).
- The parent can answer the child's request for more time in the app and in the settings window.
- Removing or adding a child, turning the filter off, the sign-out option and the choice whether the app in front
  is named need the parent PIN from a phone. The app itself can be locked with a code.
- Pairing codes are valid 10 minutes; the home link takes only paired phones; the relay limits pairing tries.
- When the PC does not answer, the page says why and offers Try again; old numbers show the time they are from.
- Unsaved changes survive a tab switch, the back gesture goes back a tab, and the pairing key leaves the address bar.
- Saving the week sends only the changed days; a save made on an outdated plan is refused instead of overwriting
  another phone's change.
- Less time today: −15, −30 and −60 minutes on the Today page, beside "More time today", and
  `gg extra --minutes -30`. It counts for today only and leaves the weekly plan as it is. Extra time given today is
  taken back first; more time later first gives back what was taken. The child keeps the time already used and
  5 minutes to finish up, or 1 minute or nothing when the parent chooses that under Rules. When nothing can be
  taken, the app says why. From a phone it needs no parent PIN.
- The Today page says whether the child is signed in and at the PC right now and names the app in front, its name
  only. "Show which app is open right now" turns the name off: on the Protection page of the settings window, and
  on the Family page of the phone app with the parent PIN.
- The 7-day report also names the minutes in a browser the website rules do not cover and a PC clock that was set
  back.
- The devices stay in step. The settings window reads the used time and the report as they are now; before, its
  numbers stood still from the moment it was opened. The PC sends the state to the phones within seconds of a
  change instead of once a minute, the app asks for the state as soon as an alert arrives, and on the home Wi-Fi
  link it asks every 20 seconds.
- A page is drawn again only when the numbers from the PC changed. A minimised settings window tells its page
  that nobody sees it: the page then asks the program nothing, and asks at once when the window is back.
- On a touch screen a child's chip, a switch and an option of a choice take the finger on 44 px, though they are
  drawn smaller, as on the website.

### Safety of the settings
- The last good rules are kept and used when the settings file is damaged; the parent is told.
- The service keeps running when no copy of the settings can be read: the look for updates no longer ends it.
- The settings window takes no WebView2 switches from the environment (another browser program, another profile
  folder, remote debugging).
- One child's problem does not stop the rules for the others. Every program that saves the settings takes the same lock.
- Setup moves aside a data folder that another account made before the first install, and takes back one found
  later in place, keeping the settings and the used time. Setup checks the folder before it changes anything else.
- When the data folder is taken back from another account, every phone is unpaired, because that account could have
  added a phone of its own. The old phone list is kept in the backup folder and never used again. The settings
  window says so at the top of every page until a phone is paired again.
- The locks that keep saves in turn are files in the protected data folder, so another program on the PC can no
  longer hold them and stop the settings from being saved or a parent from signing in on the notice.
- Fields written by a newer version are kept by an older one.
- A second "time is up" alert comes after more time was given; time counts once when a child has two sessions.
- Problem reports leave out every account and child name, and the phone gets no raw error text.
- The older settings window keeps days with other rules in the order they were added and marks the one that counts.

### The look
- One stylesheet, `design/gg.css`, taken from the website's stylesheet, is the source of the look. The colours and
  sizes for the PC program and for the relay are made from it.
- The website's two fonts, Atkinson Hyperlegible Next and Mono, come with the app and the PC program. No page loads
  a font from another site.
- The relay's start page has the website's look: the dot grid, the name in dots, the status with its lamp, dotted
  dividing lines and the dot buttons. Nothing on it glows or moves on its own, and its fonts come from the relay itself.
- The phone app, the settings window on the PC and the demo have the website's look: the dot grid whose purple dots
  follow the mouse, the time panel with a bar of dots, dot buttons with one white main action, labels in plain
  letters and, on the PC, page titles in dot words. The menu stands in the page: at the bottom on a phone, as a
  column on the left on the PC. Nothing glows or flashes, and a page is there at once after a tab change.
- The settings window on the PC writes its page names in Doto, the dot typeface of the website's headings, when the
  Doto font file comes with the program; without it they stay drawn in dots. What the child sees stays drawn.
- The Phones page of the settings window and the phone's pairing screen show the website's sphere of dots, with the
  way from the phone over the relay to the PC. When the page is shown it turns slowly and sends its message twice,
  then stands still with the whole way lit until the page is opened again. It moves only while it can be seen, and
  stands still from the start for someone who asked for less motion.
- The relay's start page shows the same sphere of dots between phone, relay and PC, as a still picture without any
  script. Phones see it once the relay is deployed again.
- The app's own stylesheet only lays out; every colour, font and corner comes from `design/gg.css`. The dot letters
  are the same on the website, in the app and in the PC program.
- The sizes of type and the corners are the website's own steps: running text in the app is 16 px, the small print
  14 px, the names of the tabs 13 px, and a status has the corner of a button. On a phone 320 px wide the names of
  the tabs fit, in German too.
- With a Windows contrast theme, switches, chosen chips and choices and the open tab can be told apart in the app.
- A page opens at its top after a tab change, also when the page before was scrolled down. A phone held sideways
  shows the app over the whole screen instead of a small phone drawn on it.
- Setup, uninstall, the older settings window, their dialogs, the questions and the problem report have the
  website's look too. Their colours, sizes and fonts come from `design/gg.css`. Buttons are dot panels whose dots
  light from the left when pointed at, with one white main action. Switches, fields, choices and menus are drawn as
  the website's, a status has a small lamp, dividing lines are rows of dots and labels are in plain letters. Behind
  the page is the website's dot grid, and a long page has a thin thumb at its right edge in place of Windows' scroll
  bar. The child's window, the warning note and the notice are built from the same parts.
- The purple dots behind a page follow the pointer without a timer, so an open window that is left alone does no
  work for them.
- The Phones page of the older settings window is built once instead of twice while no phone is paired, and opens
  in about a fifth of the time.
- The menus of the two icons beside the clock, the parent's and the child's, have the same dark look as the lists
  of choices.
- With Windows animations turned off, the PC program shows every change at once.
- A name with an "&" is shown as typed in a choice list and beside a switch.
- The child's window is laid out as the website shows it: a bar with the name and the close sign, the greeting in
  dots, the time left on a display panel with its bar of dots, then the two buttons and the two lists. The choices
  of "Ask for more time" are chips. The window is a little lower than before, and its bar of dots is drawn only
  when the time changes. It says that parents see which apps are used, and only their names, and that they can
  lock the PC, give more time or take time away for today.
- The warning note in the corner stands still, as the website shows it: a raised panel with the number in dots, a
  bold line and one line under it. Nothing on it blinks or runs down, and it is not drawn 25 times a second any
  more. The number is white, orange in the last minute and when a parent took time away, red for the last
  30 seconds and green when a parent gave more time. The note goes after 10 seconds; the pointer on it holds it, a click closes it.
- The notice that covers the screen has the website's look: the screen black with a still grid of purple dots, the
  shield, the title in dots, the line under it, the countdown and the two buttons. What is behind it is drawn once
  and never again; the line of dots that swept down the screen and the dots that lit around the pointer are gone,
  and with them the timer that ran 30 times a second while the notice was up. The request for more time and the
  parent sign-in are lower and keep their buttons on a screen of 1280 x 720. Every text of the notice, and
  everything that keeps it in front on every screen, is as it was.

### Build
- Package versions are fixed by lock files and installed with `npm ci`; the build actions are pinned by commit and
  only the draft-release step may write to the repository.
- The build stops when the colours and sizes in the PC program or the relay differ from `design/gg.css`.
- The pictures of every screen are taken without showing anything on the desktop, with a fixed sample date, so a
  picture only changes when its screen does; `--only` takes single ones. `GuardianGate.exe --preview-perf` measures
  how long the windows take to open, a tab change, what an open window costs while nothing happens (the settings
  window also minimised) and whether every page fits at 11 screen sizes.
