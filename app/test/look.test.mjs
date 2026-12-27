import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";

// The app has no look of its own. app/src/style.css only lays out what design/gg.css draws, and design/gg.css
// is the website's look (tools/test/design.test.mjs compares it with the website's stylesheet).
// Run with: node app/test/look.test.mjs
const read = (p) => fs.readFileSync(new URL(p, import.meta.url), "utf8").replace(/\r\n/g, "\n");
const withoutComments = (css) => css.replace(/\/\*[\s\S]*?\*\//g, "");
const css = read("../src/style.css");
const own = withoutComments(css);
const look = withoutComments(read("../../design/gg.css"));
const src = new URL("../src/", import.meta.url);
const sources = fs.readdirSync(src).map((name) => [name, fs.readFileSync(new URL(name, src), "utf8")]);

// every rule as [selector, declarations], also the ones inside @media and @container
const rules = (text) => [...text.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => [m[1].trim(), m[2]]);

test("the stylesheet starts with the shared look", () => {
  assert.equal(css.split("\n")[0], '@import "../../design/gg.css";');
  assert.equal(css.match(/@import/g).length, 1);
  assert.ok(sources.some(([name, text]) => name === "main.jsx" && text.includes('import "./style.css";')));
});

test("no colour of its own: every colour is a token of the look", () => {
  assert.doesNotMatch(own, /#[0-9a-f]{3,8}\b/i, "a colour written as #rgb");
  assert.doesNotMatch(own, /\b(rgba?|hsla?|hwb|lab|lch|oklab|oklch)\(/i, "a colour written as rgb( or the like");
  assert.doesNotMatch(own, /:\s*[^;{}]*\b(white|black|red|green|blue|purple|orange|gr[ae]y)\b/i, "a colour by name");
  // the page really uses the tokens
  assert.match(own, /var\(--(soft|ink|line|accent)\)/);
});

test("no font of its own: every font is the look's body or mono font", () => {
  assert.doesNotMatch(own, /font-family/);
  for (const m of own.matchAll(/(?<![\w-])font\s*:\s*([^;}]+)/g)) assert.match(m[1].trim(), /(var\(--(body|mono)\)|inherit)$/, m[0]);
  for (const name of ["Atkinson", "Segoe", "Inter", "Doto", "JetBrains", "Cascadia", "Consolas", "system-ui", "sans-serif", "monospace"]) {
    assert.ok(!own.includes(name), name);
  }
});

test("no radius of its own: a corner is the look's, or none", () => {
  const radii = [...own.matchAll(/border(?:-[\w-]+)?-radius\s*:\s*([^;}]+)/g)];
  assert.ok(radii.length > 0, "the radii were found");
  for (const m of radii) assert.match(m[1].trim(), /^(var\(--r(-lg)?\)|unset|inherit)$/, m[0]);
});

test("nothing loops, nothing glows and nothing is zoomed", () => {
  assert.doesNotMatch(own, /infinite/);
  assert.doesNotMatch(own, /drop-shadow|box-shadow|text-shadow/);
  assert.doesNotMatch(own, /(?<![\w-])zoom\s*:/);
  // the movements are the look's four entrances; the app adds none
  assert.doesNotMatch(own, /@keyframes/);
  for (const m of own.matchAll(/animation\s*:\s*([\w-]+)/g)) assert.ok(["fade", "rise", "drop", "wipe", "none"].includes(m[1]), m[0]);
  assert.doesNotMatch(own, /alternate/);
});

test("capital letters only on the labels of the menu's tabs", () => {
  let found = 0;
  for (const [name, text] of [["style.css", own], ["gg.css", look]]) {
    for (const [selector, body] of rules(text)) {
      if (!/text-transform\s*:\s*uppercase/.test(body)) continue;
      found++;
      assert.match(selector, /^\.ph-tabs > \*$/, `${name}: ${selector}`);
    }
  }
  assert.equal(found, 1, "the one rule of the tab labels");
});

test("the pages give no colour, font or corner in a style attribute", () => {
  for (const [name, text] of sources.filter(([name]) => name.endsWith(".jsx"))) {
    for (const m of text.matchAll(/style=\{\{([^}]*)\}\}/g)) {
      assert.doesNotMatch(m[1], /background|color|border|shadow|font|radius/i, `${name}: ${m[0]}`);
    }
    assert.doesNotMatch(text, /var\(--/, `${name}: a token is used by the stylesheet, not by a page`);
  }
});

test("the canvas of moving dots is gone; the look's own dots follow the pointer", () => {
  for (const [name, text] of sources) assert.doesNotMatch(text, /DotField|dotfield/, name);
  assert.ok(!sources.some(([name]) => name === "DotField.jsx"));
  const glow = sources.find(([name]) => name === "pointerGlow.js")?.[1] ?? "";
  // a fine pointer only, not for people who asked for less motion, and one change of the page for each frame
  assert.match(glow, /prefers-reduced-motion: reduce/);
  assert.match(glow, /pointer: fine/);
  assert.match(glow, /requestAnimationFrame/);
  assert.match(glow, /setProperty\("--mx"/);
  assert.match(glow, /setProperty\("--my"/);
  assert.match(glow, /classList\.add\("press"\)/);
  assert.match(glow, /180\)/);
  assert.match(look, /var\(--mx, 72%\) var\(--my, 18%\)/);
  assert.ok(sources.some(([name, text]) => name === "main.jsx" && /startPointerGlow\(\)/.test(text)));
});
