// Shows GuardianGate alerts while the app is closed. Each push holds a message the PC encrypted for this
// phone; it is opened here with this phone's key (kept in IndexedDB), so neither the relay nor the push
// service can read it.

// The "ask" alert's detail is "minutes|reason|note".
const askMinutes = (detail) => (/^\d+/.exec(String(detail ?? "")) ?? [""])[0];

const TEXT = {
  en: {
    ask: (c, d) => [askMinutes(d) ? `${c} asks for ${askMinutes(d)} more minutes` : `${c} asks for more time`, "Open the app to say yes or no."],
    "time-up": (c) => [`${c}'s time is up`, "The PC shows the notice. You can give more time in the app."],
    bedtime: (c) => [`Bedtime for ${c}`, "The PC shows the bedtime notice."],
    "got-around": (c) => [`${c} got around the notice`, "The notice was closed or pushed aside, so GuardianGate signed them out."],
    "wrong-password": (c) => [`Wrong parent passwords on ${c}'s PC`, "5 wrong tries on the notice. It waits before the next try."],
    "parent-used": (c, d) => d === "PIN"
      ? [`Parent PIN used on ${c}'s PC`, "A parent opened the notice with the GuardianGate PIN."]
      : [`Parent password used on ${c}'s PC`, d ? `Signed in as ${d}.` : "A parent signed in on the notice."],
    "other-browser": (c, d) => [`${c} used ${d || "another browser"}`, "The website rules only work in Edge and Chrome."],
    problem: (c, d) => d === "admin"
      ? [`${c} has an administrator account`, "GuardianGate can be switched off from it. Make it a standard account on the PC."]
      : d === "clock" ? ["The PC's clock was set back", "GuardianGate keeps counting the day it knew. Check the date and time on the PC."]
      : d === "window" ? [c ? `GuardianGate's window is not running on ${c}'s screen` : "GuardianGate's window is not running on the child's screen", "GuardianGate keeps starting it. The time still counts and the PC still signs out at the end, but without a warning before. Have a look at the PC."]
      : d === "folder" ? ["GuardianGate's data folder was taken back", "Another account on the PC had made it. GuardianGate took it back, kept the settings and unpaired every phone for safety. Pair your phone again and check the parent PIN on the PC."]
      : [c ? `GuardianGate has a problem on ${c}'s PC` : "GuardianGate has a problem on the PC", "It cannot read its settings, so the rules may not apply. Open GuardianGate on the PC and check the rules."],
    fallback: ["GuardianGate", "Something happened on the PC. Open the app to see."],
  },
  de: {
    ask: (c, d) => [askMinutes(d) ? `${c} bittet um ${askMinutes(d)} Minuten mehr` : `${c} bittet um mehr Zeit`, "Öffne die App, um ja oder nein zu sagen."],
    "time-up": (c) => [`Die Zeit von ${c} ist um`, "Der PC zeigt den Hinweis. In der App kannst du mehr Zeit geben."],
    bedtime: (c) => [`Schlafenszeit für ${c}`, "Der PC zeigt den Schlafenszeit-Hinweis."],
    "got-around": (c) => [`${c} hat den Hinweis umgangen`, "Der Hinweis wurde geschlossen oder verdeckt, darum hat GuardianGate abgemeldet."],
    "wrong-password": (c) => [`Falsche Eltern-Passwörter am PC von ${c}`, "5 falsche Versuche am Hinweis. Vor dem nächsten Versuch gibt es eine Wartezeit."],
    "parent-used": (c, d) => d === "PIN"
      ? [`Eltern-PIN am PC von ${c} benutzt`, "Ein Elternteil hat den Hinweis mit der GuardianGate-PIN geöffnet."]
      : [`Eltern-Passwort am PC von ${c} benutzt`, d ? `Angemeldet als ${d}.` : "Ein Elternteil hat sich am Hinweis angemeldet."],
    "other-browser": (c, d) => [`${c} hat ${d || "einen anderen Browser"} benutzt`, "Die Website-Regeln wirken nur in Edge und Chrome."],
    problem: (c, d) => d === "admin"
      ? [`${c} hat ein Administrator-Konto`, "Damit kann GuardianGate ausgeschaltet werden. Mach es am PC zu einem Standard-Konto."]
      : d === "clock" ? ["Die Uhr des PCs wurde zurückgestellt", "GuardianGate zählt weiter für den Tag, den es kannte. Prüfe Datum und Uhrzeit am PC."]
      : d === "window" ? [c ? `Das GuardianGate-Fenster läuft nicht auf dem Bildschirm von ${c}` : "Das GuardianGate-Fenster läuft nicht auf dem Bildschirm des Kindes", "GuardianGate startet es immer wieder. Die Zeit zählt weiter und der PC meldet sich am Ende ab, aber ohne Warnung vorher. Schau am PC nach."]
      : d === "folder" ? ["Der Datenordner von GuardianGate wurde zurückgeholt", "Ein anderes Konto am PC hatte ihn angelegt. GuardianGate hat ihn zurückgeholt, die Einstellungen behalten und zur Sicherheit alle Handys entkoppelt. Koppel dein Handy neu und prüfe am PC die Eltern-PIN."]
      : [c ? `GuardianGate hat ein Problem am PC von ${c}` : "GuardianGate hat ein Problem am PC", "Es kann seine Einstellungen nicht lesen, darum gelten die Regeln vielleicht nicht. Öffne GuardianGate am PC und prüfe die Regeln."],
    fallback: ["GuardianGate", "Auf dem PC ist etwas passiert. Öffne die App."],
  },
};

function readKey() {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open("gg", 1);
    req.onupgradeneeded = () => req.result.createObjectStore("keys");
    req.onerror = () => reject(req.error);
    req.onsuccess = () => {
      const get = req.result.transaction("keys").objectStore("keys").get("current");
      get.onsuccess = () => resolve(get.result);
      get.onerror = () => reject(get.error);
    };
  });
}

async function openSealed(record, sealed) {
  const raw = Uint8Array.from(atob(record.key.replace(/-/g, "+").replace(/_/g, "/") + "=".repeat((4 - (record.key.length % 4)) % 4)), (c) => c.charCodeAt(0));
  const key = await crypto.subtle.importKey("raw", raw, "AES-GCM", false, ["decrypt"]);
  const bytes = Uint8Array.from(atob(sealed), (c) => c.charCodeAt(0));
  const plain = await crypto.subtle.decrypt(
    { name: "AES-GCM", iv: bytes.slice(0, 12), additionalData: new TextEncoder().encode(`gg1|${record.family}|to-phone`) },
    key, bytes.slice(12));
  return JSON.parse(new TextDecoder().decode(plain));
}

self.addEventListener("push", (event) => {
  event.waitUntil((async () => {
    let record = null;
    try { record = await readKey(); } catch { /* no key */ }
    const words = TEXT[record?.lang === "de" ? "de" : "en"];
    let [title, body] = words.fallback;
    let tag = "gg";
    try {
      const m = await openSealed(record, event.data.json().e);
      const make = words[m.kind];
      if (m.type === "notify" && make) { [title, body] = make(m.child || "", m.detail); tag = `${m.kind}|${m.child}`; }
    } catch { /* could not open it: show the plain fallback, never anything unverified */ }
    await self.registration.showNotification(title, { body, tag, icon: "icon-180.png", badge: "icon-180.png", data: { url: "./" } });
  })());
});

self.addEventListener("notificationclick", (event) => {
  event.notification.close();
  event.waitUntil((async () => {
    const open = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
    const app = open.find((c) => c.url.includes("/app/"));
    if (app) return app.focus();
    return self.clients.openWindow("./");
  })());
});
