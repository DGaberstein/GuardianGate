import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { lessLine, takenMinutes, takenText, keptText } from "../src/lessTime.js";
import { LIVE, makeLiveT } from "../src/liveText.js";
import { needsParentPin } from "../src/appLock.js";

// "Less time today": the Today page says what the PC really took, and why when it took nothing.
// Run with: node app/test/lessTime.test.mjs
const en = makeLiveT("en");
const de = makeLiveT("de");
const kai = (limit, more = {}) => ({ childId: "kai", name: "Kai", limitMinutes: 120, today: { limitWithExtraMinutes: limit }, wrapUpMinutes: 5, lessTodayMinutes: 0, ...more });

test("the line under the buttons says how much less than planned today is", () => {
  assert.equal(lessLine(kai(90, { lessTodayMinutes: 30 }), en), "Today 30 min less than planned.");
  assert.equal(lessLine(kai(90, { lessTodayMinutes: 30 }), de), "Heute 30 Min. weniger als geplant.");
  assert.equal(lessLine(kai(30, { lessTodayMinutes: 90 }), en), "Today 1 h 30 min less than planned.");
});

test("no line while nothing was taken away, and none for an older PC", () => {
  assert.equal(lessLine(kai(120), en), null);
  assert.equal(lessLine({ childId: "kai", name: "Kai" }, en), null);
  assert.equal(lessLine(undefined, en), null);
});

test("the toast says what was really taken", () => {
  assert.equal(takenMinutes(kai(120), kai(90)), 30);
  assert.equal(takenText(30, kai(120), kai(90), en), "−30 min for Kai today.");
  assert.equal(takenText(30, kai(120), kai(90), de), "−30 Min. für Kai heute.");
});

test("when the PC took less than asked, the toast says how much and what the child keeps", () => {
  // asked for 30, but Kai had used so much that only 12 could go: he keeps 5 minutes to finish up
  assert.equal(takenText(30, kai(120), kai(108), en), "−12 min for Kai. More cannot be taken: Kai keeps 5 min to finish up.");
  assert.equal(takenText(30, kai(120), kai(108, { wrapUpMinutes: 1 }), de), "−12 Min. für Kai. Mehr geht nicht: Kai behält 1 Min. zum Fertigwerden.");
  // the parent chose that nothing is kept: the time is used up now
  assert.equal(takenText(30, kai(120), kai(108, { wrapUpMinutes: 0 }), en), "−12 min for Kai: that was all the time left for today.");
});

test("time taken back from extra time counts like any other", () => {
  // 2 h plan with +30 extra: the limit was 150 and is 135 now
  assert.equal(takenMinutes(kai(150, { extraTodayMinutes: 30 }), kai(135, { extraTodayMinutes: 15 })), 15);
  // never a negative number when the limit went up meanwhile
  assert.equal(takenMinutes(kai(120), kai(150)), 0);
});

test("when the PC took nothing it says why", () => {
  assert.equal(keptText("less-floor", { keepMinutes: 5, leftMinutes: 4 }, "Kai", en),
    "Nothing was taken away: Kai has 4 min left and keeps 5 min to finish up. To stop the PC at once, use Lock now.");
  assert.equal(keptText("less-floor", { keepMinutes: 5, leftMinutes: 0 }, "Kai", en), "Nothing was taken away: Kai has no time left today.");
  assert.equal(keptText("less-floor", { keepMinutes: 0, leftMinutes: 0 }, "Kai", de), "Nichts abgezogen: Kai hat heute keine Zeit mehr.");
  assert.equal(keptText("less-floor", undefined, "Kai", en), "Nothing was taken away: Kai has no time left today.");
  assert.match(keptText("no-limit", {}, "Kai", en), /today has no limit for Kai/);
  assert.match(keptText("no-limit", {}, "Kai", de), /Heute gibt es für Kai kein Limit/);
});

test("any other answer of the PC is not about less time", () => {
  for (const error of ["extra-cap", "pc-offline", "wrong-pin", "timeout", undefined]) assert.equal(keptText(error, {}, "Kai", en), null);
});

test("every text of less time is there in English and German", () => {
  for (const key of ["less", "t_less", "t_less_part", "t_less_all", "less_today", "err_less_floor", "err_less_none", "err_no_limit_less",
    "wrap_up", "wrap_up_hint", "wrap_5", "wrap_1", "wrap_0"]) {
    for (const lang of ["en", "de"]) assert.ok(LIVE[lang][key], `${key} missing in ${lang}`);
  }
  // the texts name the child and never a number that is not filled in
  for (const lang of ["en", "de"]) {
    for (const key of ["t_less", "t_less_part", "t_less_all", "err_less_floor", "err_less_none", "err_no_limit_less", "wrap_up"]) assert.match(LIVE[lang][key], /\{name\}/, key);
    assert.doesNotMatch(takenText(30, kai(120), kai(108), makeLiveT(lang)), /[{}]/);
    assert.doesNotMatch(keptText("less-floor", { keepMinutes: 5, leftMinutes: 4 }, "Kai", makeLiveT(lang)), /[{}]/);
  }
});

test("the pages show less time only when the PC can do it, and the settings window gets the PC's answer too", () => {
  const live = fs.readFileSync(new URL("../src/Live.jsx", import.meta.url), "utf8");
  const today = /function Today\([\s\S]*?\n}\n/.exec(live)[0];
  // the row of buttons and the choice under Rules are there when the PC sends wrapUpMinutes (an older PC does not)
  assert.match(today, /kid\.wrapUpMinutes != null && \(\s*<div>\s*<h2 className="lbl">\{t\("less"\)\}<\/h2>\s*<div className="adds" role="group" aria-label=\{t\("less"\)\}>/);
  assert.match(today, /\[15, 30, 60\]\.map\(\(n\) => \(\s*<button key=\{n\} className="btn" disabled=\{busy\} onClick=\{\(\) => takeAway\(n\)\}>/);
  assert.match(today, /send\(\{ type: "extra-time", childId: kid\.childId, minutes: -n \}\)/);
  const rules = /function Rules\([\s\S]*?\n}\n/.exec(live)[0];
  assert.match(rules, /kid\.wrapUpMinutes != null && \(/);
  assert.match(rules, /options=\{\[\[5, t\("wrap_5"\)\], \[1, t\("wrap_1"\)\], \[0, t\("wrap_0"\)\]\]\}/);
  assert.match(rules, /send\(\{ type: "update-child", childId: kid\.childId, wrapUpMinutes: v \}/);
  // more time and less time stand one under the other on a phone and beside each other where the page is wide,
  // so the settings window shows the whole Today page without scrolling
  assert.match(today, /<div className="today-times">/);
  const css = fs.readFileSync(new URL("../src/style.css", import.meta.url), "utf8");
  assert.match(css, /\.today-times, \.today-times > div \{ display: grid; grid-template-columns: minmax\(0, 1fr\); gap: 12px; align-content: start; \}/);
  assert.match(css, /@container page \(min-width: 740px\) \{\s*\.today-times \{ grid-template-columns: repeat\(2, minmax\(0, 360px\)\); column-gap: 24px; \}/);
  // in the settings window the PC's answer with its numbers reaches the page, as on the phone
  const pc = fs.readFileSync(new URL("../src/pcBridge.js", import.meta.url), "utf8");
  assert.match(pc, /throw Object\.assign\(new Error\(reply\.error \|\| "error"\), \{ reply \}\)/);
});

test("taking time away asks for no parent PIN: it takes no protection away", () => {
  assert.equal(needsParentPin({ type: "extra-time", childId: "kai", minutes: -30 }), false);
  assert.equal(needsParentPin({ type: "update-child", childId: "kai", wrapUpMinutes: 0 }), false);
});
