// The app inside the GuardianGate program on the PC (WebView2). Instead of the relay, it talks to the program
// itself through window.chrome.webview: the program checks and does everything (it runs as the administrator),
// this page only shows it. Outside the program (a normal browser) there is no bridge.

const host = () => globalThis.chrome?.webview;
export const inPc = () => !!host();

let nextId = 1;
const waiting = new Map();
if (host()) {
  host().addEventListener("message", (e) => {
    const m = e.data;
    const w = m && waiting.get(m.id);
    if (!w) return;
    waiting.delete(m.id);
    clearTimeout(w.timer); // answered: nothing is left to wait for
    if (m.error) w.reject(new Error(m.error));
    else w.resolve(m.result);
  });
}

// One call to the program: call("pc-info"), call("phone", {type: "get-state"}), ...
export function call(cmd, args = {}) {
  if (!host()) return Promise.reject(new Error("offline"));
  const id = nextId++;
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => { if (waiting.delete(id)) reject(new Error("timeout")); }, 30000);
    waiting.set(id, { resolve, reject, timer });
    host().postMessage({ id, cmd, args });
  });
}

export const ASK_MS = 4000;

// The same shape as the relay Connection, so the app screens work unchanged: request(message) answers like
// the PC would over the relay; state is fetched again every few seconds (the child's time keeps running).
// The page hears of the state only when something in it changed, and a window nobody sees asks nothing.
export class PcConnection {
  constructor({ onStatus, onState }) {
    this.onStatus = onStatus;
    this.onState = onState;
    this.closed = false;
    this.lastSeen = null;
    this.stateAt = null; // when the PC last sent the numbers, changed or not
    this.lastState = null; // the numbers the page has, as text
    onStatus("connecting", null);
    this.ask = () => { if (!this.closed) this.request({ type: "get-state" }).catch(() => {}); };
    // Asks at once and then every few seconds while the window can be seen; minimised or hidden, it stops.
    this.watch = () => {
      clearInterval(this.timer);
      this.timer = null;
      if (this.closed || globalThis.document?.hidden) return;
      this.ask();
      this.timer = setInterval(this.ask, ASK_MS);
    };
    globalThis.document?.addEventListener("visibilitychange", this.watch);
    this.watch();
  }

  // "online" after a good answer to get-state, "offline" after a failed one (GuardianGate does not answer).
  async request(message) {
    let reply;
    try { reply = await call("phone", message); }
    catch (e) {
      if (message.type === "get-state" && !this.closed) this.onStatus("offline", this.lastSeen);
      throw e;
    }
    // the answer goes along, as on the phone: some errors carry numbers the page shows
    if (reply?.type === "error") throw Object.assign(new Error(reply.error || "error"), { reply });
    if (reply?.type === "state") {
      this.lastSeen = this.stateAt = Date.now();
      this.onStatus("online", this.lastSeen);
      const text = JSON.stringify(reply);
      if (text !== this.lastState) {
        this.lastState = text;
        this.onState(reply);
      }
    }
    return reply;
  }

  retry() { this.ask(); }

  close() {
    this.closed = true;
    clearInterval(this.timer);
    globalThis.document?.removeEventListener("visibilitychange", this.watch);
  }
}

export const windowCmd = (what) => call("window", { what }).catch(() => {});
