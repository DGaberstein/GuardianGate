import { test } from "node:test";
import assert from "node:assert/strict";
import { commandIds } from "../src/commands.js";

const counter = () => { let n = 0; return () => "c" + ++n; };
const extra = { type: "extra-time", childId: "kai", minutes: 30 };

test("Try again after no answer sends the same command id", () => {
  const ids = commandIds(counter());
  const first = ids.idFor({ ...extra, reqId: 1, ts: 1, id: "a" }, 1000);
  const again = ids.idFor({ ...extra, reqId: 2, ts: 2, id: "b" }, 14000);
  assert.equal(first, "c1");
  assert.equal(again, "c1");
});

test("after the PC answered, the next tap is a new action", () => {
  const ids = commandIds(counter());
  const first = ids.idFor(extra, 1000);
  ids.answered(first);
  assert.equal(ids.idFor(extra, 2000), "c2");
});

test("a different action gets a new id", () => {
  const ids = commandIds(counter());
  assert.equal(ids.idFor(extra, 1000), "c1");
  assert.equal(ids.idFor({ ...extra, minutes: 60 }, 1100), "c2");
  assert.equal(ids.idFor({ minutes: 60, childId: "kai", type: "extra-time" }, 1200), "c2"); // key order does not matter
});

test("an old unanswered action is not reused after 10 minutes", () => {
  const ids = commandIds(counter());
  ids.idFor(extra, 0);
  assert.equal(ids.idFor(extra, 11 * 60 * 1000), "c2");
});

test("commands that only read have no id", () => {
  const ids = commandIds(counter());
  for (const type of ["get-state", "get-report", "list-accounts", "get-alerts", "set-alerts"]) assert.equal(ids.idFor({ type }), null);
});

test("ids are random hex by default", () => {
  const ids = commandIds();
  const a = ids.idFor(extra);
  ids.answered(a);
  const b = ids.idFor(extra);
  assert.match(a, /^[0-9a-f]{24}$/);
  assert.notEqual(a, b);
});
