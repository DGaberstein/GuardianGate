# The installed phone app

The same app as the web app, packaged with [Capacitor](https://capacitorjs.com) so it can use the **direct link on the home Wi-Fi**. A web page from an https address may not open a connection to a PC on the local network; an installed app may.

What the installed app does differently:
- At home it talks to the PC directly (`ws://<PC address>:47190/gg/`), also when the internet is down. It learns the address from the PC through the encrypted relay link. Away from home it uses the relay, like the web app.
- The direct link is plain `ws://`, but every message on it is end-to-end encrypted with this phone's key, exactly as through the relay. The PC hangs up on anything else.
- Notifications are not in the installed app yet (they need Firebase or Apple push setup). Pair the web app too if you want them.
- Pair it by pasting the link (GuardianGate settings, Phones, Pair a phone, Copy link). Scanning the QR code opens the browser version.

The PC must allow the link: GuardianGate settings, Phones, **Allow the direct link**.

## Build for Android
Needs Node 20 and [Android Studio](https://developer.android.com/studio).
```
cd app
npm install
npx cap add android        # once: makes the android/ folder
npm run android            # builds, copies into android/, opens Android Studio; press Run
```

## Build for iPhone
Needs a Mac with Xcode.
```
cd app
npm install
npx cap add ios            # once: makes the ios/ folder
```
Then in `ios/App/App/Info.plist` allow connections inside the home network:
```xml
<key>NSAppTransportSecurity</key>
<dict><key>NSAllowsLocalNetworking</key><true/></dict>
<key>NSLocalNetworkUsageDescription</key>
<string>GuardianGate talks to your child's PC directly on your home Wi-Fi.</string>
```
and run `npm run ios`.