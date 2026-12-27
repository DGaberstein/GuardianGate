import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { demoWeekStart } from "../src/data.js";
import { stripPairHash } from "../src/pairLink.js";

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

// The picture run of the PC program takes a picture of the phone app's pairing screen and of the demo. Inside the
// program the page is the settings window; these two are opened by their address, as the phone layout is.
test("inside the PC program the pairing screen and the demo have an address of their own, for their pictures", () => {
  const main = read("../src/main.jsx").replace(/\r\n/g, "\n");
  assert.match(main, /if \(inPc\(\)\) \{\n    if \(location\.hash === "#phone"\) return <PhonePreview \/>;\n    if \(location\.hash === "#phone-pair"\) return <PairPreview \/>;\n    return demo \? <DemoPreview \/> : <PcApp \/>;\n  \}\n  return demo \? <App \/> : <Live \/>;/);
  // each takes the settings window's layout off the page: the picture shows what a phone or a browser shows
  assert.match(main, /function DemoPreview\(\) \{\n  useEffect\(\(\) => \{ document\.body\.classList\.remove\("pc"\); \}, \[\]\);\n  return <App \/>;\n\}/);
  const live = read("../src/Live.jsx").replace(/\r\n/g, "\n");
  const pair = /export function PairPreview\(\) \{[\s\S]*?\n\}\n/.exec(live)[0];
  assert.match(pair, /document\.body\.classList\.remove\("pc"\)/);
  // it is the pairing screen itself in the phone's frame, with no link to pair with
  assert.match(pair, /<Frame>\s*<Pair t=\{t\} fromLink=\{null\} onPaired=\{\(\) => \{\}\} \/>\s*<\/Frame>/);
  // "#phone-pair" is no pairing link ("#pair=CODE.KEY"): nothing is taken out of the address
  assert.equal(stripPairHash("#phone-pair"), "#phone-pair");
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
