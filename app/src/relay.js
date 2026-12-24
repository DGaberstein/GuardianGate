// The parent app's link to the family PC, through the GuardianGate relay.
// Pairing gives this phone its own key; it is kept on this phone only (localStorage) and sent to the relay
// inside the WebSocket protocol list, because a browser cannot set headers on a WebSocket.

const DEFAULT_RELAY = "https://guardiangate-relay.dgaberstein.workers.dev";
const KEY = "gg.pairing";
const REPLY_TIMEOUT_MS = 12000;

// The app is served by the relay itself; during development (vite on localhost) it talks to the deployed relay.
export function relayUrl() {
  if (import.meta.env?.VITE_RELAY_URL) return import.meta.env.VITE_RELAY_URL;
  return ["localhost", "127.0.0.1"].includes(location.hostname) ? DEFAULT_RELAY : location.origin;
}

export function loadPairing() {
  try {
    const p = JSON.parse(localStorage.getItem(KEY));
    return p && p.family && p.phoneToken ? p : null;
  } catch {
    return null;
  }
}

export function forgetPairing() {
  localStorage.removeItem(KEY);
}

// Returns the saved pairing, or throws an Error with a message for the parent.
export async function pair(code, phoneName) {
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
  const pairing = { relay, family: body.family, phoneToken: body.phoneToken, phoneId: body.phoneId, name: phoneName };
  localStorage.setItem(KEY, JSON.stringify(pairing));
  return pairing;
}

// Status: "connecting" | "online" (PC reachable) | "pc-offline" | "offline" (no relay) | "removed" (unpaired on the PC)
export class Connection {
  constructor(pairing, { onStatus, onState }) {
    this.pairing = pairing;
    this.onStatus = onStatus;
    this.onState = onState;
    this.pending = new Map();
    this.nextId = 1;
    this.delay = 1000;
    this.closed = false;
    this.pcOnline = false;
    this.lastSeen = null;
    this.open();
  }

  open() {
    if (this.closed) return;
    this.onStatus("connecting", this.lastSeen);
    const url = this.pairing.relay.replace(/^http/, "ws") + `/family/${this.pairing.family}/phone`;
    const ws = new WebSocket(url, ["gg.v1", "auth." + this.pairing.phoneToken]);
    this.ws = ws;
    ws.onopen = () => { this.delay = 1000; };
    ws.onmessage = (e) => this.receive(e.data);
    ws.onclose = (e) => {
      this.failAll("offline");
      if (this.closed) return;
      if (e.code === 4001 || e.code === 4002) { this.closed = true; this.onStatus("removed"); return; }
      this.onStatus("offline", this.lastSeen);
      setTimeout(() => this.open(), this.delay);
      this.delay = Math.min(this.delay * 2, 30000);
    };
  }

  receive(text) {
    let msg;
    try { msg = JSON.parse(text); } catch { return; }
    if (msg.type === "relay") {
      this.pcOnline = !!msg.pcOnline;
      this.lastSeen = msg.pcLastSeen ?? this.lastSeen;
      this.onStatus(this.pcOnline ? "online" : "pc-offline", this.lastSeen);
      if (!this.pcOnline) this.failAll("pc-offline");
      else this.request({ type: "get-state" }).catch(() => {});
      return;
    }
    if (msg.type === "state") {
      this.pcOnline = true;
      this.lastSeen = Date.now();
      this.onStatus("online", this.lastSeen);
      this.onState(msg);
    }
    const waiting = msg.reqId != null && this.pending.get(msg.reqId);
    if (!waiting) return;
    this.pending.delete(msg.reqId);
    clearTimeout(waiting.timer);
    if (msg.type === "error") waiting.reject(new Error(msg.error || "error"));
    else waiting.resolve(msg);
  }

  // Sends a command to the PC and waits for its answer.
  request(message) {
    if (!this.ws || this.ws.readyState !== WebSocket.OPEN) return Promise.reject(new Error("offline"));
    if (!this.pcOnline && message.type !== "get-state") return Promise.reject(new Error("pc-offline"));
    const reqId = this.nextId++;
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => { this.pending.delete(reqId); reject(new Error("timeout")); }, REPLY_TIMEOUT_MS);
      this.pending.set(reqId, { resolve, reject, timer });
      this.ws.send(JSON.stringify({ ...message, reqId }));
    });
  }

  failAll(reason) {
    for (const [, p] of this.pending) { clearTimeout(p.timer); p.reject(new Error(reason)); }
    this.pending.clear();
  }

  close() {
    this.closed = true;
    this.failAll("offline");
    this.ws?.close();
  }
}
