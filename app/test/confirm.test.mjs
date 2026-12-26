import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { confirmModel } from "../src/confirmModel.js";
import { formatMinutes } from "../src/i18n.js";

// The question box of the settings window and the phone app: the safe answer has the focus and Esc, both buttons
// say what they do.
test("the safe answer is the default and Esc gives it", () => {
  const m = confirmModel({ question: "Remove Kai?", yes: "Remove Kai", no: "Keep Kai" });
  assert.equal(m.focus, "no");
  assert.equal(m.escape, false);
  assert.deepEqual(m.buttons.map((b) => b.id), ["no", "yes"]);
  assert.equal(m.buttons.find((b) => b.id === "no").label, "Keep Kai");
  assert.equal(m.buttons.find((b) => b.id === "yes").label, "Remove Kai");
  assert.equal(m.buttons.find((b) => b.id === "yes").danger, true);
  assert.equal(m.buttons.find((b) => b.id === "no").danger, false);
});

test("buttons must be named after the action", () => {
  for (const generic of ["OK", "Yes", "ja", "Cancel", "No", "Abbrechen", " "]) {
    assert.throws(() => confirmModel({ question: "Q?", yes: generic, no: "Keep" }));
    assert.throws(() => confirmModel({ question: "Q?", yes: "Remove", no: generic }));
  }
});

test("a title is optional and never the page address", () => {
  assert.equal(confirmModel({ question: "Q?", yes: "Remove", no: "Keep" }).title, null);
  assert.equal(confirmModel({ title: "Remove the phone", question: "Q?", yes: "Remove", no: "Keep" }).title, "Remove the phone");
});

test("no browser confirm() is left in the app", () => {
  const dir = new URL("../src/", import.meta.url);
  for (const f of fs.readdirSync(dir).filter((n) => /\.(jsx?|mjs)$/.test(n))) {
    const src = fs.readFileSync(new URL(f, dir), "utf8");
    assert.doesNotMatch(src, /(?<![\w.])(window\.)?confirm\(/, f);
  }
});

test("durations read like the older window: 1 h 35 min", () => {
  assert.equal(formatMinutes(95, "en"), "1 h 35 min");
  assert.equal(formatMinutes(120, "en"), "2 h");
  assert.equal(formatMinutes(25, "en"), "25 min");
  assert.equal(formatMinutes(0, "en"), "0 min");
  assert.equal(formatMinutes(95, "de"), "1 Std. 35 Min.");
  assert.equal(formatMinutes(60, "de"), "1 Std.");
});
