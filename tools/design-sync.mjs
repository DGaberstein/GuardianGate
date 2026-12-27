// Carries the one look, design/gg.css, to the two parts of the product that cannot read a stylesheet:
//   service/DesignTokens.cs   its colours, sizes and speeds, for the native windows
//   relay/src/design.js       its tokens and the rules the relay's start page is made of, as one string
//   node tools/design-sync.mjs           writes both files
//   node tools/design-sync.mjs --check   writes nothing; exits with 1 and names each file that would change
// Run it after every change of design/gg.css. The build runs the check.
import { readFileSync, writeFileSync } from "node:fs";
import { fileURLToPath, pathToFileURL } from "node:url";
import { dirname, join } from "node:path";

export const SOURCE = "design/gg.css";

// ---- Reading the stylesheet ----

const withoutComments = (css) => css.replace(/\/\*[\s\S]*?\*\//g, "");
const oneLine = (text) => text.replace(/\s+/g, " ").trim();

// The rules of a stylesheet in their order: { selector, body } for a rule, { at, rules } for @media and @supports
// with the rules inside them, { at, body } for @keyframes and any other block.
export function parse(css) {
  const text = withoutComments(css);
  const list = [];
  let from = 0;
  for (;;) {
    const open = text.indexOf("{", from);
    if (open < 0) break;
    let depth = 1, end = open + 1;
    for (; end < text.length && depth > 0; end++) {
      if (text[end] === "{") depth++;
      else if (text[end] === "}") depth--;
    }
    if (depth !== 0) throw new Error("a { is never closed");
    const head = oneLine(text.slice(from, open)), body = text.slice(open + 1, end - 1);
    if (head.includes(";")) throw new Error(`only rules and blocks are understood, not: ${head}`);
    if (/^@(media|supports)\b/.test(head)) list.push({ at: head, rules: parse(body) });
    else if (head.startsWith("@")) list.push({ at: head, body: oneLine(body) });
    else list.push({ selector: head, body: oneLine(body) });
    from = end;
  }
  return list;
}

// The custom properties of the first :root rule: the name without its two dashes, and the value.
export function tokens(css) {
  const root = parse(css).find((r) => r.selector === ":root");
  if (!root) throw new Error("the stylesheet has no :root rule");
  const map = new Map();
  for (const declaration of root.body.split(";")) {
    const m = /^\s*--([\w-]+)\s*:\s*(.+?)\s*$/.exec(declaration);
    if (m) map.set(m[1], m[2]);
  }
  return map;
}

const value = (map, name) => {
  if (!map.has(name)) throw new Error(`${SOURCE} has no --${name}`);
  return map.get(name);
};
const not = (name, what) => { throw new Error(`${SOURCE}: --${name} is not ${what}`); };

// "#060607" gives [6, 6, 7].
export function rgb(map, name) {
  const m = /^#([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})$/i.exec(value(map, name));
  return m ? m.slice(1).map((hex) => parseInt(hex, 16)) : not(name, "a colour written as #rrggbb");
}

// "rgba(255, 255, 255, .1)" gives 26: how strong the white is, from 0 to 255.
export function alpha(map, name) {
  const m = /^rgba\(\s*255\s*,\s*255\s*,\s*255\s*,\s*(\d*\.?\d+)\s*\)$/.exec(value(map, name));
  return m ? Math.round(Number(m[1]) * 255) : not(name, "white with a strength, rgba(255, 255, 255, a)");
}

// "22px" gives 22.
export function px(map, name) {
  const m = /^(\d+)px$/.exec(value(map, name));
  return m ? Number(m[1]) : not(name, "a whole number of px");
}

// ".15s" gives 150 and "280ms" gives 280.
export function ms(map, name) {
  const m = /^(\d*\.?\d+)(ms|s)$/.exec(value(map, name));
  return m ? Math.round(Number(m[1]) * (m[2] === "s" ? 1000 : 1)) : not(name, "a time in s or ms");
}

export function whole(map, name) {
  const m = /^\d+$/.exec(value(map, name));
  return m ? Number(m[0]) : not(name, "a whole number");
}

// The family names of a font list in their order, without the generic ones.
const GENERIC = ["system-ui", "sans-serif", "ui-monospace", "monospace"];
export function families(map, name) {
  return value(map, name).split(",").map((f) => f.trim().replace(/^["']|["']$/g, "")).filter((f) => f && !GENERIC.includes(f));
}

// ---- service/DesignTokens.cs ----

const COLOURS = [
  ["Bg", "bg"], ["Surface", "surface"], ["Raised", "raised"], ["RaisedHi", "raised-hi"], ["Deep", "deep"], ["Screen", "screen"],
  ["Ink", "ink"], ["Text", "text"], ["Soft", "soft"], ["Accent", "accent"], ["AccentHi", "accent-hi"],
  ["Good", "good"], ["Warm", "warm"], ["Bad", "bad"], ["Edge", "edge"], ["EdgeHi", "edge-hi"],
];
const STRENGTHS = [["LineAlpha", "line"], ["Line2Alpha", "line2"], ["Line3Alpha", "line3"]];
const SIZES = [["Grid", "grid", px], ["Radius", "r", px], ["RadiusLarge", "r-lg", px], ["SpeedMs", "speed", ms], ["SweepMs", "sweep", ms], ["SweepSteps", "sweep-steps", whole]];
const FONTS = [["BodyFonts", "body"], ["MonoFonts", "mono"]];

export function designTokensCs(css) {
  const t = tokens(css);
  const line = (code, name, width) => `    ${code.padEnd(width)} // --${name}: ${t.get(name)}`;
  return [
    `// Made by tools/design-sync.mjs from ${SOURCE}. Do not edit this file: change the stylesheet, then run`,
    "//   node tools/design-sync.mjs",
    "// The build stops when this file and the stylesheet differ.",
    "using System.Drawing;",
    "",
    "namespace GuardianGate.Service;",
    "",
    `// The one look as the native windows need it: the colours, sizes and speeds of ${SOURCE}, which takes them`,
    "// from the website's stylesheet.",
    "internal static class DesignTokens",
    "{",
    ...COLOURS.map(([field, name]) => line(`public static readonly Color ${field} = Color.FromArgb(${rgb(t, name).join(", ")});`, name, 72)),
    "",
    "    // The three lines are white at these strengths, from 0 to 255.",
    ...STRENGTHS.map(([field, name]) => line(`public const int ${field} = ${alpha(t, name)};`, name, 36)),
    "",
    "    // Sizes in pixels, times in milliseconds.",
    ...SIZES.map(([field, name, read]) => line(`public const int ${field} = ${read(t, name)};`, name, 36)),
    "",
    "    // The font families in their order, without the generic names.",
    ...FONTS.map(([field, name]) => line(`public static readonly string[] ${field} = { ${families(t, name).map((f) => JSON.stringify(f)).join(", ")} };`, name, 0)),
    "}",
    "",
  ].join("\n");
}

// ---- relay/src/design.js ----

// What the relay's start page (relay/src/status-page.js) is made of. A rule of the stylesheet goes to the relay
// when every class and every element it names is in these lists, and it asks for no attribute: the page has no
// disabled button and no pressed chip. relay/test/status-page.test.mjs fails when the page and the lists differ.
export const RELAY_PAGE = {
  classes: ["vh", "lbl", "lead", "fine", "led", "dh", "dh-xl", "dots", "dw", "shield", "btn", "btn-main", "bi", "actions", "state", "st-ok", "ruled",
    "orb", "orb-svg", "orb-way", "orb-at", "orb-relay", "orb-tag", "orb-tag-phone", "orb-tag-relay", "orb-tag-pc"],
  elements: ["html", "body", "main", "header", "footer", "h1", "h2", "p", "ul", "li", "a", "span", "div", "svg", "g", "circle"],
  keyframes: ["wipe"],
};

// What one selector asks of a page. What stands inside :not(...) is not asked for.
function asks(selector) {
  const bare = selector.replace(/::?[\w-]+(\([^()]*\))?/g, " ");
  const plain = bare.replace(/\[[^\]]*\]/g, " ");
  return {
    classes: (plain.match(/\.[\w-]+/g) ?? []).map((c) => c.slice(1)),
    elements: plain.replace(/\.[\w-]+/g, " ").match(/[a-z][\w-]*/gi) ?? [],
    attributes: bare.match(/\[[^\]]*\]/g) ?? [],
  };
}

const onRelayPage = (selector) => {
  const { classes, elements, attributes } = asks(selector);
  return attributes.length === 0 && classes.every((c) => RELAY_PAGE.classes.includes(c)) && elements.every((e) => RELAY_PAGE.elements.includes(e));
};

function pick(list) {
  const lines = [];
  for (const r of list) {
    if (r.rules) {
      const inner = pick(r.rules);
      if (inner.length) lines.push(`${r.at} { ${inner.join(" ")} }`);
    } else if (r.at) {
      if (RELAY_PAGE.keyframes.some((name) => r.at === `@keyframes ${name}`)) lines.push(`${r.at} { ${r.body} }`);
    } else {
      const selectors = r.selector.split(",").map((s) => s.trim()).filter(onRelayPage);
      if (selectors.length) lines.push(`${selectors.join(", ")} { ${r.body} }`);
    }
  }
  return lines;
}

// The rules for the relay's start page, one on a line. The first is the token block.
export const relayCss = (css) => pick(parse(css));

export function designJs(css) {
  return [
    `// Made by tools/design-sync.mjs from ${SOURCE}. Do not edit this file: change the stylesheet, then run`,
    "//   node tools/design-sync.mjs",
    "// The one look for the relay's start page (status-page.js): the tokens, and the rules that page is made of.",
    "export const DESIGN_CSS = [",
    ...relayCss(css).map((rule) => `  ${JSON.stringify(rule)},`),
    '].join("\\n");',
    "",
  ].join("\n");
}

// ---- The command ----

export const OUTPUTS = [
  { path: "service/DesignTokens.cs", make: designTokensCs },
  { path: "relay/src/design.js", make: designJs },
];

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const disk = {
  read: (path) => { try { return readFileSync(join(root, path), "utf8"); } catch { return null; } },
  write: (path, text) => writeFileSync(join(root, path), text),
};
// Git may hand out a file with other line ends than it keeps. Only the text counts.
const lf = (text) => text.replace(/\r\n/g, "\n");

// Returns the exit code: 0 in step or written, 1 when the check finds a file that would change, 2 when the
// stylesheet cannot be read or a token in it is not what the native windows need.
export function run(args, say = console, files = disk) {
  if (args.some((a) => a !== "--check")) {
    say.error("usage: node tools/design-sync.mjs [--check]");
    return 2;
  }
  const check = args.includes("--check");
  let made;
  try {
    const css = files.read(SOURCE);
    if (css === null) throw new Error(`${SOURCE} cannot be read`);
    made = OUTPUTS.map(({ path, make }) => ({ path, text: make(lf(css)) }));
  } catch (e) {
    say.error(e.message);
    return 2;
  }
  const changed = made.filter(({ path, text }) => { const now = files.read(path); return now === null || lf(now) !== text; });
  for (const { path, text } of changed) {
    if (check) say.error(`${path} is not what ${SOURCE} gives. Run: node tools/design-sync.mjs`);
    else { files.write(path, text); say.log(`Written: ${path}`); }
  }
  if (!changed.length) say.log(`In step with ${SOURCE}: ${made.map((m) => m.path).join(", ")}`);
  return check && changed.length ? 1 : 0;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) process.exit(run(process.argv.slice(2)));
