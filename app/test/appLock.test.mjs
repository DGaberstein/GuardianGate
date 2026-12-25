import { test } from "node:test";
import assert from "node:assert/strict";
import { setLock, clearLock, lockIsSet, tryUnlock, needsParentPin, validCode, MAX_TRIES, WAIT_MS } from "../src/appLock.js";

function memoryStore() {
  const m = new Map();
  return { getItem: (k) => (m.has(k) ? m.get(k) : null), setItem: (k, v) => m.set(k, String(v)), removeItem: (k) => m.delete(k), map: m };
}

test("the code is kept only as a salted hash", async () => {
  const store = memoryStore();
  assert.equal(lockIsSet(store), false);
  await setLock("2468", store);
  assert.equal(lockIsSet(store), true);
  const saved = [...store.map.values()].join(" ");
  assert.ok(!saved.includes("2468"));
  assert.match(JSON.parse(store.getItem("gg.lock")).hash, /^[0-9a-f]{64}$/);
});

test("the right code opens, a wrong one does not", async () => {
  const store = memoryStore();
  await setLock("2468", store);
  assert.equal((await tryUnlock("1357", store, 1000)).ok, false);
  assert.equal((await tryUnlock("2468", store, 1000)).ok, true);
});

test("five wrong tries mean one minute of waiting, even for the right code", async () => {
  const store = memoryStore();
  await setLock("2468", store);
  const t0 = 1_000_000;
  for (let i = 0; i < MAX_TRIES - 1; i++) assert.equal((await tryUnlock("0000", store, t0)).waitMs, 0);
  assert.equal((await tryUnlock("0000", store, t0)).waitMs, WAIT_MS);
  const during = await tryUnlock("2468", store, t0 + 30000);
  assert.equal(during.ok, false);
  assert.equal(during.waitMs, WAIT_MS - 30000);
  assert.equal((await tryUnlock("2468", store, t0 + WAIT_MS + 1)).ok, true);
});

test("removing the lock opens the app without a code", async () => {
  const store = memoryStore();
  await setLock("2468", store);
  clearLock(store);
  assert.equal(lockIsSet(store), false);
  assert.equal((await tryUnlock("", store)).ok, true);
});

test("codes are 4 to 12 digits", async () => {
  assert.ok(validCode("1234") && validCode("123456789012"));
  assert.ok(!validCode("123") && !validCode("12a4") && !validCode(""));
  await assert.rejects(() => setLock("12", memoryStore()));
});

test("the same commands as on the PC need the parent PIN", () => {
  for (const m of [{ type: "unlink" }, { type: "link" }, { type: "set-options" }, { type: "set-dns", level: "off" }]) assert.ok(needsParentPin(m), m.type);
  for (const m of [{ type: "set-dns", level: "family" }, { type: "extra-time" }, { type: "update-child" }, { type: "get-state" }]) assert.ok(!needsParentPin(m), m.type);
  const cs = new URL("../../service/CommandHandler.cs", import.meta.url);
  return import("node:fs").then((fs) => {
    const src = fs.readFileSync(cs, "utf8");
    assert.match(src, /type is "unlink" or "link" or "set-options" \|\| \(type == "set-dns" && msg\["level"\]\?\.GetValue<string>\(\) == DnsFilter\.Off\)/);
  });
});
