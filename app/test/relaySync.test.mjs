import { test } from "node:test";
import assert from "node:assert/strict";

// The app stays in step with the PC. After an alert it asks for the state at once. On the home Wi-Fi link, which
// only answers and never sends by itself, it asks every 20 seconds until the connection closes.
// Run with: node app/test/relaySync.test.mjs

// A socket that opens at once and keeps what was sent.
const sockets = [];
class FakeSocket {
  static OPEN = 1;
  constructor(url, protocols) {
    Object.assign(this, { url, protocols, readyState: 0, sent: [] });
    sockets.push(this);
    queueMicrotask(() => { this.readyState = FakeSocket.OPEN; this.onopen?.(); });
  }
  send(text) { this.sent.push(text); }
  close() { this.readyState = 3; }
}

// Repeating timers the test moves by hand; one-off timers stay the real ones.
const repeating = new Map();
let nextTimer = 1;
const stored = new Map();
const set = (name, value) => Object.defineProperty(globalThis, name, { value, configurable: true, writable: true });
set("WebSocket", FakeSocket);
set("localStorage", { getItem: (k) => stored.get(k) ?? null, setItem: (k, v) => stored.set(k, v), removeItem: (k) => stored.delete(k) });
set("setInterval", (run, ms) => { const id = nextTimer++; repeating.set(id, { run, ms }); return id; });
set("clearInterval", (id) => { repeating.delete(id); });

const { Connection, HOME_ASK_MS, importKey, open, seal } = await import("../src/relay.js");

const KEY = Buffer.alloc(32, 7).toString("base64url");
const FAMILY = "fabc";
const pairing = { relay: "https://relay.example", family: FAMILY, phoneToken: "token", phoneId: "p1", key: KEY, name: "Test phone" };
const key = await importKey(KEY);

const until = async (done, what) => {
  for (let i = 0; i < 400; i++) {
    if (done()) return;
    await new Promise((r) => setTimeout(r, 2));
  }
  assert.fail("waited in vain: " + what);
};

// What the app sent as its n-th message, opened as the PC would.
const sent = async (ws, n) => JSON.parse(await open(key, FAMILY, "to-pc", JSON.parse(ws.sent[n]).e));

// A message from the PC, sealed with this phone's key.
let count = 0;
const fromPc = async (msg) => JSON.stringify({ e: await seal(key, FAMILY, "to-phone", JSON.stringify({ ...msg, ts: Date.now(), id: "pc" + ++count })) });

function connect(extra = {}) {
  const seen = { status: [], states: [], alerts: [] };
  const c = new Connection({ ...pairing, ...extra }, {
    onStatus: (kind) => seen.status.push(kind),
    onState: (s) => seen.states.push(s),
    onNotify: (n) => seen.alerts.push(n),
  });
  return { c, seen };
}

test("after an alert from the PC the app asks for the state at once", async () => {
  const { c, seen } = connect();
  await until(() => c.via === "relay", "the relay connection");
  const ws = sockets.at(-1);
  assert.equal(ws.url, "wss://relay.example/family/fabc/phone");
  assert.equal(repeating.size, 0, "through the relay the PC sends the state by itself: the app does not ask on a timer");

  await c.receive(JSON.stringify({ type: "relay", pcOnline: true, pcLastSeen: 1 }));
  await until(() => ws.sent.length === 1, "the first question");
  const first = await sent(ws, 0);
  assert.equal(first.type, "get-state");
  await c.receive(await fromPc({ type: "state", children: [], reqId: first.reqId }));
  assert.equal(seen.states.length, 1);

  await c.receive(await fromPc({ type: "notify", kind: "ask", child: "Kai", detail: "30|homework|" }));
  assert.equal(seen.alerts.length, 1);
  assert.equal(seen.alerts[0].kind, "ask");
  await until(() => ws.sent.length === 2, "the question after the alert");
  const again = await sent(ws, 1);
  assert.equal(again.type, "get-state");
  assert.notEqual(again.reqId, first.reqId);
  // the answer is the state with the request in it
  await c.receive(await fromPc({ type: "state", children: [{ childId: "kai", ask: { status: "pending", minutes: 30 } }], reqId: again.reqId }));
  assert.equal(seen.states.at(-1).children[0].ask.status, "pending");
  c.close();
});

test("the same numbers from the PC again are told to the page once", async () => {
  const { c, seen } = connect();
  await until(() => c.via === "relay", "the relay connection");
  const numbers = { type: "state", children: [{ childId: "kai", today: { leftMinutes: 45 } }] };
  await c.receive(await fromPc(numbers));
  assert.equal(seen.states.length, 1);
  const first = c.stateAt;
  // another message with the same numbers: its time, its id and the question it answers are new, nothing else
  await c.receive(await fromPc({ ...numbers, reqId: 7 }));
  assert.equal(seen.states.length, 1, "nothing changed: the page is not told again");
  assert.equal(seen.status.filter((kind) => kind === "online").length, 2, "the PC was heard both times");
  assert.ok(first > 0 && c.stateAt >= first);
  await c.receive(await fromPc({ type: "state", children: [{ childId: "kai", today: { leftMinutes: 44 } }] }));
  assert.equal(seen.states.length, 2);
  assert.equal(seen.states[1].children[0].today.leftMinutes, 44);
  c.close();
});

test("an alert that does not open with this phone's key asks for nothing", async () => {
  const { c, seen } = connect();
  await until(() => c.via === "relay", "the relay connection");
  const ws = sockets.at(-1);
  const other = await importKey(Buffer.alloc(32, 9).toString("base64url"));
  const forged = JSON.stringify({ e: await seal(other, FAMILY, "to-phone", JSON.stringify({ type: "notify", kind: "ask", ts: Date.now(), id: "x1" })) });
  await c.receive(forged);
  await c.receive(JSON.stringify({ type: "notify", kind: "ask" })); // not encrypted
  await new Promise((r) => setTimeout(r, 20));
  assert.equal(seen.alerts.length, 0);
  assert.equal(ws.sent.length, 0);
  c.close();
});

test("on the home Wi-Fi link the app asks for the state every 20 seconds, until the connection closes", async () => {
  set("Capacitor", { isNativePlatform: () => true }); // the installed app: it tries the PC's home address first
  try {
    assert.equal(HOME_ASK_MS, 20000);
    const { c, seen } = connect({ lan: ["ws://192.168.1.20:47190/gg/"] });
    await until(() => c.via === "home", "the home connection");
    const ws = sockets.at(-1);
    assert.equal(ws.url, "ws://192.168.1.20:47190/gg/");
    assert.deepEqual([...repeating.values()].map((t) => t.ms), [HOME_ASK_MS]);

    await c.receive(JSON.stringify({ type: "relay", pcOnline: true, local: true }));
    assert.equal(seen.status.at(-1), "home");
    await until(() => ws.sent.length === 1, "the first question");

    const [timer] = repeating.values();
    timer.run();
    await until(() => ws.sent.length === 2, "the question 20 seconds later");
    assert.equal((await sent(ws, 1)).type, "get-state");
    assert.equal(JSON.parse(ws.sent[1]).from, "p1"); // on the home link the phone says who it is

    // the connection drops: the asking ends with it
    ws.onclose({ code: 1006 });
    clearTimeout(c.reopen); // no new connection for this test
    assert.equal(repeating.size, 0);
    assert.equal(seen.status.at(-1), "offline");
    c.close();
  } finally {
    delete globalThis.Capacitor;
  }
});

test("closing the app's connection ends the asking on the home link", async () => {
  set("Capacitor", { isNativePlatform: () => true });
  try {
    const { c } = connect({ lan: ["ws://192.168.1.20:47190/gg/"] });
    await until(() => c.via === "home", "the home connection");
    assert.equal(repeating.size, 1);
    c.close();
    assert.equal(repeating.size, 0);
  } finally {
    delete globalThis.Capacitor;
  }
});
