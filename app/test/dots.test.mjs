import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import { GLYPHS, SHIELD, SIGNS, canDot, wordRows, dotWords } from "../src/dotGlyphs.js";

// The dot letters are one alphabet in three places: the website (the dated copy of its dots.js), the app
// (app/src/dotGlyphs.js) and the PC program (DotText.Glyphs in service/UiKit.cs). A letter that differs would
// make the same title look different on the phone and on the PC.
// Run with: node app/test/dots.test.mjs
const root = new URL("../../", import.meta.url);
const read = (path) => fs.readFileSync(new URL(path, root), "utf8").replace(/\r\n/g, "\n");

// The website's tables, read from the newest dated copy. The copy is only read as text, never run.
const copy = fs.readdirSync(new URL("design/website/", root)).filter((f) => /^dots-\d{4}-\d{2}-\d{2}\.js$/.test(f)).sort().at(-1);
const site = read(`design/website/${copy}`);
const table = (name) => new Function(`return ${new RegExp(`export const ${name} = ([\\[{][\\s\\S]*?\\n[\\]}]);`).exec(site)[1]}`)();

// The PC program's table: ['A'] = new[] { " ### ", ... } for each letter.
const kit = read("service/UiKit.cs");
const block = /Dictionary<char, string\[\]> Glyphs = new\(\)\s*\{([\s\S]*?)\n    \};/.exec(kit)[1];
const pc = {};
for (const m of block.matchAll(/\['((?:\\.|[^'\\]))'\] = new\[\] \{ ([^}]*) \}/g)) {
  pc[m[1].startsWith("\\") ? m[1].slice(1) : m[1]] = [...m[2].matchAll(/"([^"]*)"/g)].map((row) => row[1]);
}

test("the three tables were found", () => {
  assert.ok(copy, "a dated copy of the website's dots.js");
  assert.ok(Object.keys(table("GLYPHS")).length > 50);
  assert.ok(Object.keys(pc).length > 50);
  assert.ok(Object.keys(GLYPHS).length > 50);
});

test("the app's dot letters are the website's", () => {
  assert.deepEqual(GLYPHS, table("GLYPHS"));
  assert.deepEqual(SHIELD, table("SHIELD"));
  assert.deepEqual(SIGNS, table("ICONS"));
});

test("the app's dot letters are the PC program's", () => {
  for (const [letter, rows] of Object.entries(GLYPHS)) assert.deepEqual(pc[letter], rows, `"${letter}"`);
  // The PC program draws a line letter by letter, so it also has a space, and two signs for times and dates.
  assert.deepEqual(Object.keys(pc).filter((letter) => !(letter in GLYPHS)).sort(), [" ", "\u00b7", "\u2013"].sort());
});

// The relay's start page has a fourth copy: the letters of its one dot word, the shield and five signs are written
// out in the page's own file, because the page runs no script. It is read as text here, like the website's copy.
test("the relay's start page draws the same letters, shield and signs", () => {
  const page = read("relay/src/status-page.js");
  const own = (name) => new Function(`return ${new RegExp(`const ${name} = ([\\[{][\\s\\S]*?\\n[\\]}]);`).exec(page)[1]}`)();
  const letters = own("GLYPHS"), signs = own("SIGNS");
  assert.deepEqual(Object.keys(letters).sort(), ["A", "E", "L", "R", "Y"]);
  for (const [letter, rows] of Object.entries(letters)) assert.deepEqual(rows, GLYPHS[letter], `"${letter}"`);
  assert.deepEqual(own("SHIELD"), SHIELD);
  assert.deepEqual(Object.keys(signs).sort(), ["key", "link", "lock", "phone", "play"]);
  for (const [name, rows] of Object.entries(signs)) assert.deepEqual(rows, SIGNS[name], name);
  // the page's dot word is written with letters it has (one that is missing would be drawn as another letter)
  const words = [...page.matchAll(/\bbig: "([^"]+)"/g)].map((m) => m[1]);
  assert.ok(words.length >= 2, "the word in English and in German");
  for (const word of words) for (const letter of word) assert.ok(letters[letter], `"${letter}" of ${word}`);
});

test("every letter is seven rows of dots and gaps, each row of one width", () => {
  for (const [letter, rows] of Object.entries(GLYPHS)) {
    assert.equal(rows.length, 7, letter);
    for (const row of rows) assert.match(row, /^[ #]+$/, `"${letter}": "${row}"`);
    assert.equal(new Set(rows.map((row) => row.length)).size, 1, `"${letter}" has rows of one width`);
  }
  for (const [name, rows] of Object.entries(SIGNS)) {
    assert.equal(rows.length, 9, name);
    for (const row of rows) assert.match(row, /^[ #]{9}$/, `${name}: "${row}"`);
  }
});

// The same answers as the PC program gives (service.Tests/DotFontTests.cs).
test("a text with a letter the dots do not have is not written in dots", () => {
  assert.equal(canDot("Zo\u00e9"), false);
  assert.equal(canDot("\u0410\u043d\u043d\u0430"), false);
  for (const text of ["KAI", "Hi Kai", "J\u00fcrgen", "Stra\u00dfe", "Tom & Anna", "Rules for Kai", "Last 7 days", "1h25m", "Regeln f\u00fcr Mia", ""]) {
    assert.equal(canDot(text), true, text);
  }
});

test("a word is drawn letter beside letter, one column apart, and a text word by word", () => {
  const kai = wordRows("KAI");
  assert.equal(kai.length, 7);
  assert.equal(kai[0], [GLYPHS.K[0], GLYPHS.A[0], GLYPHS.I[0]].join(" "));
  assert.equal(kai[0].length, 5 + 1 + 5 + 1 + 3);
  // a small letter is drawn as its capital, except the h and m of a time
  assert.deepEqual(wordRows("Kai"), kai);
  assert.equal(wordRows("1h25m")[3], [GLYPHS["1"][3], GLYPHS.h[3], GLYPHS["2"][3], GLYPHS["5"][3], GLYPHS.m[3]].join(" "));
  assert.deepEqual(wordRows("Stra\u00dfe"), wordRows("STRASSE"));
  assert.deepEqual(wordRows("\u201eKai\u201c"), wordRows("'KAI'"));
  assert.deepEqual(dotWords("  Rules for   Kai "), ["Rules", "for", "Kai"].map(wordRows));
  assert.deepEqual(dotWords(""), []);
});
