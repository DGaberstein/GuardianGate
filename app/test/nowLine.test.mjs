import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { nowText } from "../src/nowLine.js";
import { LIVE, makeLiveT } from "../src/liveText.js";
import { needsParentPin } from "../src/appLock.js";

// The "now" line on the Today page: signed in or not, at the PC or away, and the name of the app in front.
// Run with: node app/test/nowLine.test.mjs
const en = makeLiveT("en");
const de = makeLiveT("de");

test("the line says where the child is right now", () => {
  assert.equal(nowText({ signedIn: false, atPc: false, app: null }, en), "Not signed in");
  assert.equal(nowText({ signedIn: true, atPc: false, app: null }, en), "Signed in, but away or behind the lock screen");
  assert.equal(nowText({ signedIn: true, atPc: true, app: null }, en), "At the PC now");
  assert.equal(nowText({ signedIn: true, atPc: true, app: "Minecraft" }, en), "At the PC now · Minecraft");
});

test("the same in German", () => {
  assert.equal(nowText({ signedIn: false, atPc: false, app: null }, de), "Nicht angemeldet");
  assert.equal(nowText({ signedIn: true, atPc: false, app: null }, de), "Angemeldet, aber nicht am PC oder hinter dem Sperrbildschirm");
  assert.equal(nowText({ signedIn: true, atPc: true, app: null }, de), "Gerade am PC");
  assert.equal(nowText({ signedIn: true, atPc: true, app: "Minecraft" }, de), "Gerade am PC · Minecraft");
});

test("no line when the PC says nothing: an older PC, or one that does not know right now", () => {
  assert.equal(nowText(null, en), null);
  assert.equal(nowText(undefined, en), null);
});

test("an app is named only while the child is at the PC", () => {
  // whatever a PC sends: away means away
  assert.equal(nowText({ signedIn: true, atPc: false, app: "Minecraft" }, en), "Signed in, but away or behind the lock screen");
  assert.equal(nowText({ signedIn: false, atPc: true, app: "Minecraft" }, en), "Not signed in");
});

test("the Today page shows the line under the child's name when the PC sends it", () => {
  const live = fs.readFileSync(new URL("../src/Live.jsx", import.meta.url), "utf8");
  const today = /function Today\([\s\S]*?\n}\n/.exec(live)[0];
  // only while the numbers are from this moment: with the PC off, nobody knows what happens now
  assert.match(today, /const rightNow = fresh \? nowText\(kid\.now, t\) : null;/);
  assert.match(live, /<Today t=\{t\} lang=\{lang\} kid=\{kid\} pc=\{pc\} fresh=\{!stale\} send=\{send\} say=\{say\} \/>/);
  assert.match(live, /const stale = isStale\(status\.kind\);/);
  // after the title (the settings window names the child there) and before the time panel
  const title = today.indexOf("<Title pc text={kid.name} />");
  const line = today.indexOf('{rightNow && <p className="fine">{rightNow}</p>}');
  assert.ok(title > 0 && line > title && line < today.indexOf("<Hero "));
});

test("the choice to name the app is on the Family page of the phone and on the Protection page of the PC", () => {
  const live = fs.readFileSync(new URL("../src/Live.jsx", import.meta.url), "utf8");
  const family = /function Family\([\s\S]*?\n}\n/.exec(live)[0];
  // only for a PC that sends the option
  assert.match(family, /state\?\.showAppNow != null && \(/);
  assert.match(family, /<Switch label=\{t\("now_show"\)\} on=\{state\.showAppNow\} onChange=\{\(v\) => send\(\{ type: "set-options", showAppNow: v \}, t\("t_saved"\)\)\} \/>/);
  const pc = fs.readFileSync(new URL("../src/PcPages.jsx", import.meta.url), "utf8");
  assert.match(pc, /info\.showAppNow != null && \(/);
  assert.match(pc, /call\("phone", \{ type: "set-options", showAppNow: v \}\)/);
});

test("from a phone the choice goes with the parent PIN, on and off", () => {
  assert.equal(needsParentPin({ type: "set-options", showAppNow: false }), true);
  assert.equal(needsParentPin({ type: "set-options", showAppNow: true }), true);
});

test("every text of the now line is there in English and German", () => {
  for (const key of ["now_out", "now_away", "now_here", "now_app", "now_show", "now_show_hint", "pc_what_you_see", "pc_now_show_hint"]) {
    for (const lang of ["en", "de"]) assert.ok(LIVE[lang][key], `${key} missing in ${lang}`);
  }
  for (const lang of ["en", "de"]) {
    assert.match(LIVE[lang].now_app, /\{app\}/);
    // the hints say that it is the name only, and that the child is told
    assert.match(LIVE[lang].now_show_hint, lang === "en" ? /name only/ : /Nur ihr Name/);
    assert.match(LIVE[lang].pc_now_show_hint, lang === "en" ? /child's window says/ : /Fenster deines Kindes/);
    assert.match(LIVE[lang].now_show_hint, /PIN/);
  }
});
