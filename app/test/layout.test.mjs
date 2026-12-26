import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";

const read = (p) => fs.readFileSync(new URL(p, import.meta.url), "utf8").replace(/\r\n/g, "\n");
// the app's layout, and the look it lays out (the website's, design/gg.css)
const css = read("../src/style.css");
const look = read("../../design/gg.css");

// Five options beside a row's text wrapped one button at a time ("60" alone on a second line).
test("the choice of minutes sits under its text, on the phone and on the PC", () => {
  for (const file of ["../src/Live.jsx", "../src/PcPages.jsx"]) {
    assert.match(read(file), /<Row below [\s\S]{0,400}?<Choice value=\{\w+\.signOutAfterMinutes\}/, file);
  }
  assert.match(css, /\.rows > li\.below \{[^}]*display: block/);
  // and every choice stays in one row: its options share the width instead of wrapping
  assert.match(look, /\.seg \{[^}]*grid-auto-flow: column; grid-auto-columns: minmax\(0, 1fr\)/);
});

// "1h25m" in dots is wider than many phones at full size. It must shrink, not be cut off or scroll sideways.
test("the time in dots never gets wider than the screen", () => {
  // each word of dots is one drawing, which is never wider than the place it stands in
  assert.match(look, /\.dw \{[^}]*max-width: 100%/);
  // and that place, the page's one column, is never wider than the screen
  assert.match(css, /\.page \{[^}]*grid-template-columns: minmax\(0, 1fr\)/);
  assert.match(css, /\.ph-body \{[^}]*grid-template-columns: minmax\(0, 1fr\)/);
});

// "1 h 35 min" does not fit a third of a small screen at full size; it gets smaller before it breaks in two.
test("the three figures under the time shrink on a small screen", () => {
  assert.match(css, /\.stats \{[^}]*container-type: inline-size/);
  assert.match(css, /\.stats b \{[^}]*font-size: clamp\(\.875rem, [\d.]+cqw, 1\.1875rem\)/);
});
