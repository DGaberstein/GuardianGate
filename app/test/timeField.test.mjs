import { test } from "node:test";
import assert from "node:assert/strict";
import { TIMES, timeChoices, MINUTES, minuteChoices, equalBedtime } from "../src/timeField.js";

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

test("a stored time a day between the steps is a choice of its own", () => {
  assert.ok(minuteChoices(100).includes(100));
  assert.ok(minuteChoices(5).includes(5));
  assert.equal(minuteChoices(120), MINUTES);
  assert.equal(minuteChoices(-3), MINUTES);
  const c = minuteChoices(100);
  assert.deepEqual(c, [...c].sort((a, b) => a - b));
});

test("a bedtime that starts when it ends is refused", () => {
  assert.equal(equalBedtime({ bedtimeOn: true, bedtimeStart: "21:00", bedtimeEnd: "21:00" }), true);
  assert.equal(equalBedtime({ bedtimeOn: false, bedtimeStart: "21:00", bedtimeEnd: "21:00" }), false);
  assert.equal(equalBedtime({ bedtimeOn: true, bedtimeStart: "21:00", bedtimeEnd: "07:00" }), false);
});
