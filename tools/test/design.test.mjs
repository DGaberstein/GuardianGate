// The one look, design/gg.css: it has the website's values, it keeps what it changed on purpose, and the files
// made from it (service/DesignTokens.cs, relay/src/design.js) are up to date.
// Run with: node tools/test/design.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { parse, tokens, relayCss, run, RELAY_PAGE, OUTPUTS, SOURCE } from "../design-sync.mjs";

const root = new URL("../../", import.meta.url);
const read = (path) => fs.readFileSync(new URL(path, root), "utf8").replace(/\r\n/g, "\n");
const copies = fs.readdirSync(new URL("design/website/", root));
const newest = (start, end) => copies.filter((f) => f.startsWith(start) && f.endsWith(end)).sort().at(-1);

const gg = read(SOURCE);
const site = read(`design/website/${newest("site-", ".css")}`);
const rules = parse(gg);
const flat = (list) => list.flatMap((r) => (r.rules ? flat(r.rules) : [r]));
const all = flat(rules);
const body = (selector) => all.find((r) => r.selector === selector)?.body ?? "";
const media = (query) => rules.find((r) => r.at === `@media (${query})`);

// The tokens of the website's look, and the ones only the product has.
const LOOK = ["bg", "surface", "raised", "raised-hi", "deep", "line", "line2", "line3", "ink", "text", "soft", "accent", "accent-hi",
  "good", "warm", "bad", "body", "mono", "ease", "grid", "r", "r-lg"];
const PRODUCT = { edge: "#76767c", "edge-hi": "#a0a0a6", screen: "#020203", speed: ".15s", sweep: ".28s", "sweep-steps": "9" };

test("the dated copies are the website's files, byte for byte", () => {
  const rows = [...read("design/website/README.md").matchAll(
    /^\| `((site|dots|sphere-model|sphere)-(\d{4}-\d{2}-\d{2})\.(?:css|js))` \| https:\/\/guardiangate\.gaberstein\.dev\/assets\/(site\.css|dots\.js|sphere-model\.js|sphere\.js) \| (\d{4}-\d{2}-\d{2}) \| (\d+) \|$/gm)];
  assert.deepEqual(rows.map((r) => r[1]).sort(), [newest("dots-", ".js"), newest("site-", ".css"), newest("sphere-2", ".js"), newest("sphere-model-", ".js")].sort(), "the table names the newest copy of each file");
  for (const [, file, name, dateInName, source, date, bytes] of rows) {
    assert.ok(source.startsWith(`${name}.`), `${file} is a copy of ${source}`);
    const data = fs.readFileSync(new URL(`design/website/${file}`, root));
    assert.equal(data.length, Number(bytes), `${file} has the size of its fetch`);
    assert.equal(dateInName, date, `${file} is named after the day of its fetch`);
    assert.ok(!data.includes(13), `${file} has line feeds only`);
    assert.notDeepEqual([...data.subarray(0, 3)], [0xef, 0xbb, 0xbf], `${file} has no byte-order mark`);
  }
});

test("every token the look shares with the website has the website's value", () => {
  const ours = tokens(gg), theirs = tokens(site);
  const shared = [...ours.keys()].filter((name) => theirs.has(name));
  for (const name of LOOK) assert.ok(shared.includes(name), `--${name} is in both`);
  for (const name of shared) assert.equal(ours.get(name), theirs.get(name), `--${name}`);
  // the look's :root is the website's, token for token: a token the website adds is carried here too
  for (const name of theirs.keys()) assert.ok(ours.has(name), `--${name} of the website is in ${SOURCE}`);
});

test("the product's own tokens are exactly the listed ones", () => {
  const ours = tokens(gg), theirs = tokens(site);
  assert.deepEqual(Object.fromEntries([...ours].filter(([name]) => !theirs.has(name))), PRODUCT);
});

test("the files made from the stylesheet are up to date", () => {
  for (const { path, make } of OUTPUTS) assert.equal(read(path), make(gg), `${path}: run node tools/design-sync.mjs`);
  const said = [];
  assert.equal(run(["--check"], { log: (m) => said.push(m), error: (m) => said.push(m) }), 0, said.join("\n"));
});

test("the check names each file that would change, exits with 1 and writes nothing", () => {
  const files = new Map([[SOURCE, gg], ...OUTPUTS.map(({ path, make }) => [path, make(gg)])]);
  const written = [], said = [];
  const io = { read: (path) => files.get(path) ?? null, write: (path, text) => { written.push(path); files.set(path, text); } };
  const say = { log: (m) => said.push(m), error: (m) => said.push(m) };
  assert.equal(run(["--check"], say, io), 0);

  files.set(SOURCE, gg.replace("--accent: #a076ff", "--accent: #a076fe"));
  assert.equal(run(["--check"], say, io), 1);
  assert.deepEqual(written, []);
  for (const { path } of OUTPUTS) assert.ok(said.some((m) => m.startsWith(path)), `${path} is named`);

  assert.equal(run([], say, io), 0);
  assert.deepEqual(written, OUTPUTS.map((o) => o.path));
  assert.match(files.get("service/DesignTokens.cs"), /Accent = Color\.FromArgb\(160, 118, 254\);/);
  assert.equal(run(["--check"], say, io), 0);

  // line ends that Git changed are no change
  files.set("relay/src/design.js", files.get("relay/src/design.js").replace(/\n/g, "\r\n"));
  assert.equal(run(["--check"], say, io), 0);
  // a file that is missing would change
  files.delete("relay/src/design.js");
  assert.equal(run(["--check"], say, io), 1);
  // a token the native windows cannot use stops the run, and so does an unknown option
  files.set(SOURCE, gg.replace("--grid: 22px", "--grid: 1.5rem"));
  assert.equal(run(["--check"], say, io), 2);
  assert.match(said.at(-1), /--grid is not a whole number of px/);
  assert.equal(run(["--force"], say, io), 2);
});

test("the numbers for the native windows are read as the stylesheet writes them", () => {
  const cs = OUTPUTS.find((o) => o.path === "service/DesignTokens.cs").make(gg);
  for (const line of [
    "Bg = Color.FromArgb(6, 6, 7);", "Edge = Color.FromArgb(118, 118, 124);", "Screen = Color.FromArgb(2, 2, 3);",
    "LineAlpha = 26;", "Line2Alpha = 51;", "Line3Alpha = 97;", "Grid = 22;", "Radius = 8;", "RadiusLarge = 12;",
    "SpeedMs = 150;", "SweepMs = 280;", "SweepSteps = 9;",
    'BodyFonts = { "Atkinson Hyperlegible Next", "Segoe UI" };', 'MonoFonts = { "Atkinson Hyperlegible Mono", "Cascadia Mono", "Consolas" };',
  ]) assert.ok(cs.includes(line), line);
});

test("the relay gets the token block and only rules made of what its start page has", () => {
  const lines = relayCss(gg);
  assert.match(lines[0], /^:root \{ color-scheme: dark; --bg: #060607;/);
  for (const [name, value] of tokens(gg)) assert.ok(lines[0].includes(`--${name}: ${value};`), `--${name}`);
  const sent = flat(parse(lines.join("\n")));
  for (const r of sent.filter((x) => x.selector)) {
    const classes = (r.selector.replace(/:not\([^)]*\)/g, "").match(/\.[\w-]+/g) ?? []).map((c) => c.slice(1));
    for (const c of classes) assert.ok(RELAY_PAGE.classes.includes(c), `${r.selector} names .${c}`);
    assert.doesNotMatch(r.selector.replace(/:not\([^)]*\)/g, ""), /\[/, r.selector);
  }
  for (const c of RELAY_PAGE.classes) assert.ok(sent.some((r) => r.selector?.includes(`.${c}`)), `.${c} has a rule`);
  assert.deepEqual(sent.filter((r) => r.at).map((r) => r.at), ["@keyframes wipe"]);
  const text = lines.join("\n");
  for (const kept of [".btn-main {", ".state {", ".st-ok .led {", ".ruled > * {", "@media (prefers-reduced-motion: reduce)", "@media (forced-colors: active)"]) assert.ok(text.includes(kept), kept);
  for (const left of [".switch", ".ph-tabs", ".field", ".btn-danger", "html.press", "button"]) assert.ok(!text.includes(left), left);
});

test("the Doto headings are the website's rules, without its switch to capitals", () => {
  const theirs = flat(parse(site));
  const bodies = (list, selector) => list.filter((r) => r.selector === selector).map((r) => r.body);
  const top = (list) => list.filter((r) => r.selector);
  for (const selector of [".dh-font", ".dh-xl.dh-font"]) {
    assert.ok(bodies(top(rules), selector).length > 0, `${selector} is in ${SOURCE}`);
    assert.deepEqual(bodies(top(rules), selector), bodies(top(parse(site)), selector), selector);
  }
  const blocks = (list) => list.flatMap((r) => (r.rules ? [r, ...blocks(r.rules)] : []));
  const wipe = (list) => blocks(list).filter((r) => r.at === "@media (prefers-reduced-motion: no-preference)")
    .flatMap((r) => bodies(r.rules, ".dh-xl.dh-font"));
  assert.deepEqual(wipe(rules), wipe(parse(site)));
  assert.ok(theirs.some((r) => r.selector === ".heads-upper .dh-font"), "the website has the switch");
  assert.ok(!all.some((r) => /\.heads-upper/.test(r.selector ?? "")), "the switch is not taken");
});

test("the sphere of dots has the website's rules, on wide and narrow screens and with forced colours", () => {
  const theirs = parse(site);
  const bodies = (list, selector) => list.filter((r) => r.selector === selector).map((r) => r.body);
  const top = (list) => list.filter((r) => r.selector);
  const inside = (list, at) => list.filter((r) => r.at === at).flatMap((r) => r.rules);
  for (const selector of [".orb-row", ".orb-row .facts", ".orb", ".orb-svg", ".orb-way", ".orb-at", ".orb-relay", ".orb-tag", ".orb-tag-phone", ".orb-tag-relay", ".orb-tag-pc"]) {
    assert.ok(bodies(top(rules), selector).length === 1, `${selector} is in ${SOURCE}`);
    assert.deepEqual(bodies(top(rules), selector), bodies(top(theirs), selector), selector);
  }
  for (const selector of [".orb-row", ".orb"]) {
    assert.deepEqual(bodies(inside(rules, "@media (max-width: 900px)"), selector), bodies(inside(theirs, "@media (max-width: 900px)"), selector), `narrow ${selector}`);
  }
  for (const selector of [".orb-svg circle", ".orb-svg .orb-at, .orb-way", ".orb-svg .orb-relay"]) {
    const ours = bodies(inside(rules, "@media (forced-colors: active)"), selector);
    assert.equal(ours.length, 1, `forced colours ${selector}`);
    assert.deepEqual(ours, bodies(inside(theirs, "@media (forced-colors: active)"), selector), `forced colours ${selector}`);
  }
});

test("focus is a dotted outline, and the look answers to reduced motion and to forced colours", () => {
  assert.match(body(":focus-visible"), /outline: 2px dotted var\(--accent-hi\)/);
  assert.ok(media("prefers-reduced-motion: reduce").rules.some((r) =>
    r.selector === "*, *::before, *::after" && r.body.includes("animation: none !important; transition: none !important")));
  const forced = media("forced-colors: active").rules;
  assert.ok(forced.some((r) => /^\.dw\b/.test(r.selector) && r.body.includes("fill: CanvasText")));
  assert.ok(forced.some((r) => r.selector === ".btn::before, .btn::after" && r.body.includes("display: none")));
});

test("nothing loops or blinks: four entrances, each played once", () => {
  assert.doesNotMatch(gg.replace(/\/\*[\s\S]*?\*\//g, ""), /infinite/);
  const frames = rules.filter((r) => r.at?.startsWith("@keyframes ")).map((r) => r.at.slice("@keyframes ".length));
  assert.deepEqual([...frames].sort(), ["drop", "fade", "rise", "wipe"]);
  const played = all.flatMap((r) => [...(r.body ?? "").matchAll(/animation: ([\w-]+)([^;]*)/g)]).filter(([, name]) => name !== "none");
  for (const [, name, how] of played) {
    assert.ok(frames.includes(name), `${name} is one of the four`);
    assert.doesNotMatch(how, /alternate|(^|\s)\d*\.?\d+(\s|$)/, `${name} plays once`);
  }
  for (const name of frames) assert.ok(played.some((p) => p[1] === name), `${name} is used`);
});

test("no text is smaller than 12 px", () => {
  const t = tokens(gg);
  const sizes = [];
  for (const r of all) {
    for (const declaration of (r.body ?? "").split(";")) {
      const m = /^\s*(font|font-size)\s*:\s*(.+)$/.exec(declaration);
      if (!m || m[2].trim() === "inherit") continue;
      // a size made from the rule's own height (.dh-font: --dh / .7) is at least that height
      const own = new Map([...(r.body ?? "").matchAll(/--([\w-]+):\s*([^;]+)/g)].map((v) => [v[1], v[2].trim()]));
      let value = m[2].replace(/var\(--([\w-]+)\)/g, (_, name) => own.get(name) ?? t.get(name) ?? "");
      if (m[1] === "font-size") value = value.replace(/^clamp\(\s*([^,]+),.*$/, "$1");
      const size = /(\d*\.?\d+)(rem|px)\b/.exec(value);
      assert.ok(size, `${r.selector}: "${declaration.trim()}" gives its size in rem or px`);
      sizes.push([r.selector, Number(size[1]) * (size[2] === "rem" ? 16 : 1)]);
    }
  }
  assert.ok(sizes.length > 20, "the sizes were found");
  for (const [selector, px] of sizes) assert.ok(px >= 12, `${selector}: ${px} px`);
});

test("what differs from the website on purpose is in the stylesheet", () => {
  const t = tokens(gg);
  // 1. edges of fields and of switches that are off can be found (3:1); buttons follow the website
  const light = (hex) => {
    const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
  };
  const ratio = (a, b) => (Math.max(light(a), light(b)) + 0.05) / (Math.min(light(a), light(b)) + 0.05);
  for (const behind of ["bg", "surface", "raised", "raised-hi", "deep"]) {
    assert.ok(ratio(t.get("edge"), t.get(behind)) >= 3, `--edge on --${behind}: ${ratio(t.get("edge"), t.get(behind)).toFixed(2)}`);
  }
  assert.ok(ratio(t.get("edge-hi"), t.get("surface")) > ratio(t.get("edge"), t.get("surface")));
  for (const selector of [".field", ".sw", ".stepper"]) assert.match(body(selector), /border: 1px solid var\(--edge\)/, selector);
  assert.match(body(".btn"), /--edge: var\(--line2\); --edge-hi: var\(--line3\);/);
  // 2. the smallest label has the website's smallest size, and that is not under 12 px
  assert.match(body(".ph-tabs > *"), /font: 700 var\(--t-xs\)\/1 var\(--mono\)/);
  assert.match(t.get("t-xs"), /^\d*\.?\d+rem$/);
  assert.ok(parseFloat(t.get("t-xs")) * 16 >= 12, `--t-xs: ${t.get("t-xs")}`);
  for (const [name, value] of t) if (name.startsWith("t-")) assert.ok(parseFloat(value.replace(/^clamp\(/, "")) * 16 >= 12, `--${name}: ${value}`);
  // 3. what blinks, loops or flashes on the website is not taken
  for (const name of ["tick", "blink", "hop", "hop-down", "read", "send", "flash"]) assert.ok(!rules.some((r) => r.at === `@keyframes ${name}`), name);
  assert.ok(!all.some((r) => /\.bar i\.now|\.hint\b|\.flash\b|\.rv\b|\.tour\b/.test(r.selector ?? "")));
  // the Connection sphere is taken, and it says so with the differences; the tour sphere is not
  assert.match(gg.slice(0, gg.indexOf(":root")), /Taken: the\s+Connection page's sphere of dots/);
  assert.ok(!rules.some((r) => r.at === "@view-transition") && !/view-transition/.test(gg.replace(/\/\*[\s\S]*?\*\//g, "")));
  // 4. danger buttons: red letters on the dark panel, a red fill with dark letters for the one final action
  assert.match(body(".btn-danger"), /^--fg: var\(--bad\);$/);
  assert.match(body(".btn-danger.btn-main"), /--panel: var\(--bad\); --fg: #0b0b0d;/);
  assert.ok(ratio(t.get("bad"), "#0b0b0d") >= 4.5);
  // 5. select and textarea are drawn as the field
  for (const selector of ["textarea.field", "select.field"]) assert.ok(all.some((r) => r.selector === selector), selector);
  // 6. green, orange and red are for the lamp of a status and for errors; the accent is the purple. The one more
  //    place, the number of the PC program's note in the corner, is written down with the differences
  assert.match(gg.slice(0, gg.indexOf(":root")), /6\. --good, --warm and --bad are only for the small lamp[\s\S]*the number of the note in the corner of the child's screen/);
  assert.equal(t.get("accent"), "#a076ff");
  const coloured = all.filter((r) => /var\(--(good|warm)\)/.test(r.body ?? "")).map((r) => r.selector);
  for (const selector of coloured) assert.match(selector, /\.led\b/, selector);
  // the font files are named by each surface, not here
  assert.ok(!rules.some((r) => r.at === "@font-face"));
});
