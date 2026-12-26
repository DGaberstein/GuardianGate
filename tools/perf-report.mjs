// Turns two files of the measuring run (GuardianGate.exe --preview-perf <out.json>) into before/after tables.
//   node tools/perf-report.mjs <before.json> <after.json>
// Prints Markdown: one table per section, one row per number, with the median (smallest to largest) of each
// file and the change of the median. The same file twice gives the tables of one run.
import { readFileSync } from "node:fs";
import { pathToFileURL } from "node:url";

export const SECTIONS = ["process", "windows", "screens", "idle", "serviceTick", "sizes", "resize", "machine"];

// A number taken several times: { median, min, max, n }.
const isStat = (v) => v !== null && typeof v === "object" && typeof v.median === "number" && "min" in v && "max" in v;

// Every number and fact of a section by its path: "notice / shownMs".
function flatten(node, path = [], out = new Map()) {
  for (const [key, value] of Object.entries(node ?? {})) {
    if (value !== null && typeof value === "object" && !Array.isArray(value) && !isStat(value)) flatten(value, [...path, key], out);
    else out.set([...path, key].join(" / "), value);
  }
  return out;
}

// 1234, 56.7, 0.42; no zeros after the point
function round(n) {
  const text = Math.abs(n) >= 100 ? n.toFixed(0) : Math.abs(n) >= 10 ? n.toFixed(1) : n.toFixed(2);
  return text.includes(".") ? text.replace(/\.?0+$/, "") || "0" : text;
}

function show(v) {
  if (v === undefined || v === null) return "-";
  if (isStat(v)) return v.n > 1 && v.min !== v.max ? `${round(v.median)} (${round(v.min)} to ${round(v.max)})` : round(v.median);
  return typeof v === "number" ? round(v) : String(v);
}

const number = (v) => (isStat(v) ? v.median : typeof v === "number" ? v : null);

// How the median moved: "-38 %", "+12 %", "same"; for texts "same" or "changed"; empty when one side is missing.
export function change(before, after) {
  if (before === undefined || before === null || after === undefined || after === null) return "";
  const b = number(before), a = number(after);
  if (b === null || a === null) return String(before) === String(after) ? "same" : "changed";
  if (a === b) return "same";
  if (b === 0) return `${a > 0 ? "+" : ""}${round(a)}`;
  const percent = ((a - b) / Math.abs(b)) * 100;
  return `${percent > 0 ? "+" : ""}${percent.toFixed(0)} %`;
}

export function table(before, after) {
  const parts = [];
  for (const section of SECTIONS) {
    const b = flatten(before?.[section]), a = flatten(after?.[section]);
    const names = [...new Set([...b.keys(), ...a.keys()])];
    parts.push(`### ${section}`, "");
    if (names.length === 0) { parts.push("Nothing measured.", ""); continue; }
    parts.push("| Measured | Before | After | Change |", "|---|---|---|---|");
    for (const name of names) parts.push(`| ${name} | ${show(b.get(name))} | ${show(a.get(name))} | ${change(b.get(name), a.get(name))} |`);
    parts.push("");
  }
  return parts.join("\n");
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [beforeFile, afterFile] = process.argv.slice(2);
  if (!beforeFile || !afterFile) {
    console.error("usage: node tools/perf-report.mjs <before.json> <after.json>");
    process.exit(2);
  }
  const read = (file) => JSON.parse(readFileSync(file, "utf8").replace(/^\uFEFF/, ""));
  console.log(table(read(beforeFile), read(afterFile)));
}
