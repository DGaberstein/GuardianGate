import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { demoWeekStart } from "../src/data.js";

// The demo (linked from the pairing screen) and the design page show only what GuardianGate really does.
const read = (p) => fs.readFileSync(new URL(p, import.meta.url), "utf8");
const DAY = 86400000;

test("no screenshots, homework hour or gambling category in the demo texts", () => {
  const i18n = read("../src/i18n.js");
  assert.doesNotMatch(i18n, /screenshot/i);
  assert.doesNotMatch(i18n, /Homework hour|Hausaufgabenstunde/);
  assert.doesNotMatch(i18n, /gambling|Glücksspiel/i);
});

test("the demo screens do not offer them", () => {
  const app = read("../src/App.jsx");
  assert.doesNotMatch(app, /askShot|requestShot|shotNotice|gambling|"homework"/);
  const design = read("../../design/index.html");
  assert.doesNotMatch(design, /screenshot/i);
  assert.doesNotMatch(design, /Homework hour|Gambling/);
  assert.doesNotMatch(read("../../design/app.js"), /screenshot|#shot/i);
});

test("the demo report shows the last 7 days up to today", () => {
  for (const now of [Date.UTC(2027, 0, 15, 12), Date.UTC(2026, 11, 26, 23, 30), Date.now()]) {
    const start = demoWeekStart(now);
    const today = new Date(now);
    const todayUtc = Date.UTC(today.getFullYear(), today.getMonth(), today.getDate());
    assert.equal(start + 6 * DAY, todayUtc);
    assert.ok(now - start <= 7 * DAY);
    assert.equal(new Date(start).getUTCHours(), 0);
  }
  assert.doesNotMatch(read("../src/Report.jsx"), /Date\.UTC\(2026/);
});
