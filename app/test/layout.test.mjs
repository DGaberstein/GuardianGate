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

// The tab names are set in the look's smallest size, 13 px, in capitals with a little space between the letters.
// "Familie" is then 62 px wide, and a phone 320 px wide has 60 px for the name of a tab: it was cut ("FAMIL...").
// Without the space between the letters it is 58 px wide.
test("the names of the tabs fit a phone 320 px wide", () => {
  assert.match(look, /\.ph-tabs > \* \{[^}]*font: 700 var\(--t-xs\)\/1 var\(--mono\); letter-spacing: \.05em/);
  assert.match(css, /@media \(max-width: 339px\) \{\n  \.ph-tabs > button \{ letter-spacing: 0; \}\n\}/);
  // five tabs share the width, and each keeps 2 px at its sides
  assert.match(look, /\.ph-tabs \{[^}]*grid-template-columns: repeat\(5, minmax\(0, 1fr\)\)/);
  assert.match(css, /\.ph-tabs > button \{[^}]*padding: 20px 2px 8px/);
  // a name that still does not fit is cut with three dots, never drawn over its neighbour
  assert.match(css, /\.ph-tabs > button > span \{[^}]*overflow: hidden; text-overflow: ellipsis; white-space: nowrap/);
});

// The measuring run counts controls drawn lower than 44 px on the phone pages: chips (38 px), the options of a
// choice (40 px) and switches (28 px), as the website draws them. A finger needs 44 px, so on a touch screen each of
// them takes the touch on 44 px, without looking different.
test("on a touch screen a chip, an option of a choice and a switch take the finger on 44 px", () => {
  // what the look draws lower than 44 px
  assert.match(look, /\.chip \{[^}]*min-height: 38px/);
  assert.match(look, /\.seg > \* \{[^}]*min-height: 40px/);
  assert.match(look, /\.sw \{[^}]*position: relative;[^}]*height: 28px/);
  // the knob of the switch is its ::after, so the unseen strip is the ::before
  assert.match(look, /\.sw::after \{/);
  for (const taken of [/\.chip::before/, /\.sw::before/, /\.seg[^{]*::before/]) assert.doesNotMatch(look, taken);

  const touch = css.match(/@media \(pointer: coarse\) \{\n((?:  .*\n)+)\}/)?.[1] ?? "";
  assert.match(touch, /button\.chip, \.seg > button \{ position: relative; \}/);
  const strip = touch.match(/button\.chip::before, \.seg > button::before, button\.sw::before \{([^}]*)\}/)?.[1] ?? "";
  assert.match(strip, /content: ""/);
  assert.match(strip, /position: absolute; left: 0; right: 0; top: calc\(50% - 22px\); height: 44px;/);
  // unseen: no colour, no edge, nothing a mouse would notice
  assert.doesNotMatch(strip, /background|border|outline|cursor/);
});
