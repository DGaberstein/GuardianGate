import { test } from "node:test";
import assert from "node:assert/strict";
import { changedDays, dayRule } from "../src/weekDiff.js";
import { LIVE } from "../src/liveText.js";

const DAYS = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];
const rule = (limitMinutes, extra = {}) => ({ limitMinutes, bedtimeOn: true, bedtimeStart: "20:30", bedtimeEnd: "07:00", custom: false, ...extra });
const week = () => Object.fromEntries(DAYS.map((d) => [d, rule(120)]));

test("nothing changed, nothing is sent", () => {
  assert.deepEqual(changedDays(week(), week()), {});
});

test("only the changed days are sent, without the custom flag", () => {
  const after = week();
  after.monday = rule(60);
  after.friday = rule(120, { bedtimeStart: "22:00" });
  assert.deepEqual(changedDays(week(), after), {
    monday: { limitMinutes: 60, bedtimeOn: true, bedtimeStart: "20:30", bedtimeEnd: "07:00" },
    friday: { limitMinutes: 120, bedtimeOn: true, bedtimeStart: "22:00", bedtimeEnd: "07:00" },
  });
});

test("a day set back to how it was is not sent", () => {
  const after = week();
  after.wednesday = { ...rule(120), custom: true };
  assert.deepEqual(changedDays(week(), after), {});
  assert.deepEqual(Object.keys(dayRule(rule(5))), ["limitMinutes", "bedtimeOn", "bedtimeStart", "bedtimeEnd"]);
});

test("a day missing before is sent", () => {
  assert.deepEqual(Object.keys(changedDays({}, { sunday: rule(90) })), ["sunday"]);
});

test("the outdated-save text exists in English and German", () => {
  for (const lang of ["en", "de"]) assert.ok(LIVE[lang].err_changed);
});
