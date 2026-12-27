import { test } from "node:test";
import assert from "node:assert/strict";
import { hasDoto, titleLook } from "../src/doto.js";

// The PC settings window writes its page names in Doto only when the build found the font file; the phone keeps
// its plain titles.
// Run with: node app/test/doto.test.mjs
const page = (...classes) => ({ documentElement: { classList: { contains: (c) => classes.includes(c) } } });

test("how a page's title is written", () => {
  assert.equal(titleLook({ pc: true, doto: true }), "font");
  assert.equal(titleLook({ pc: true, doto: false }), "dots");
  assert.equal(titleLook({ pc: false, doto: true }), "plain");
  assert.equal(titleLook({ pc: false, doto: false }), "plain");
});

test("Doto is on only when the page has the class the build sets", () => {
  assert.equal(hasDoto(page("doto")), true);
  assert.equal(hasDoto(page("pc", "doto")), true);
  assert.equal(hasDoto(page()), false);
  assert.equal(hasDoto(page("dots")), false);
  assert.equal(hasDoto({}), false);
  assert.equal(hasDoto(undefined), false);
  // node has no document: off
  assert.equal(hasDoto(), false);
});
