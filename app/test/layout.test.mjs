import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";

const read = (p) => fs.readFileSync(new URL(p, import.meta.url), "utf8");
const css = read("../src/style.css");

// Five options beside a row's text wrapped one button at a time ("60" alone on a second line).
test("the choice of minutes sits under its text, on the phone and on the PC", () => {
  for (const file of ["../src/Live.jsx", "../src/PcPages.jsx"]) {
    assert.match(read(file), /<Row below [\s\S]{0,400}?<Choice value=\{\w+\.signOutAfterMinutes\}/, file);
  }
  assert.match(css, /\.list li\.below\{display:block\}/);
});

// "1h25m" in dots is 391 px wide; many phones are 360 px. It must shrink, not be cut off or scroll sideways.
test("the time in dots never gets wider than the screen", () => {
  assert.match(css, /\.hero-num \.dots\{[^}]*max-width:100%/);
});

// "1 h 35 min" does not fit a third of a small screen at full size; it gets smaller before it breaks in two.
test("the three figures under the time shrink on a small screen", () => {
  assert.match(css, /\.stats\{container-type:inline-size\}/);
  assert.match(css, /\.stats b\{font-size:clamp\(14px,[\d.]+cqw,19px\)\}/);
});
