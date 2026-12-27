import { test } from "node:test";
import assert from "node:assert/strict";

// The settings window on the PC does no work when nothing changed: the same answer from the program is not told
// to the page again, a window nobody sees asks nothing and asks at once when it is shown again, and a call that
// was answered leaves no timer behind.
// Run with: node app/test/pcSync.test.mjs

// The program behind the page: keeps what the page sent and answers when the test says so.
const posted = [];
const listeners = [];
const webview = { addEventListener: (type, run) => { if (type === "message") listeners.push(run); }, postMessage: (m) => posted.push(m) };
const answer = (id, result) => { for (const run of listeners) run({ data: { id, result } }); };

// The window: hidden or not, and who wants to hear when that changes.
const page = {
  hidden: false,
  watchers: new Set(),
  addEventListener(type, run) { if (type === "visibilitychange") this.watchers.add(run); },
  removeEventListener(type, run) { if (type === "visibilitychange") this.watchers.delete(run); },
  show(on) { this.hidden = !on; for (const run of [...this.watchers]) run(); },
};

// Timers the test moves by hand.
const repeating = new Map();
const once = new Map();
let nextTimer = 1;
const set = (name, value) => Object.defineProperty(globalThis, name, { value, configurable: true, writable: true });
set("chrome", { webview });
set("document", page);
set("setInterval", (run, ms) => { const id = nextTimer++; repeating.set(id, { run, ms }); return id; });
set("clearInterval", (id) => { repeating.delete(id); });
set("setTimeout", (run, ms) => { const id = nextTimer++; once.set(id, { run, ms }); return id; });
set("clearTimeout", (id) => { once.delete(id); });

const { call, PcConnection, ASK_MS } = await import("../src/pcBridge.js");
const { nextStatus } = await import("../src/staleness.js");

// lets the promises of an answer run
const settle = () => new Promise((done) => setImmediate(done));

const state = (left) => ({ type: "state", machine: "Family PC", children: [{ childId: "kai", name: "Kai", today: { leftMinutes: left } }] });

function connect() {
  const seen = { status: [], states: [] };
  const c = new PcConnection({ onStatus: (kind, lastSeen) => seen.status.push({ kind, lastSeen }), onState: (s) => seen.states.push(s) });
  return { c, seen };
}

test("the same answer twice is told to the page once", async () => {
  posted.length = 0;
  const { c, seen } = connect();
  assert.equal(posted.length, 1, "the window asks at once");
  assert.deepEqual(posted[0].args, { type: "get-state" });
  assert.deepEqual([...repeating.values()].map((t) => t.ms), [ASK_MS]);
  assert.equal(ASK_MS, 4000);

  answer(posted[0].id, state(45));
  await settle();
  assert.equal(seen.states.length, 1);
  const first = c.stateAt;
  assert.ok(first > 0);

  const [timer] = repeating.values();
  timer.run();
  assert.equal(posted.length, 2);
  answer(posted[1].id, state(45)); // the same numbers in a new answer
  await settle();
  assert.equal(seen.states.length, 1, "nothing changed: the page is not told again");
  // the connection still knows that the PC answered, and when
  assert.deepEqual(seen.status.map((s) => s.kind), ["connecting", "online", "online"]);
  assert.ok(c.stateAt >= first);
  assert.equal(c.lastSeen, c.stateAt);
  assert.equal(seen.status.at(-1).lastSeen, c.lastSeen);

  timer.run();
  answer(posted[2].id, state(44)); // a minute was used
  await settle();
  assert.equal(seen.states.length, 2);
  assert.equal(seen.states[1].children[0].today.leftMinutes, 44);
  c.close();
});

test("an answer to a change is told only when it changed something", async () => {
  posted.length = 0;
  const { c, seen } = connect();
  answer(posted[0].id, state(45));
  await settle();
  const asked = c.request({ type: "extra-time", childId: "kai", minutes: 15 });
  answer(posted[1].id, state(60));
  assert.equal((await asked).children[0].today.leftMinutes, 60, "who asked gets the answer in any case");
  assert.equal(seen.states.length, 2);
  const again = c.request({ type: "get-state" });
  answer(posted[2].id, state(60));
  assert.equal((await again).type, "state");
  assert.equal(seen.states.length, 2);
  c.close();
});

test("while the PC is reached, the same status is the one the page already has", () => {
  const online = { kind: "online", lastSeen: 1000 };
  assert.equal(nextStatus(online, "online", 5000), online, "the same object: nothing is drawn again");
  const home = { kind: "home", lastSeen: 1000 };
  assert.equal(nextStatus(home, "home", 5000), home);
  // another status is a new one, with the time the connection gave
  assert.deepEqual(nextStatus(online, "offline", 5000), { kind: "offline", lastSeen: 5000 });
  assert.deepEqual(nextStatus(online, "home", 5000), { kind: "home", lastSeen: 5000 });
  assert.deepEqual(nextStatus({ kind: "connecting", lastSeen: null }, "online", 5000), { kind: "online", lastSeen: 5000 });
  // while the PC is not reached, the time shown can change: always the new one
  const off = { kind: "pc-offline", lastSeen: 1000 };
  assert.notEqual(nextStatus(off, "pc-offline", 5000), off);
  assert.deepEqual(nextStatus(off, "pc-offline", 5000), { kind: "pc-offline", lastSeen: 5000 });
});

test("a window nobody sees asks nothing, and asks at once when it is shown again", async () => {
  posted.length = 0;
  const { c, seen } = connect();
  answer(posted[0].id, state(45));
  await settle();
  assert.equal(repeating.size, 1);

  page.show(false); // minimised
  assert.equal(repeating.size, 0, "no timer runs while the window is hidden");
  assert.equal(posted.length, 1);

  page.show(true);
  assert.equal(posted.length, 2, "shown again: one question at once");
  assert.deepEqual(posted[1].args, { type: "get-state" });
  assert.deepEqual([...repeating.values()].map((t) => t.ms), [ASK_MS]);
  answer(posted[1].id, state(30)); // half an hour later
  await settle();
  assert.equal(seen.states.at(-1).children[0].today.leftMinutes, 30);
  c.close();
});

test("a window that starts hidden asks only once it is shown", () => {
  posted.length = 0;
  page.hidden = true;
  const { c, seen } = connect();
  assert.equal(posted.length, 0);
  assert.equal(repeating.size, 0);
  assert.deepEqual(seen.status.map((s) => s.kind), ["connecting"]);
  page.show(true);
  assert.equal(posted.length, 1);
  assert.equal(repeating.size, 1);
  c.close();
});

test("a closed connection asks no more, shown or not", () => {
  posted.length = 0;
  const { c } = connect();
  assert.equal(page.watchers.size, 1);
  c.close();
  assert.equal(repeating.size, 0);
  assert.equal(page.watchers.size, 0);
  page.show(false);
  page.show(true);
  assert.equal(posted.length, 1);
  assert.equal(repeating.size, 0);
});

test("a call that was answered leaves no timer behind", async () => {
  posted.length = 0;
  once.clear();
  const info = call("pc-info");
  assert.deepEqual([...once.values()].map((t) => t.ms), [30000]);
  answer(posted[0].id, { version: "0.6.0" });
  assert.deepEqual(await info, { version: "0.6.0" });
  assert.equal(once.size, 0, "the 30 second timer is cleared with the answer");
});

test("a call without an answer still ends after 30 seconds", async () => {
  posted.length = 0;
  once.clear();
  const lost = call("pc-info");
  const [timer] = once.values();
  timer.run();
  await assert.rejects(lost, /timeout/);
  // an answer that comes after that is not waited for any more
  answer(posted[0].id, { version: "0.6.0" });
});
