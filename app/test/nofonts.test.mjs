import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";

// The settings window (it runs as the administrator) and the web app load no fonts from Google: the font files
// come with the program, and without them the fonts on the PC are used.
const read = (p) => fs.readFileSync(new URL(p, import.meta.url), "utf8");
const files = {
  "installer/build-webui.ps1": read("../../installer/build-webui.ps1"),
  "app/index.html": read("../index.html"),
  "app/vite.config.js": read("../vite.config.js"),
};

test("no Google Fonts address is left", () => {
  for (const [name, text] of Object.entries(files)) assert.doesNotMatch(text, /googleapis|gstatic/i, name);
});

test("fonts may only come from the page itself", () => {
  assert.match(files["installer/build-webui.ps1"], /font-src 'self'/);
  assert.match(files["app/vite.config.js"], /font-src 'self'/);
});

test("the font faces come from fonts/ with the fonts on the PC first", () => {
  const css = read("../public/fonts.css");
  for (const family of ["Doto", "Inter", "JetBrains Mono"]) {
    const face = new RegExp(`@font-face\\s*\\{[^}]*font-family:\\s*"${family}"[^}]*\\}`).exec(css)?.[0];
    assert.ok(face, family);
    assert.match(face, /local\(/);
    assert.match(face, /url\("fonts\/[A-Za-z]+\.woff2"\)/);
    assert.match(face, /font-display:\s*swap/);
  }
  assert.match(files["app/index.html"], /href="\.\/fonts\.css"/);
});

test("without the font files the look falls back to Windows fonts", () => {
  const css = read("../src/style.css");
  assert.match(css, /--mono:[^;]*Consolas/);
  assert.match(css, /--display:"Doto"[^;]*Consolas/);
  assert.match(css, /--body:[^;]*"Segoe UI"/);
});
