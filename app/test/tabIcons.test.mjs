import { test } from "node:test";
import assert from "node:assert/strict";
import { ICONS } from "../src/tabIcons.js";

// The menu icons are 9 by 9 dot grids. At that size one dot a step off is plain to see.
test("every icon is a 9 by 9 grid of dots and gaps", () => {
  for (const [id, rows] of Object.entries(ICONS)) {
    assert.equal(rows.length, 9, id);
    for (const row of rows) assert.match(row, /^[ #]{9}$/, `${id}: "${row}"`);
  }
});

test("the shield's outline is the same on both sides", () => {
  for (const row of ICONS.protection) assert.equal(row.indexOf("#") + row.lastIndexOf("#"), 8, `"${row}"`);
});
