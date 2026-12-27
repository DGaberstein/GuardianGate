// The parent app's link to the family PC, through the GuardianGate relay.
// Two secrets live on this phone only (localStorage):
//  - the relay key, which lets the relay connect this phone; sent inside the WebSocket protocol list,
//    because a browser cannot set headers on a WebSocket;
//  - the message key, from the pairing QR code, which the relay never sees. Every message is
//    end-to-end encrypted with it (AES-GCM), so the relay passes on what it cannot read.

// The relay answers on both addresses (same families). The app talks to the one it was opened from;
// opened anywhere else (the website, a local test), it uses the own address.
import { commandIds } from "./commands.js";
import { accept } from "./pcMessages.js";

const DEFAULT_RELAY = "https://api.guardiangate.gaberstein.dev";
const RELAY_HOSTS = ["api.guardiangate.gaberstein.dev", "guardiangate-relay.dgaberstein.workers.dev"];
const KEY = "gg.pairing";
const REPLY_TIMEOUT_MS = 12000;
// Through the relay the PC sends the state by itself when it changed. The home Wi-Fi link only answers, so there
// the app asks for the state this often.
export const HOME_ASK_MS = 20000;

// Running as the installed phone app (Capacitor) rather than a web page.
export const isInstalledApp = () => !!globalThis.Capacitor?.isNativePlatform?.();

// The web app is served by the relay itself; the installed app and development (vite on localhost) use the deployed relay.
export function relayUrl() {
  if (import.meta.env?.VITE_RELAY_URL) return import.meta.env.VITE_RELAY_URL;
  if (isInstalledApp()) return DEFAULT_RELAY;
  return RELAY_HOSTS.includes(location.hostname) ? location.origin : DEFAULT_RELAY;
}

export function loadPairing() {
  try {
    const p = JSON.parse(localStorage.getItem(KEY));
    return p && p.family && p.phoneToken && p.key ? p : null; // pairings from before encryption must pair again
  } catch {
    return null;
  }
}

function tryOpen(url, ms) {
  return new Promise((resolve) => {
    let ws;
    try { ws = new WebSocket(url); } catch { resolve(null); return; }
    const timer = setTimeout(() => { ws.close(); resolve(null); }, ms);
    ws.onopen = () => { clearTimeout(timer); resolve(ws); };
    ws.onerror = () => { clearTimeout(timer); resolve(null); };
  });
}

export function forgetPairing() {
  localStorage.removeItem(KEY);
}

// The QR code on the PC opens ".../app/#pair=K7QF3MZP.<key>". Also accepts the link pasted, or "code.key".
export function parsePairLink(text) {
  const m = String(text ?? "").trim().match(/(?:#pair=)?([A-Za-z0-9-]{8,9})\.([A-Za-z0-9_-]{43})$/);
  return m ? { code: m[1].replace("-", "").toUpperCase(), key: m[2] } : null;
}

const b64 = (bytes) => btoa(String.fromCharCode(...new Uint8Array(bytes)));
const unb64 = (text) => Uint8Array.from(atob(text), (c) => c.charCodeAt(0));
const unb64url = (text) => unb64(text.replace(/-/g, "+").replace(/_/g, "/") + "=".repeat((4 - (text.length % 4)) % 4));
const aad = (family, direction) => new TextEncoder().encode(`gg1|${family}|${direction}`);

export async function importKey(keyB64url) {
  return crypto.subtle.importKey("raw", unb64url(keyB64url), "AES-GCM", false, ["encrypt", "decrypt"]);
}

// base64(nonce 12 | ciphertext | tag 16), the same layout as the PC (PhoneCrypto.cs).
export async function seal(key, family, direction, text) {
  const iv = crypto.getRandomValues(new Uint8Array(12));
  const ct = await crypto.subtle.encrypt({ name: "AES-GCM", iv, additionalData: aad(family, direction) }, key, new TextEncoder().encode(text));
  const out = new Uint8Array(12 + ct.byteLength);
  out.set(iv); out.set(new Uint8Array(ct), 12);
  return b64(out);
}

export async function open(key, family, direction, sealed) {
  try {
    const bytes = unb64(sealed);
    const plain = await crypto.subtle.decrypt({ name: "AES-GCM", iv: bytes.slice(0, 12), additionalData: aad(family, direction) }, key, bytes.slice(12));
    return new TextDecoder().decode(plain);
  } catch {
    return null;
  }
}

// ---------- notifications ----------
// The service worker (public/sw.js) cannot read localStorage, so the message key is also kept in IndexedDB.

function keyStore(mode, use) {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open("gg", 1);
    req.onupgradeneeded = () => req.result.createObjectStore("keys");
    req.onerror = () => reject(req.error);
    req.onsuccess = () => {
      const tx = req.result.transaction("keys", mode);
      const r = use(tx.objectStore("keys"));
      tx.oncomplete = () => resolve(r?.result);
      tx.onerror = () => reject(tx.error);
    };
  });
}

export const notificationsSupported = () =>
  "serviceWorker" in navigator && "PushManager" in window && "Notification" in window;

export async function notificationsOn() {
  if (!notificationsSupported() || Notification.permission !== "granted") return false;
  const reg = await navigator.serviceWorker.getRegistration("./");
  return !!(await reg?.pushManager.getSubscription());
}

// Must be called from a tap (browsers only ask for permission then). Throws "denied" or "unavailable".
export async function enableNotifications(pairing, lang) {
  if (!notificationsSupported()) throw new Error("unavailable");
  const reg = await navigator.serviceWorker.register("./sw.js", { scope: "./" });
  if ((await Notification.requestPermission()) !== "granted") throw new Error("denied");
  const vapid = await fetch(pairing.relay + "/vapid");
  if (!vapid.ok) throw new Error("unavailable");
  const { publicKey } = await vapid.json();
  await navigator.serviceWorker.ready;
  const sub = await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: unb64url(publicKey) });
  await keyStore("readwrite", (s) => s.put({ family: pairing.family, key: pairing.key, lang }, "current"));
  const res = await fetch(`${pairing.relay}/family/${pairing.family}/subscribe`, {
    method: "POST",
    headers: { "content-type": "application/json", authorization: "Bearer " + pairing.phoneToken },
    body: JSON.stringify({ subscription: sub.toJSON() }),
  });
  if (!res.ok) throw new Error("unavailable");
}

export async function disableNotifications(pairing) {
  try {
    const reg = await navigator.serviceWorker?.getRegistration("./");
    await (await reg?.pushManager.getSubscription())?.unsubscribe();
  } catch { /* nothing to undo */ }
  try { await keyStore("readwrite", (s) => s.delete("current")); } catch { /* no store */ }
  if (pairing) {
    await fetch(`${pairing.relay}/family/${pairing.family}/subscribe`, {
      method: "POST",
      headers: { "content-type": "application/json", authorization: "Bearer " + pairing.phoneToken },
      body: JSON.stringify({ subscription: null }),
    }).catch(() => {});
  }
}

// Returns the saved pairing, or throws an Error with a message for the parent.
export async function pair(code, phoneName, messageKey) {
  const relay = relayUrl();
  let res;
  try {
    res = await fetch(relay + "/pair", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ pairCode: code, name: phoneName }),
    });
  } catch {
    throw new Error("network");
  }
  const body = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(res.status === 404 || res.status === 403 || res.status === 410 ? "code" : res.status === 429 ? "tries" : "other");
  const pairing = { relay, family: body.family, phoneToken: body.phoneToken, phoneId: body.phoneId, name: phoneName, key: messageKey };
  localStorage.setItem(KEY, JSON.stringify(pairing));
  return pairing;
}

// Status: "connecting" | "online" (PC reachable) | "pc-offline" | "offline" (no relay) | "removed" (unpaired on the PC)
export class Connection {
  constructor(pairing, { onStatus, onState, onNotify }) {
    this.pairing = pairing;
    this.onStatus = onStatus;
    this.onState = onState;
    this.onNotify = onNotify;
    this.pending = new Map();
    // Request numbers start anywhere, so two page loads do not reuse the same ones.
    this.nextId = 1 + Math.floor(Math.random() * 1e9);
    this.seen = new Map(); // ids of PC messages already used
    this.ids = commandIds(); // one id per parent action, kept for a retry
    this.delay = 1000;
    this.closed = false;
    this.pcOnline = false;
    this.lastSeen = null;
    this.stateAt = null; // when the PC last sent the numbers, changed or not
    this.lastState = null; // the numbers the page has, as text
    this.key = importKey(pairing.key);
    this.open();
  }

  // The installed app first tries the PC directly on the home Wi-Fi (addresses the PC sent, encrypted, earlier).
  // A browser page cannot do that, so the web app always uses the relay.
  async open() {
    if (this.closed) return;
    this.onStatus("connecting", this.lastSeen);
    if (isInstalledApp()) {
      this.opening = true;
      try {
        for (const url of this.pairing.lan ?? []) {
          const ws = await tryOpen(url, 2500);
          if (ws) { this.attach(ws, "home"); return; }
        }
      } finally { this.opening = false; }
    }
    const url = this.pairing.relay.replace(/^http/, "ws") + `/family/${this.pairing.family}/phone`;
    this.attach(new WebSocket(url, ["gg.v1", "auth." + this.pairing.phoneToken]), "relay");
  }

  attach(ws, via) {
    this.ws = ws;
    this.via = via;
    this.stopAsking();
    if (via === "home") this.asking = setInterval(() => { this.request({ type: "get-state" }).catch(() => {}); }, HOME_ASK_MS);
    if (ws.readyState === WebSocket.OPEN) this.delay = 1000;
    ws.onopen = () => { this.delay = 1000; };
    ws.onmessage = (e) => { this.receive(e.data).catch(() => {}); };
    ws.onclose = (e) => {
      this.stopAsking();
      this.failAll("offline");
      if (this.closed) return;
      if (e.code === 4001 || e.code === 4002) { this.closed = true; this.onStatus("removed"); return; }
      this.onStatus("offline", this.lastSeen);
      this.reopen = setTimeout(() => this.open(), this.delay);
      this.delay = Math.min(this.delay * 2, 30000);
    };
  }

  async receive(text) {
    let msg;
    try { msg = JSON.parse(text); } catch { return; }
    if (typeof msg.e === "string") {
      // From the PC: only what opens with our key is believed.
      const plain = await open(await this.key, this.pairing.family, "to-phone", msg.e);
      if (plain == null) return;
      try { msg = JSON.parse(plain); } catch { return; }
      if (msg.type === "relay") return; // the PC never sends these; only the relay does, in the clear
      // A repeat or an old message is not believed. The clock answer gets through: this phone's clock is the problem.
      if (!(msg.type === "error" && msg.error === "clock") && !accept(msg, this.seen)) return;
    } else if (msg.type !== "relay") {
      return; // not encrypted and not from the relay: ignore
    }
    if (msg.type === "relay") {
      this.pcOnline = !!msg.pcOnline;
      this.lastSeen = msg.pcLastSeen ?? this.lastSeen;
      this.onStatus(this.pcOnline ? (this.via === "home" ? "home" : "online") : "pc-offline", this.lastSeen);
      if (!this.pcOnline) this.failAll("pc-offline");
      else this.request({ type: "get-state" }).catch(() => {});
      return;
    }
    if (msg.type === "notify") {
      this.onNotify?.(msg);
      // What the alert is about (a request for more time, the time being up) is on the page at once.
      this.request({ type: "get-state" }).catch(() => {});
      return;
    }
    if (msg.type === "state") {
      // Remember where the PC can be reached at home, for the next connection.
      if (Array.isArray(msg.lan) && JSON.stringify(msg.lan) !== JSON.stringify(this.pairing.lan ?? [])) {
        this.pairing = { ...this.pairing, lan: msg.lan.filter((u) => /^ws:\/\/(10|172\.(1[6-9]|2\d|3[01])|192\.168)\./.test(u)) };
        localStorage.setItem(KEY, JSON.stringify(this.pairing));
      }
      this.pcOnline = true;
      this.lastSeen = this.stateAt = Date.now();
      this.onStatus(this.via === "home" ? "home" : "online", this.lastSeen);
      // The page hears of the numbers only when something in them changed. What differs in every message
      // (its time, its one-off id, the question it answers) is no change.
      const { ts, id, reqId, ...content } = msg;
      const text = JSON.stringify(content);
      if (text !== this.lastState) {
        this.lastState = text;
        this.onState(msg);
      }
    }
    const waiting = msg.reqId != null && this.pending.get(msg.reqId);
    if (!waiting) return;
    this.pending.delete(msg.reqId);
    clearTimeout(waiting.timer);
    this.ids.answered(waiting.cmdId);
    if (msg.type === "error") waiting.reject(Object.assign(new Error(msg.error || "error"), { reply: msg }));
    else waiting.resolve(msg);
  }

  // Sends a command to the PC and waits for its answer.
  request(message) {
    if (!this.ws || this.ws.readyState !== WebSocket.OPEN) return Promise.reject(new Error("offline"));
    if (!this.pcOnline && message.type !== "get-state") return Promise.reject(new Error("pc-offline"));
    const reqId = this.nextId++;
    const ws = this.ws;
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => { this.pending.delete(reqId); reject(new Error("timeout")); }, REPLY_TIMEOUT_MS);
      const cmdId = this.ids.idFor(message);
      this.pending.set(reqId, { resolve, reject, timer, cmdId });
      // A time and a one-off id inside the encryption, so a recorded message cannot be sent again.
      const id = b64(crypto.getRandomValues(new Uint8Array(12)));
      const body = JSON.stringify({ ...message, reqId, ts: Date.now(), id, ...(cmdId ? { cmdId } : {}) });
      this.key.then((k) => seal(k, this.pairing.family, "to-pc", body))
        // The relay adds the sender itself; on the home link the phone says who it is (the key still has to match).
        .then((e) => ws.send(JSON.stringify(this.via === "home" ? { from: this.pairing.phoneId, e } : { e })))
        .catch(() => { clearTimeout(timer); this.pending.delete(reqId); reject(new Error("offline")); });
    });
  }

  // The Retry button: ask the PC again, or open a new connection at once when there is none.
  retry() {
    if (this.closed) return;
    if (this.ws && this.ws.readyState === WebSocket.OPEN) { this.request({ type: "get-state" }).catch(() => {}); return; }
    if (this.opening) return; // still trying the home addresses
    clearTimeout(this.reopen);
    this.delay = 1000;
    const old = this.ws;
    if (old) { old.onclose = null; old.close(); }
    this.stopAsking();
    this.failAll("offline");
    this.open();
  }

  // Ends the asking on the home link (HOME_ASK_MS): the connection closed or is being replaced.
  stopAsking() {
    clearInterval(this.asking);
    this.asking = null;
  }

  failAll(reason) {
    for (const [, p] of this.pending) { clearTimeout(p.timer); p.reject(new Error(reason)); }
    this.pending.clear();
  }

  close() {
    this.closed = true;
    this.stopAsking();
    this.failAll("offline");
    this.ws?.close();
  }
}
