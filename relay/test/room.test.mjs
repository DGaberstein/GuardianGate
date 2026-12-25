// Relay logic without wrangler: the Worker and its Durable Objects with a fake Durable Object state.
// Run with: node relay/test/room.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import worker, { FamilyRoom, PairIndex, randomPairCode, isPushEndpoint, CODE_ALPHABET, FAMILY_IDLE_MS } from "../src/index.js";

class FakeStorage {
  constructor() { this.map = new Map(); this.alarm = null; }
  async get(k) { return structuredClone(this.map.get(k)); }
  async put(k, v) { this.map.set(k, structuredClone(v)); }
  async delete(k) { for (const key of [k].flat()) this.map.delete(key); }
  async deleteAll() { this.map.clear(); }
  async list({ prefix = "" } = {}) { return new Map([...this.map].filter(([k]) => k.startsWith(prefix))); }
  async setAlarm(t) { this.alarm = t; }
  async getAlarm() { return this.alarm; }
  async deleteAlarm() { this.alarm = null; }
}

class FakeState {
  constructor() { this.storage = new FakeStorage(); this.sockets = []; }
  getWebSockets(tag) { return this.sockets.filter((s) => !tag || s.tags.includes(tag)); }
  getTags(ws) { return ws.tags; }
}

// Namespaces that hand out one object per name, like env.FAMILY / env.INDEX.
function namespace(make) {
  const objects = new Map();
  return {
    objects,
    idFromName: (name) => name,
    get(id) {
      if (!objects.has(id)) objects.set(id, make());
      const o = objects.get(id);
      return { fetch: (req) => o.fetch(req) };
    },
  };
}

function makeEnv() {
  const env = {};
  env.INDEX = namespace(() => new PairIndex(new FakeState()));
  env.FAMILY = namespace(() => new FamilyRoom(new FakeState(), env));
  return env;
}

const post = (path, body, headers = {}) => new Request("https://relay" + path, {
  method: "POST", headers: { "content-type": "application/json", ...headers }, body: body ? JSON.stringify(body) : undefined,
});

test("pairing codes use only the code alphabet and are evenly spread", () => {
  const counts = new Map([...CODE_ALPHABET].map((c) => [c, 0]));
  const runs = 4000;
  for (let i = 0; i < runs; i++) {
    const code = randomPairCode();
    assert.equal(code.length, 8);
    for (const ch of code) { assert.ok(counts.has(ch), `unexpected ${ch}`); counts.set(ch, counts.get(ch) + 1); }
  }
  const expected = (runs * 8) / CODE_ALPHABET.length;
  for (const [ch, n] of counts) assert.ok(Math.abs(n - expected) < expected * 0.15, `${ch}: ${n} vs ${expected}`);
});

test("rejection sampling: bytes that would favour the first letters are skipped", () => {
  // 248 = 8 * 31: bytes 248..255 must be thrown away, never mapped with %.
  const bytes = [255, 250, 248, 0, 1, 2, 3, 4, 5, 6, 7, 30];
  const fill = (a) => { for (let i = 0; i < a.length; i++) a[i] = bytes.length ? bytes.shift() : 0; return a; };
  assert.equal(randomPairCode(fill), "23456789");
});

test("push only to the known push services", () => {
  assert.ok(isPushEndpoint("https://fcm.googleapis.com/fcm/send/abc"));
  assert.ok(isPushEndpoint("https://updates.push.services.mozilla.com/wpush/v2/abc"));
  assert.ok(isPushEndpoint("https://web.push.apple.com/QGx"));
  assert.ok(isPushEndpoint("https://wns2-db5p.notify.windows.com/w/?token=x"));
  assert.ok(!isPushEndpoint("https://evil.example/push"));
  assert.ok(!isPushEndpoint("https://fcm.googleapis.com.evil.example/x"));
  assert.ok(!isPushEndpoint("https://notify.windows.com.evil.example/x"));
  assert.ok(!isPushEndpoint("http://fcm.googleapis.com/fcm/send/abc"));
  assert.ok(!isPushEndpoint("https://127.0.0.1/x"));
  assert.ok(!isPushEndpoint("not a url"));
});

test("a phone subscription to an unknown push service is refused", async () => {
  const env = makeEnv();
  const created = await (await worker.fetch(post("/family/fam12345/create"), env)).json();
  const joined = await (await worker.fetch(post("/pair", { pairCode: created.pairCode }), env)).json();
  assert.ok(joined.phoneToken);
  const auth = { authorization: `Bearer ${joined.phoneToken}` };
  const keys = { p256dh: "x", auth: "y" };
  const bad = await worker.fetch(post("/family/fam12345/subscribe", { subscription: { endpoint: "https://evil.example/p", keys } }, auth), env);
  assert.equal(bad.status, 400);
  const good = await worker.fetch(post("/family/fam12345/subscribe", { subscription: { endpoint: "https://fcm.googleapis.com/fcm/send/a", keys } }, auth), env);
  assert.equal(good.status, 200);
});

test("ten failed pairing tries from one address get 429, other addresses still work", async () => {
  const env = makeEnv();
  const ip = { "CF-Connecting-IP": "203.0.113.7" };
  for (let i = 0; i < 10; i++) assert.equal((await worker.fetch(post("/pair", { pairCode: "ZZZZZZZZ" }, ip), env)).status, 404);
  assert.equal((await worker.fetch(post("/pair", { pairCode: "ZZZZZZZZ" }, ip), env)).status, 429);
  const created = await (await worker.fetch(post("/family/fam12345/create"), env)).json();
  assert.equal((await worker.fetch(post("/pair", { pairCode: created.pairCode }, ip), env)).status, 429); // even the right code
  assert.equal((await worker.fetch(post("/pair", { pairCode: created.pairCode }, { "CF-Connecting-IP": "198.51.100.2" }), env)).status, 200);
});

test("the try count ends after 10 minutes", async () => {
  const index = new PairIndex(new FakeState());
  const at = 1_000_000;
  const limit = (now) => { index.now = () => now; return index.fetch(post("/limit", { key: "pair:1.2.3.4", max: 10, windowMs: 600000, add: true })); };
  for (let i = 0; i < 10; i++) assert.equal((await limit(at + i)).status, 200);
  assert.equal((await limit(at + 20)).status, 429);
  assert.equal((await limit(at + 600001)).status, 200);
});

test("one address can create 5 families a day", async () => {
  const env = makeEnv();
  const ip = { "CF-Connecting-IP": "203.0.113.9" };
  for (let i = 0; i < 5; i++) assert.equal((await worker.fetch(post(`/family/famtest0${i}/create`, null, ip), env)).status, 200);
  assert.equal((await worker.fetch(post("/family/famtest05/create", null, ip), env)).status, 429);
  assert.equal((await worker.fetch(post("/family/famtest05/create", null, { "CF-Connecting-IP": "203.0.113.10" }), env)).status, 200);
});

test("existing routes and answers stay the same", async () => {
  const env = makeEnv();
  const res = await worker.fetch(post("/family/fam12345/create"), env);
  const c = await res.json();
  assert.ok(c.pcToken && c.pairCode && c.expiresInSeconds === 600);
  assert.equal((await worker.fetch(post("/family/fam12345/create"), env)).status, 409);
  assert.equal((await worker.fetch(post("/family/fam12345/join", { pairCode: "22222222" }), env)).status, 403);
  const joined = await (await worker.fetch(post("/family/fam12345/join", { pairCode: c.pairCode, name: "Mum" }), env)).json();
  assert.ok(joined.phoneToken && joined.phoneId);
  const list = await (await worker.fetch(new Request("https://relay/family/fam12345/phones", { headers: { authorization: `Bearer ${c.pcToken}` } }), env)).json();
  assert.deepEqual(list.phones.map((p) => p.name), ["Mum"]);
  assert.equal((await worker.fetch(new Request("https://relay/"), env)).status, 200);
});

test("an unused family is removed after 30 days, a used one is kept", async () => {
  const env = makeEnv();
  await worker.fetch(post("/family/famunused/create"), env);
  await worker.fetch(post("/family/famused01/create"), env).then((r) => r.json()).then((c) => worker.fetch(post("/family/famused01/join", { pairCode: c.pairCode }), env));
  const unused = env.FAMILY.objects.get("famunused");
  const used = env.FAMILY.objects.get("famused01");
  assert.ok(unused.state.storage.alarm >= Date.now() + FAMILY_IDLE_MS - 5000);

  // Not yet 30 days: kept, alarm set again.
  await unused.alarm();
  assert.ok(await unused.state.storage.get("tokens"));

  const later = Date.now() + FAMILY_IDLE_MS + 1000;
  unused.now = () => later;
  await unused.alarm();
  assert.equal(await unused.state.storage.get("tokens"), undefined);
  used.now = () => later;
  await used.alarm();
  assert.ok(await used.state.storage.get("tokens"));
  assert.ok(used.state.storage.alarm > later);
});

test("a family whose PC is connected is kept even without phones", async () => {
  const env = makeEnv();
  await worker.fetch(post("/family/fampc0001/create"), env);
  const room = env.FAMILY.objects.get("fampc0001");
  room.state.sockets.push({ tags: ["pc"] });
  room.now = () => Date.now() + FAMILY_IDLE_MS + 1000;
  await room.alarm();
  assert.ok(await room.state.storage.get("tokens"));
});
