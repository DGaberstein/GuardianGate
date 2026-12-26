// The before/after tables of the measuring run.
// Run with: node tools/test/perf-report.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import { table, change, SECTIONS } from "../perf-report.mjs";

const stat = (median, min = median, max = median, n = 5) => ({ median, min, max, n });

const before = {
  process: { helpMs: stat(200, 180, 260) },
  windows: { notice: { shownMs: stat(100, 90, 120) }, statusForm: { shownMs: stat(40) } },
  screens: { pc: { rules: { tabMs: stat(30, 25, 41), loopingAnimations: stat(2) } } },
  idle: { seconds: 20, notice: { cpuMsPerMinute: stat(900, 850, 1000) } },
  serviceTick: { meanMs: stat(0.4, 0.35, 0.52), passes: 200 },
  sizes: { phone: { "320x568": { today: { overflowPx: 12, pastRightEdge: 3, minFontPx: 11, smallButtons: 4, layoutMs: 2.5 } } } },
  resize: { web: { stepMs: stat(34, 30, 60, 100) } },
  machine: { cpu: "Sample CPU", cores: 8, commit: "aaaaaaa", build: "Debug" },
};
const after = {
  process: { helpMs: stat(200, 170, 240) },
  windows: { notice: { shownMs: stat(50, 45, 60) }, newWindow: { shownMs: stat(10) } },
  screens: { pc: { rules: { tabMs: stat(33, 25, 41), loopingAnimations: stat(0) } } },
  idle: { seconds: 20, notice: { cpuMsPerMinute: stat(90, 80, 120) } },
  serviceTick: { meanMs: stat(0.4, 0.3, 0.5), passes: 200 },
  sizes: { phone: { "320x568": { today: { overflowPx: 0, pastRightEdge: 0, minFontPx: 12, smallButtons: 0, layoutMs: 2.5 } } } },
  resize: { web: { stepMs: stat(17, 16, 30, 100) } },
  machine: { cpu: "Sample CPU", cores: 8, commit: "bbbbbbb", build: "Debug" },
};

test("the change of a number is its median's, in percent", () => {
  assert.equal(change(stat(100), stat(50)), "-50 %");
  assert.equal(change(stat(30), stat(33)), "+10 %");
  assert.equal(change(stat(7), stat(7, 1, 20)), "same");
  assert.equal(change(12, 0), "-100 %");
  assert.equal(change(0, 3), "+3");
  assert.equal(change(0, 0), "same");
  assert.equal(change("Debug", "Debug"), "same");
  assert.equal(change("aaaaaaa", "bbbbbbb"), "changed");
  assert.equal(change(undefined, stat(1)), "");
  assert.equal(change(stat(1), undefined), "");
});

test("every section has its table, in the order of the file", () => {
  const text = table(before, after);
  const headings = [...text.matchAll(/^### (.+)$/gm)].map((m) => m[1]);
  assert.deepEqual(headings, SECTIONS);
  assert.equal(text.match(/^\| Measured \| Before \| After \| Change \|$/gm).length, SECTIONS.length);
});

test("a row shows the median with the smallest and largest, and the change", () => {
  const rows = table(before, after).split("\n");
  assert.ok(rows.includes("| notice / shownMs | 100 (90 to 120) | 50 (45 to 60) | -50 % |"));
  assert.ok(rows.includes("| helpMs | 200 (180 to 260) | 200 (170 to 240) | same |"));
  assert.ok(rows.includes("| pc / rules / tabMs | 30 (25 to 41) | 33 (25 to 41) | +10 % |"));
  assert.ok(rows.includes("| pc / rules / loopingAnimations | 2 | 0 | -100 % |"));
  assert.ok(rows.includes("| notice / cpuMsPerMinute | 900 (850 to 1000) | 90 (80 to 120) | -90 % |"));
  assert.ok(rows.includes("| meanMs | 0.4 (0.35 to 0.52) | 0.4 (0.3 to 0.5) | same |"));
  assert.ok(rows.includes("| phone / 320x568 / today / overflowPx | 12 | 0 | -100 % |"));
  assert.ok(rows.includes("| phone / 320x568 / today / layoutMs | 2.5 | 2.5 | same |"));
  assert.ok(rows.includes("| web / stepMs | 34 (30 to 60) | 17 (16 to 30) | -50 % |"));
});

test("a number only one file has still gets its row", () => {
  const rows = table(before, after).split("\n");
  assert.ok(rows.includes("| statusForm / shownMs | 40 | - |  |"));
  assert.ok(rows.includes("| newWindow / shownMs | - | 10 |  |"));
});

test("facts about the PC are shown as they are", () => {
  const rows = table(before, after).split("\n");
  assert.ok(rows.includes("| cpu | Sample CPU | Sample CPU | same |"));
  assert.ok(rows.includes("| commit | aaaaaaa | bbbbbbb | changed |"));
  assert.ok(rows.includes("| cores | 8 | 8 | same |"));
});

test("the same file twice gives the tables of one run, and a missing section says so", () => {
  const once = table(before, before);
  assert.ok(once.split("\n").includes("| notice / shownMs | 100 (90 to 120) | 100 (90 to 120) | same |"));
  const partial = table({ process: before.process }, { process: before.process });
  assert.match(partial, /### windows\n\nNothing measured\./);
});
