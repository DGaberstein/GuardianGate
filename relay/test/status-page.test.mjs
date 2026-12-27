// The relay's start page: it wears the one look (design/gg.css), runs no script, loads nothing but its two fonts
// from the relay itself, and says the same in English and in German.
// Run with: node relay/test/status-page.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import worker from "../src/index.js";
import { statusPage, pickLanguage, STATUS_PAGE_HEADERS } from "../src/status-page.js";
import { DESIGN_CSS } from "../src/design.js";
import { tokens, RELAY_PAGE } from "../../tools/design-sync.mjs";

const gg = fs.readFileSync(new URL("../../design/gg.css", import.meta.url), "utf8");
const pages = { en: statusPage("en"), de: statusPage("de") };
const styleOf = (page) => /<style>([\s\S]*?)<\/style>/.exec(page)[1];
const bodyOf = (page) => /<body>[\s\S]*<\/body>/.exec(page)[0];
const FACES = /@font-face\s*\{[^}]*\}/g;
// The rules the page writes itself: what is left of its style without the look and without the two font faces.
const ownOf = (page) => styleOf(page).replace(DESIGN_CSS, "").replace(FACES, "");
// The classes the page lays out itself; every other class is one of the look's.
const OWN_CLASSES = ["head", "facts", "foot"];
const SOURCE = "https://github.com/DGaberstein/GuardianGate";

test("the page carries the look: every token of design/gg.css with its value", () => {
  for (const [language, page] of Object.entries(pages)) {
    assert.ok(styleOf(page).includes(DESIGN_CSS), `${language}: the look is in the page as it was made`);
    for (const [name, value] of tokens(gg)) assert.ok(page.includes(`--${name}: ${value};`), `${language}: --${name}`);
  }
  for (const [name, value] of [["bg", "#060607"], ["accent", "#a076ff"], ["good", "#5cd6a0"], ["grid", "22px"]]) assert.equal(tokens(gg).get(name), value);
});

test("the page's own rules say where things stand, and take every colour and font from the look", () => {
  const own = ownOf(pages.en);
  assert.equal(own, ownOf(pages.de));
  assert.ok(own.includes(".facts li {"), "the page's own rules were found");
  assert.doesNotMatch(own, /#[0-9a-f]{3,8}\b|rgba?\(|hsla?\(/i, "no colour of its own");
  for (const colour of own.match(/color:[^;]+/g) ?? []) assert.match(colour, /^color: var\(--[\w-]+\)$/, colour);
  assert.doesNotMatch(own, /font-family|font:|@font-face|var\(--(body|mono)\)/, "no font of its own");
  assert.doesNotMatch(own, /animation|transition|@keyframes|box-shadow|filter|border|background|outline|opacity/, "no look of its own");
});

test("the page is made of what the look was told about", () => {
  for (const [language, page] of Object.entries(pages)) {
    const body = bodyOf(page);
    const classes = new Set([...body.matchAll(/class="([^"]*)"/g)].flatMap((m) => m[1].split(/\s+/)));
    assert.deepEqual([...classes].sort(), [...RELAY_PAGE.classes, ...OWN_CLASSES].sort(), `${language}: classes`);
    const elements = new Set(["html", ...[...body.matchAll(/<([a-z][a-z0-9]*)/g)].map((m) => m[1])]);
    assert.deepEqual([...elements].sort(), [...RELAY_PAGE.elements].sort(), `${language}: elements`);
    for (const name of RELAY_PAGE.keyframes) assert.ok(styleOf(page).includes(`@keyframes ${name} {`), `${language}: ${name}`);
    // each class the page lays out itself has a rule of the page
    for (const c of OWN_CLASSES) assert.ok(ownOf(page).includes(`.${c}`), `.${c}`);
  }
});

test("no script, and nothing from another host", () => {
  for (const [language, page] of Object.entries(pages)) {
    assert.doesNotMatch(page, /<script|javascript:|\son[a-z]+\s*=/i, `${language}: no script`);
    assert.doesNotMatch(page, /<(link|img|iframe|object|embed|video|audio|source|form|input|base)\b|@import|\ssrc=/i, `${language}: nothing is loaded by the markup`);
    assert.doesNotMatch(page, /\sstyle=/, `${language}: no style on an element`);
    const urls = [...page.matchAll(/url\(([^)]*)\)/g)].map((m) => m[1]);
    assert.deepEqual(urls, ["/app/fonts/atkinson-next-latin.woff2", "/app/fonts/atkinson-mono-latin.woff2"], `${language}: the two fonts, from the relay itself`);
    // the one address of another host is the link to the source code, which the reader opens himself
    assert.deepEqual(page.match(/[a-z][a-z0-9+.-]*:\/\/[^\s"'<>)]+/gi), [SOURCE], `${language}: addresses`);
    assert.ok(page.includes(`<a href="${SOURCE}">`));
    assert.doesNotMatch(page, /(href|src)="\/\//, `${language}: no address without a scheme`);
    const links = [...page.matchAll(/href="([^"]*)"/g)].map((m) => m[1]);
    assert.deepEqual(links, ["/app/", "/app/#demo", SOURCE], `${language}: links`);
  }
});

test("the two fonts come from the relay, a font on the device first", () => {
  const faces = styleOf(pages.en).match(FACES);
  assert.equal(faces.length, 2);
  for (const [i, [family, file]] of [["Atkinson Hyperlegible Next", "atkinson-next-latin"], ["Atkinson Hyperlegible Mono", "atkinson-mono-latin"]].entries()) {
    assert.ok(faces[i].includes(`font-family: "${family}";`), family);
    assert.ok(faces[i].includes(`src: local("${family}"), url(/app/fonts/${file}.woff2) format("woff2");`), family);
    assert.match(faces[i], /font-display: swap;/);
    assert.match(faces[i], /font-weight: 200 800;/);
    assert.ok(tokens(gg).get(i === 0 ? "body" : "mono").startsWith(`"${family}",`), `${family} is the first of its list in the look`);
    // the app carries the same file, and the relay serves the app under /app/
    assert.ok(fs.readFileSync(new URL("../../app/public/fonts.css", import.meta.url), "utf8").includes(`url("fonts/${file}.woff2")`), file);
  }
});

test("nothing loops, pings or glows; the word is wiped in once, and not at all with reduced motion", () => {
  for (const [language, page] of Object.entries(pages)) {
    const style = styleOf(page);
    assert.doesNotMatch(style, /infinite|ping|box-shadow|drop-shadow|filter:/, language);
    const played = [...style.matchAll(/animation: ([\w-]+)/g)].map((m) => m[1]);
    assert.deepEqual(played, ["wipe", "none"], `${language}: one entrance, and its end for reduced motion`);
    assert.match(style, /@media \(prefers-reduced-motion: no-preference\) \{ \.dh-xl \{ animation: wipe \.8s steps\(18, end\) backwards; \} \}/);
    assert.match(style, /@media \(prefers-reduced-motion: reduce\) \{[^@]*animation: none !important; transition: none !important;/);
    assert.equal(bodyOf(page).match(/class="dw"/g).length, 1, `${language}: one dot word`);
  }
});

test("the parts of the page: the shield, the dot word, the status, the sphere of dots, the facts, the two buttons", () => {
  const body = bodyOf(pages.en);
  assert.match(body, /<header class="head">\s*<svg class="shield" viewBox="0 0 170 150"/);
  assert.match(body, /<p class="lbl">GuardianGate<\/p>/);
  assert.match(body, /<h1 class="dh dh-xl"><span class="vh">GuardianGate relay<\/span><span class="dots"><svg class="dw" viewBox="0 0 290 70"/);
  assert.match(body, /<p class="state st-ok" role="status"><span class="led"><\/span>Running<\/p>/);
  assert.match(body, /<p class="lead">This relay connects/);
  // the website's sphere of dots as its still picture (the whole way lit), with the three places and their names
  const orb = /<div class="orb" role="img" aria-label="([^"]+)">([\s\S]*?)<\/div>/.exec(body);
  assert.ok(orb, "the sphere of dots");
  assert.equal(orb[1], "The phone sends an encrypted message to the relay. The relay passes it on to the PC and cannot read it.");
  assert.ok(orb[2].startsWith('<svg class="orb-svg" viewBox="0 0 400 400" aria-hidden="true" focusable="false"><g data-orb-dots>'));
  assert.deepEqual([...orb[2].matchAll(/ data-orb-at="(\w+)"/g)].map((m) => m[1]), ["phone", "relay", "pc"]);
  assert.deepEqual([...orb[2].matchAll(/<span class="orb-tag orb-tag-(\w+)">([^<]+)<\/span>/g)].map((m) => [m[1], m[2]]), [["phone", "Phone"], ["relay", "Relay"], ["pc", "PC"]]);
  assert.ok(body.indexOf('class="lead"') < body.indexOf('class="orb"') && body.indexOf('class="orb"') < body.indexOf('class="ruled facts"'), "between the lead and the facts");
  const facts = /<ul class="ruled facts">([\s\S]*?)<\/ul>/.exec(body)[1];
  assert.equal(facts.match(/<li><svg class="bi" viewBox="0 0 90 90"/g).length, 3, "three facts, each with a 9 by 9 sign");
  assert.deepEqual([...facts.matchAll(/<h2>([^<]+)<\/h2>/g)].map((m) => m[1]), ["Pairing", "Encrypted, not kept", "Little to keep"]);
  assert.match(body, /<a class="btn btn-main" href="\/app\/"><svg class="bi" [^>]*>(<circle [^>]*\/>)+<\/svg>Open the parent app<\/a>/);
  assert.match(body, /<a class="btn" href="\/app\/#demo"><svg class="bi" [^>]*>(<circle [^>]*\/>)+<\/svg>See the demo<\/a>/);
  // every drawing is hidden from screen readers and cannot take the keyboard; the words are in the text
  const drawings = body.match(/<svg [^>]*>/g);
  assert.equal(drawings.length, 8);
  for (const svg of drawings) assert.match(svg, /aria-hidden="true" focusable="false"/);
  // a dot is drawn as the website draws it: ten units apart, 3.3 for letters and signs, 3.7 for the shield
  assert.match(body, /<svg class="dw"[^>]*><circle cx="5" cy="5" r="3\.3"\/>/);
  assert.match(body, /<svg class="shield"[^>]*><circle cx="85" cy="5" r="3\.7"\/>/);
});

test("the page says the same in English and in German", () => {
  assert.match(pages.en, /^<!doctype html>\n<html lang="en">/);
  assert.match(pages.de, /^<!doctype html>\n<html lang="de">/);
  const shape = (page) => [...bodyOf(page).matchAll(/<([a-z][a-z0-9]*)(?: class="([^"]*)")?/g)].map((m) => `${m[1]}.${m[2] ?? ""}`);
  assert.deepEqual(shape(pages.de), shape(pages.en));
  const words = (page) => bodyOf(page).replace(/<[^>]*>/g, "\n").split("\n").map((s) => s.trim()).filter(Boolean);
  const en = words(pages.en), de = words(pages.de);
  assert.equal(de.length, en.length);
  for (const text of ["GuardianGate relay", "Running", "Pairing", "Open the parent app", "See the demo", "Source code"]) assert.ok(en.includes(text), text);
  for (const text of ["GuardianGate-Relay", "Läuft", "Kopplung", "Eltern-App öffnen", "Demo ansehen", "Quellcode"]) assert.ok(de.includes(text), text);
  // only the name of the product and two names on the sphere are written the same in both
  assert.deepEqual(en.filter((text) => de.includes(text)), ["GuardianGate", "Relay", "PC"]);
  assert.equal(statusPage("fr"), pages.en);
  assert.equal(pickLanguage("de-DE,de;q=0.9,en;q=0.8"), "de");
  assert.equal(pickLanguage("en-US,en;q=0.9,de;q=0.8"), "en");
  assert.equal(pickLanguage(""), "en");
  assert.equal(pickLanguage(null), "en");
});

test("the header keeps the page locked down; fonts may come from the relay itself and from nowhere else", () => {
  assert.deepEqual(STATUS_PAGE_HEADERS, {
    "content-type": "text/html; charset=utf-8",
    "content-security-policy": "default-src 'none'; style-src 'unsafe-inline'; font-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'",
    "x-content-type-options": "nosniff",
    "referrer-policy": "no-referrer",
    "cache-control": "public, max-age=300",
    vary: "Accept, Accept-Language",
  });
  const policy = STATUS_PAGE_HEADERS["content-security-policy"].split("; ");
  assert.equal(policy[0], "default-src 'none'");
  assert.ok(!policy.some((p) => /^(script-src|img-src|connect-src|frame-src|object-src)\b/.test(p)), "nothing else is opened");
  assert.doesNotMatch(STATUS_PAGE_HEADERS["content-security-policy"], /https?:|\*|data:|'unsafe-eval'/);
});

test("the relay sends this page to a browser, with these headers, and JSON to a tool", async () => {
  const ask = (headers) => worker.fetch(new Request("https://relay/", { headers }), {});
  const german = await ask({ Accept: "text/html,application/xhtml+xml", "Accept-Language": "de-DE,de;q=0.9" });
  assert.equal(german.status, 200);
  assert.equal(await german.text(), pages.de);
  for (const [name, value] of Object.entries(STATUS_PAGE_HEADERS)) assert.equal(german.headers.get(name), value, name);
  const english = await ask({ Accept: "text/html" });
  assert.equal(await english.text(), pages.en);
  const tool = await ask({});
  assert.deepEqual(await tool.json(), { service: "GuardianGate relay", status: "running" });
  assert.equal(tool.headers.get("content-security-policy"), null);
});
