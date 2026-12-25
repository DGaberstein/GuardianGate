import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { LIVE, notifyKey } from "../src/liveText.js";

// Every alert kind the PC can raise (service/Alerts.cs AlertKinds) has a toast text, a switch label and a push text,
// in English and German.
const alerts = fs.readFileSync(new URL("../../service/Alerts.cs", import.meta.url), "utf8");
const block = /class AlertKinds\s*\{([\s\S]*?)\n\}/.exec(alerts)[1];
const kinds = [...block.matchAll(/const string \w+ = "([^"]+)"/g)].map((m) => m[1]);

const sw = fs.readFileSync(new URL("../public/sw.js", import.meta.url), "utf8");
const swText = new Function(/const askMinutes[\s\S]*?\nconst TEXT = \{[\s\S]*?\n\};/.exec(sw)[0] + "\nreturn TEXT;")();

test("the alert kinds are found", () => {
  assert.ok(kinds.includes("ask"));
  assert.ok(kinds.length >= 6);
});

for (const lang of ["en", "de"]) {
  test(`every alert kind has app texts in ${lang}`, () => {
    for (const k of kinds) {
      assert.ok(LIVE[lang]["ntf_" + k], `ntf_${k} missing in ${lang}`);
      assert.ok(LIVE[lang]["ntfk_" + k], `ntfk_${k} missing in ${lang}`);
    }
  });

  test(`every alert kind has a push text in ${lang}`, () => {
    for (const k of kinds) {
      assert.equal(typeof swText[lang][k], "function", `sw.js ${lang} ${k} missing`);
      const [title, body] = swText[lang][k]("Kai", "30|homework|maths");
      assert.ok(title.includes("Kai") && body.length > 0);
    }
  });
}

test("a problem alert about an administrator child has its own texts", () => {
  assert.equal(notifyKey("problem", "admin"), "ntf_problem_admin");
  assert.equal(notifyKey("problem", "settings"), "ntf_problem");
  assert.equal(notifyKey("time-up", "admin"), "ntf_time-up");
  assert.equal(notifyKey("problem", "clock"), "ntf_problem_clock");
  for (const lang of ["en", "de"]) assert.notEqual(swText[lang].problem("", "clock")[1], swText[lang].problem("", "")[1]);
  for (const lang of ["en", "de"]) {
    assert.ok(LIVE[lang].ntf_problem_admin.includes("{child}"));
    assert.ok(swText[lang].problem("Kai", "admin")[0].includes("Kai"));
    assert.notEqual(swText[lang].problem("Kai", "admin")[1], swText[lang].problem("Kai", "")[1]);
  }
  const alerts = fs.readFileSync(new URL("../../service/Alerts.cs", import.meta.url), "utf8");
  assert.match(alerts, /AdminChild = "admin"/);
});

test("the other-browser alert names the browser", () => {
  assert.ok(kinds.includes("other-browser"));
  assert.equal(swText.en["other-browser"]("Kai", "Firefox")[0], "Kai used Firefox");
  assert.ok(LIVE.de["ntf_other-browser"].includes("{detail}"));
  const live = fs.readFileSync(new URL("../src/Live.jsx", import.meta.url), "utf8");
  assert.match(live, /ALERT_KINDS = \[[^\]]*"other-browser"/); // a switch in Notifications
});

test("the ask push names the minutes", () => {
  assert.equal(swText.en.ask("Kai", "30|homework|")[0], "Kai asks for 30 more minutes");
  assert.equal(swText.de.ask("Kai", "")[0], "Kai bittet um mehr Zeit");
});
