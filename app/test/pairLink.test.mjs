import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { stripPairHash } from "../src/pairLink.js";

const key = "A".repeat(43);

test("the pairing key leaves the address", () => {
  assert.equal(stripPairHash(`#pair=ABCD-EFGH.${key}`), "");
  assert.equal(stripPairHash(`#demo&pair=ABCDEFGH.${key}`), "#demo");
  assert.equal(stripPairHash(`#pair=ABCDEFGH.${key}&x=1`), "#x=1");
});

test("other addresses stay as they are", () => {
  assert.equal(stripPairHash(""), "");
  assert.equal(stripPairHash("#demo"), "#demo");
  assert.equal(stripPairHash("#repair=1"), "#repair=1");
});

test("tab changes are history entries and drafts are kept per tab and child", () => {
  const live = fs.readFileSync(new URL("../src/Live.jsx", import.meta.url), "utf8");
  assert.match(live, /history\.pushState\(\{ ggTab: id \}/);
  assert.match(live, /addEventListener\("popstate"/);
  assert.match(live, /useDraft\(drafts, "rules:" \+ kid\.childId/);
  assert.match(live, /useDraft\(drafts, "web:" \+ kid\.childId/);
});

test("the app removes it on load, also when this phone is already paired", () => {
  const live = fs.readFileSync(new URL("../src/Live.jsx", import.meta.url), "utf8");
  const start = live.indexOf("export default function Live()");
  const body = live.slice(start, live.indexOf("\n}\n", start));
  assert.match(body, /stripPairHash\(location\.hash\)/);
  assert.match(body, /history\.replaceState/);
});
