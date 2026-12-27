import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { LIVE, makeLiveT } from "../src/liveText.js";

// The 7-day report names what otherwise only comes as a notification: another browser was used while the website
// rules were on, and the PC's clock was set back.
// Run with: node app/test/reportRows.test.mjs
const live = fs.readFileSync(new URL("../src/Live.jsx", import.meta.url), "utf8");
const report = /function Report\([\s\S]*?\n}\n/.exec(live)[0];
const pc = fs.readFileSync(new URL("../../service/ActivityStore.cs", import.meta.url), "utf8");

test("the report has a row for another browser and one for a clock set back", () => {
  assert.match(report, /e\["other-browser"\] && t\("ev_other_browser", \{ n: t\.fmt\(e\["other-browser"\]\) \}\)/);
  assert.match(report, /e\["clock-back"\] && t\("ev_clock"\)/);
});

test("the rows are named as the PC names the events", () => {
  assert.match(pc, /const string OtherBrowser = "other-browser";/);
  assert.match(pc, /const string ClockBack = "clock-back";/);
  // every event the PC keeps or makes for the report (ActivityEvents) has its row
  const block = /class ActivityEvents\s*\{([\s\S]*?)\n\}/.exec(pc)[1];
  const events = [...block.matchAll(/public const string \w+ = "([^"]+)";/g)].map((m) => m[1]);
  assert.ok(events.length >= 9, "the events were found");
  for (const name of events) assert.ok(report.includes(`e["${name}"]`), `no row for ${name}`);
});

test("the report says when GuardianGate's window on the child's screen was kept from running", () => {
  assert.match(pc, /const string WindowMissing = "window-missing";/);
  assert.match(report, /e\["window-missing"\] && t\("ev_window"\)/);
  assert.equal(makeLiveT("en")("ev_window"), "GuardianGate's window could not run");
  assert.equal(makeLiveT("de")("ev_window"), "GuardianGate-Fenster konnte nicht laufen");
});

test("the rows have their texts in English and German", () => {
  const keys = [...report.matchAll(/t\("(ev_[a-z_]+)"/g)].map((m) => m[1]);
  assert.ok(keys.includes("ev_other_browser") && keys.includes("ev_clock"));
  for (const key of keys) for (const lang of ["en", "de"]) assert.ok(LIVE[lang][key], `${key} missing in ${lang}`);
  assert.equal(makeLiveT("en")("ev_other_browser", { n: makeLiveT("en").fmt(17) }), "17 min in a browser without the website rules");
  assert.equal(makeLiveT("de")("ev_other_browser", { n: makeLiveT("de").fmt(17) }), "17 Min. in einem Browser ohne die Webseiten-Regeln");
  assert.equal(makeLiveT("en")("ev_clock"), "PC clock set back");
  assert.equal(makeLiveT("de")("ev_clock"), "PC-Uhr zurückgestellt");
});
