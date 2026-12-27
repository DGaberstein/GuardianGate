import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { LIVE, notifyKey, makeLiveT } from "../src/liveText.js";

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

// The details of a problem alert (service/Alerts.cs ProblemDetails). "settings" is the one the general text is about;
// every other one has its own toast text and its own push text, or the phone would say that the settings cannot be read.
test("every detail of a problem alert has its own texts in English and German", () => {
  const block = /class ProblemDetails\s*\{([\s\S]*?)\n\}/.exec(alerts)[1];
  const details = [...block.matchAll(/const string \w+ = "([^"]+)"/g)].map((m) => m[1]);
  for (const d of ["settings", "admin", "clock", "window", "folder"]) assert.ok(details.includes(d), d);
  for (const d of details.filter((d) => d !== "settings")) {
    assert.equal(notifyKey("problem", d), "ntf_problem_" + d);
    for (const lang of ["en", "de"]) {
      assert.ok(LIVE[lang]["ntf_problem_" + d], `ntf_problem_${d} missing in ${lang}`);
      assert.notEqual(LIVE[lang]["ntf_problem_" + d], LIVE[lang].ntf_problem);
      const [title, body] = swText[lang].problem("Kai", d);
      assert.notEqual(body, swText[lang].problem("Kai", "")[1], `sw.js ${lang} problem ${d} has the general text`);
      for (const other of details.filter((o) => o !== d && o !== "settings"))
        assert.notEqual(title, swText[lang].problem("Kai", other)[0], `sw.js ${lang}: ${d} and ${other} have one title`);
    }
  }
});

test("a problem alert about GuardianGate's window on the child's screen names the child and says what still holds", () => {
  assert.match(alerts, /Window = "window"/);
  for (const lang of ["en", "de"]) {
    assert.ok(LIVE[lang].ntf_problem_window.includes("{child}"), lang);
    const [title, body] = swText[lang].problem("Kai", "window");
    assert.ok(title.includes("Kai") && title.includes("GuardianGate"), lang);
    assert.ok(body.length > 40, lang);
    assert.ok(swText[lang].problem("", "window")[0].length > 20, lang); // a whole title also when the name is not known
    assert.doesNotMatch(swText[lang].problem("", "window")[0], /undefined|\s's\b|von $/, lang);
  }
  // the time still counts and the PC still signs out: said in both languages
  assert.match(LIVE.en.ntf_problem_window, /time still counts/);
  assert.match(LIVE.de.ntf_problem_window, /Zeit zählt weiter/);
  assert.match(swText.en.problem("Kai", "window")[1], /time still counts/);
  assert.match(swText.de.problem("Kai", "window")[1], /Zeit zählt weiter/);
});

test("a sign-in with the parent PIN is told as a PIN, not as an account", () => {
  const pin = /const string Who = "([^"]+)"/.exec(fs.readFileSync(new URL("../../service/ParentPin.cs", import.meta.url), "utf8"))[1];
  assert.equal(notifyKey("parent-used", pin), "ntf_parent-used_pin");
  assert.equal(notifyKey("parent-used", "Mum"), "ntf_parent-used");
  for (const lang of ["en", "de"]) {
    assert.ok(LIVE[lang]["ntf_parent-used_pin"].includes("{child}"));
    assert.doesNotMatch(LIVE[lang]["ntf_parent-used_pin"], /\{detail\}/);
    const [title, body] = swText[lang]["parent-used"]("Kai", pin);
    assert.ok(title.includes("Kai") && title.includes("PIN"));
    assert.doesNotMatch(body, /(as|als) PIN/);
    assert.notEqual(body, swText[lang]["parent-used"]("Kai", "Mum")[1]);
  }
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

test("every text of the PC pages is in the translation file in English and German", () => {
  const pc = fs.readFileSync(new URL("../src/PcPages.jsx", import.meta.url), "utf8");
  assert.doesNotMatch(pc, /\bL\(/, "no inline en/de pairs");
  const keys = [...pc.matchAll(/\bt\("([^"]+)"\s*[,)]/g)].map((m) => m[1]);
  assert.ok(keys.length > 40);
  for (const k of keys) for (const lang of ["en", "de"]) assert.notEqual(makeLiveT(lang)(k), k, `${k} missing in ${lang}`);
  for (const k of keys.filter((k) => k.startsWith("pc_"))) assert.ok(LIVE.de[k], `${k} has no German text`);
  for (const k of Object.keys(LIVE.en)) assert.ok(k in LIVE.de, `${k} has no German text`);
});

test("the Phones page explains relay, encryption and the port in plain words", () => {
  for (const lang of ["en", "de"]) {
    assert.ok(LIVE[lang].pc_words_relay?.length > 20, lang);
    assert.match(LIVE[lang].pc_words_relay, /relay/i);
    assert.match(LIVE[lang].pc_words_relay, /{port}/);
  }
});

test("the menu buttons keep a name and a tooltip when the window is narrow", () => {
  const live = fs.readFileSync(new URL("../src/Live.jsx", import.meta.url), "utf8");
  const nav = /<nav className="ph-tabs"[\s\S]*?<\/nav>/.exec(live)[0];
  assert.match(nav, /aria-label=\{t\("nav_label"\)\}/);
  assert.match(nav, /aria-label=\{t\("tab_" \+ id\)/);
  assert.match(nav, /title=\{t\("tab_" \+ id\)\}/);
  assert.match(nav, /<span>\{t\("tab_" \+ id\)\}<\/span>/);
  for (const lang of ["en", "de"]) assert.ok(LIVE[lang].nav_label);
  // The name of a tab is never removed from the page (display: none takes it from screen readers too): in the
  // narrow window it is only clipped from sight. The menu's rules are in the app's layout and in the look.
  const css = ["../src/style.css", "../../design/gg.css"].map((p) => fs.readFileSync(new URL(p, import.meta.url), "utf8")).join("\n").replace(/\/\*[\s\S]*?\*\//g, "");
  assert.doesNotMatch(css, /\.nav button span\{display:none\}/);
  const tabRules = [...css.matchAll(/([^{}]*\.ph-tabs[^{}]*)\{([^{}]*)\}/g)];
  assert.ok(tabRules.length > 8, "the menu's rules were found");
  for (const [, selector, body] of tabRules) assert.doesNotMatch(body, /display:\s*none/, selector.trim());
  assert.match(css, /body\.pc \.ph-tabs > button > span \{[^}]*clip-path: inset\(50%\)/);
  for (const id of ["today", "rules", "web", "report", "family", "phones", "protection"])
    assert.notEqual(makeLiveT("de")("tab_" + id), "tab_" + id, id);
});

// A German time ends with a full stop of its own ("3 Std."), an English one does not ("3 h"). The line under
// "More time today" ends with a time, so only the English text closes it with a full stop.
test("the line about the day's extra time ends with one full stop in both languages", () => {
  const en = makeLiveT("en"), de = makeLiveT("de");
  assert.equal(en("extra_today", { n: en.fmt(0), cap: en.fmt(180) }), "Extra time today: 0 min of at most 3 h.");
  assert.equal(de("extra_today", { n: de.fmt(0), cap: de.fmt(180) }), "Extrazeit heute: 0 Min. von höchstens 3 Std.");
  assert.equal(de("extra_today", { n: de.fmt(45), cap: de.fmt(90) }), "Extrazeit heute: 45 Min. von höchstens 1 Std. 30 Min.");
});
