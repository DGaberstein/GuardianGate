import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";

// The settings window (it runs as the administrator), the web app and the relay's start page load no fonts from
// Google or any other site: the two font files come with the program, and without them the fonts on the PC are used.
const read = (p) => fs.readFileSync(new URL(p, import.meta.url), "utf8");
const files = {
  "installer/build-webui.ps1": read("../../installer/build-webui.ps1"),
  "app/index.html": read("../index.html"),
  "app/vite.config.js": read("../vite.config.js"),
  "app/public/fonts.css": read("../public/fonts.css"),
  "design/gg.css": read("../../design/gg.css"),
  "design/index.html": read("../../design/index.html"),
  "design/style.css": read("../../design/style.css"),
  "relay/src/status-page.js": read("../../relay/src/status-page.js"),
};
// The two fonts of the look and the file each comes from.
const FONTS = [["Atkinson Hyperlegible Next", "atkinson-next-latin"], ["Atkinson Hyperlegible Mono", "atkinson-mono-latin"]];

test("no Google Fonts address is left", () => {
  for (const [name, text] of Object.entries(files)) assert.doesNotMatch(text, /googleapis|gstatic/i, name);
});

test("fonts may only come from the page itself", () => {
  assert.match(files["installer/build-webui.ps1"], /font-src 'self'/);
  assert.match(files["app/vite.config.js"], /font-src 'self'/);
});

test("the font faces come from fonts/ with the fonts on the PC first", () => {
  const css = files["app/public/fonts.css"];
  for (const [family, file] of FONTS) {
    const face = new RegExp(`@font-face\\s*\\{[^}]*font-family:\\s*"${family}"[^}]*\\}`).exec(css)?.[0];
    assert.ok(face, family);
    assert.match(face, new RegExp(`src:\\s*local\\("${family}"\\),\\s*url\\("fonts/${file}\\.woff2"\\) format\\("woff2"\\)`));
    assert.match(face, /font-display:\s*swap/);
    // one file holds every weight the look uses
    assert.match(face, /font-weight:\s*200 800/);
  }
  assert.equal(css.match(/@font-face/g).length, FONTS.length, "the two fonts of the look and no other");
  assert.match(files["app/index.html"], /href="\.\/fonts\.css"/);
});

test("without the font files the look falls back to Windows fonts", () => {
  const css = files["design/gg.css"];
  assert.match(css, /--body: "Atkinson Hyperlegible Next",[^;]*"Segoe UI", sans-serif;/);
  assert.match(css, /--mono: "Atkinson Hyperlegible Mono",[^;]*Consolas, monospace;/);
});
