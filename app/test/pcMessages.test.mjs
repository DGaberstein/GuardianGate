import { test } from "node:test";
import assert from "node:assert/strict";
import { accept, MAX_AGE_MS } from "../src/pcMessages.js";

const now = 1_800_000_000_000;

test("a fresh message is accepted once", () => {
  const seen = new Map();
  const msg = { type: "state", ts: now - 1000, id: "a1" };
  assert.equal(accept(msg, seen, now), true);
  assert.equal(accept({ ...msg }, seen, now + 5000), false);
});

test("a message older than an hour is refused", () => {
  assert.equal(accept({ type: "notify", ts: now - MAX_AGE_MS - 1, id: "b" }, new Map(), now), false);
  assert.equal(accept({ type: "notify", ts: now + MAX_AGE_MS + 1, id: "c" }, new Map(), now), false);
});

test("a message without a time is refused", () => {
  assert.equal(accept({ type: "state", id: "d" }, new Map(), now), false);
});

test("an older PC without ids is checked for age only", () => {
  const seen = new Map();
  assert.equal(accept({ type: "state", ts: now }, seen, now), true);
  assert.equal(accept({ type: "state", ts: now }, seen, now), true);
});

test("old ids are forgotten", () => {
  const seen = new Map([["old", now - 2 * MAX_AGE_MS]]);
  accept({ type: "state", ts: now, id: "new" }, seen, now);
  assert.equal(seen.has("old"), false);
  assert.equal(seen.has("new"), true);
});
