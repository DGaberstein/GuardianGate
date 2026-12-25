import { test } from "node:test";
import assert from "node:assert/strict";
import { TIMES, timeChoices } from "../src/timeField.js";

test("bedtime choices are 24-hour", () => {
  assert.equal(TIMES.length, 96);
  assert.equal(TIMES[0], "00:00");
  assert.ok(TIMES.includes("20:30"));
  assert.ok(TIMES.every((v) => !/AM|PM/i.test(v)));
});

test("an off-quarter stored value is kept and sorted in", () => {
  const c = timeChoices("20:40");
  assert.ok(c.includes("20:40"));
  assert.equal(c.indexOf("20:40"), c.indexOf("20:30") + 1);
});

test("garbage is not added as a choice", () => {
  assert.equal(timeChoices("8:30 PM"), TIMES);
  assert.equal(timeChoices(undefined), TIMES);
});
