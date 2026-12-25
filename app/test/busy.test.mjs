import { test } from "node:test";
import assert from "node:assert/strict";
import { once } from "../src/busy.js";

const later = () => {
  let done, fail;
  const p = new Promise((res, rej) => { done = res; fail = rej; });
  return { p, done, fail };
};

test("a second call while the first is on its way is ignored", async () => {
  const gate = later();
  let calls = 0;
  const run = once(() => { calls++; return gate.p; });
  const first = run();
  assert.equal(run.pending, true);
  assert.equal(await run(), null);
  assert.equal(calls, 1);
  gate.done("ok");
  assert.equal(await first, "ok");
  assert.equal(run.pending, false);
});

test("a new call is allowed after the first one settled", async () => {
  let calls = 0;
  const run = once(async (n) => { calls++; return n * 2; });
  assert.equal(await run(2), 4);
  assert.equal(await run(3), 6);
  assert.equal(calls, 2);
});

test("a new call is allowed after a rejection", async () => {
  let calls = 0;
  const run = once(async () => { calls++; throw new Error("pc-offline"); });
  await assert.rejects(run(), /pc-offline/);
  assert.equal(run.pending, false);
  await assert.rejects(run(), /pc-offline/);
  assert.equal(calls, 2);
});
