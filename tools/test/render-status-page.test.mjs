// The file for the picture of the relay's start page is the page the relay sends.
// Run with: node tools/test/render-status-page.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { render, run, LANGUAGES } from "../render-status-page.mjs";
import { statusPage } from "../../relay/src/status-page.js";

test("the page is the relay's own, in English and in German", () => {
  assert.deepEqual(LANGUAGES, ["en", "de"]);
  assert.equal(render(), statusPage("en"));
  assert.equal(render("en"), statusPage("en"));
  assert.equal(render("de"), statusPage("de"));
  assert.notEqual(render("de"), render("en"));
  assert.match(render("de"), /<html lang="de/);
  assert.match(render(), /^<!doctype html>/);
});

test("another language is refused", () => {
  assert.throws(() => render("fr"), /en, de/);
});

test("the page loads nothing from elsewhere, so its picture needs no internet", () => {
  for (const language of LANGUAGES) {
    const page = render(language);
    assert.doesNotMatch(page, /<(script|link|img|iframe)[^>]+(src|href)="https?:/i);
    assert.doesNotMatch(page, /url\(\s*["']?https?:/i);
  }
});

test("the command writes the file and says when it cannot", () => {
  const dir = mkdtempSync(join(tmpdir(), "gg-status-"));
  const said = [];
  const say = { log: (m) => said.push(m), error: (m) => said.push(m) };
  try {
    const out = join(dir, "relay.html");
    assert.equal(run([out, "de"], say), 0);
    assert.equal(readFileSync(out, "utf8"), statusPage("de"));
    assert.equal(run([], say), 2);
    assert.equal(run([out, "fr"], say), 1);
    assert.equal(run([join(dir, "missing", "relay.html")], say), 1);
    assert.equal(said.length, 4);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});