import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import * as S from "../src/sphereModel.js";
import { startSphere, shadePaths, shadesSvg, MESSAGES, PLAY, BACK } from "../src/sphere.js";

// The sphere of dots between phone, relay and PC is the website's: its model is the website's sphere-model.js,
// unchanged, and app/src/sphere.js is the website's sphere.js, started by the page that shows the picture, with its
// pictures made cheaper (one path a shade, at most one picture every 50 ms). The checks of the sphere in the
// website's own tests (tools/check.mjs) are taken here as they are, with the app's stylesheet in place of the
// website's. Then the motion: none for less motion or forced colours, none out of view, at most one picture every
// 50 ms, none after two messages until the page is opened again, and none after the page has gone.
// Run with: node app/test/sphere.test.mjs
const root = new URL("../../", import.meta.url);
const read = (path) => fs.readFileSync(new URL(path, root), "utf8").replace(/\r\n/g, "\n");
const newest = (pattern) => fs.readdirSync(new URL("design/website/", root)).filter((f) => pattern.test(f)).sort().at(-1);
const css = read("design/gg.css");

test("the model is the website's sphere-model.js, unchanged below its header", () => {
  const copy = newest(/^sphere-model-\d{4}-\d{2}-\d{2}\.js$/);
  assert.ok(copy, "a dated copy of the website's sphere-model.js");
  const ours = read("app/src/sphereModel.js");
  const header = ours.slice(0, ours.indexOf("\n\n") + 2);
  assert.match(header, new RegExp(copy.replace(/\./g, "\\.")), "the header names the copy");
  assert.equal(ours.slice(header.length), read(`design/website/${copy}`));
});

// The part of sphere.js that lights the way and the places, from "The way stays" to the end of the places' loop.
const lighting = (code) => { const from = code.indexOf("    // The way stays where it is."); return code.slice(from, code.indexOf("\n    }\n", code.indexOf("for (const mark of marks)", from)) + 6); };

test("sphere.js keeps the website's rules, and differs only in how a picture is drawn and how often", () => {
  const copy = newest(/^sphere-\d{4}-\d{2}-\d{2}\.js$/);
  assert.ok(copy, "a dated copy of the website's sphere.js");
  const site = read(`design/website/${copy}`), ours = read("app/src/sphere.js");
  assert.ok(lighting(site).length > 400, "the website's lighting of the way was found");
  assert.equal(lighting(ours), lighting(site));
  for (const line of ['asks("(prefers-reduced-motion: reduce)")', 'asks("(forced-colors: active)")', "IntersectionObserver((entries) => see(entries[entries.length - 1].isIntersecting))", "let scrolled = wanted();", "moment(clock);"]) {
    assert.ok(site.includes(line) && ours.includes(line), line);
  }
  // The differences, as its header says: fewer pictures (50 ms apart, not 27 ms) and one path a shade.
  assert.ok(site.includes("const GAP = 27;") && ours.includes("const GAP = 50;"));
  assert.match(ours, /16 writes instead of about 1600/);
  assert.match(ours, /sends its message MESSAGES times, then the way lights up again and it stands still/);
  // as on the website, it may move and colour the picture's dots and nothing else on the page
  assert.ok(!/classList|className|innerHTML|addEventListener/.test(ours) && [...ours.matchAll(/setAttribute\("(\w+)"/g)].every((m) => ["d", "r"].includes(m[1])));
});

// The circles in the paths: centre and size of each, as the model's look() writes them.
const circlesIn = (d) => [...d.matchAll(/M(-?[\d.]+) (-?[\d.]+)a([\d.]+) [\d.]+ 0 1 0 ([\d.]+) 0a[\d.]+ [\d.]+ 0 1 0 -([\d.]+) 0/g)]
  .map((m) => ({ x: (Number(m[1]) + Number(m[3])).toFixed(1), y: m[2], r: m[3], across: [m[4], m[5]] }));

test("the sphere's dots, drawn as one path a shade, are the model's dots", () => {
  for (const by of [0, .7, 2.1]) {
    const paths = shadePaths(by);
    assert.equal(paths.length, S.SHADES.length);
    const drawn = paths.flatMap((d, shade) => circlesIn(d).map((c) => ({ ...c, fill: S.SHADES[shade] })));
    assert.equal(drawn.length, S.COUNT, "every dot once");
    assert.ok(drawn.every((c) => Number(c.across[0]) === Number(c.across[1]) && Math.abs(Number(c.across[0]) - 2 * Number(c.r)) < .011), "each a full circle of its own size");
    const key = (d) => `${d.x} ${d.y} ${d.r} ${d.fill}`;
    assert.deepEqual(drawn.map(key).sort(), S.POINTS.map((p) => key(S.look(S.turned(p, by)))).sort(), "at the model's place, size and shade");
  }
  assert.equal(shadesSvg(), `<g data-orb-shades>${S.SHADES.map((fill) => `<path fill="${fill}" d=""/>`).join("")}</g>`, "the page starts with the paths empty");
  // Orb.jsx puts the paths after the still dots and before the way, so the way and the places stay on top
  assert.match(read("app/src/Orb.jsx"), /sphereSvg\(true\)\.replace\("<\/g><g class=\\"orb-way\\"", `<\/g>\$\{shadesSvg\(\)\}<g class="orb-way"`\)/);
});

// ---- The model (tools/check.mjs, "The typeface made of dots (Doto), and the sphere on the Connection page") ----
test("the website's checks of the model", () => {
  const len = (v) => Math.hypot(...v);
  assert.ok(S.POINTS.length === S.COUNT && S.POINTS.every((p) => Math.abs(len(p) - 1) < 1e-9), "sphere: every dot lies on the sphere");
  assert.ok([0, 1, 2.5].every((by) => S.POINTS.every((p) => Math.abs(len(S.turned(p, by)) - 1) < 1e-9)), "sphere: turning keeps every dot on the sphere");
  const [phone, relay, pc] = S.PLACES;
  assert.ok(S.PLACES.every((place) => place.at[2] > .6 && Math.abs(len(place.at) - 1) < 1e-9), "sphere: the three places face the viewer");
  assert.deepEqual(S.PLACES.map((place) => [place.name, +place.s.toFixed(3)]), [["phone", 0], ["relay", .5], ["pc", 1]], "sphere: the way runs from the phone over the relay to the PC");
  assert.ok(S.placeAt(phone).x < S.placeAt(relay).x && S.placeAt(relay).x < S.placeAt(pc).x && S.placeAt(relay).y < S.placeAt(phone).y && S.placeAt(phone).y === S.placeAt(pc).y, "sphere: the phone is left, the PC right, the relay above and between them");
  const half = S.WAY.length / 2, up = S.WAY.slice(0, half), down = S.WAY.slice(half);
  const far = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);
  assert.ok(half >= 6 && S.WAY.every((d, i) => d.s > 0 && d.s < 1 && Math.abs(d.s - .5) > .02 && (!i || d.s > S.WAY[i - 1].s)), "sphere: the dots of the way are in order and none sits on a place");
  assert.ok(up.every((d, i) => !i || (d.x > up[i - 1].x && d.y < up[i - 1].y)) && down.every((d, i) => !i || (d.x > down[i - 1].x && d.y > down[i - 1].y)) && up.every((d, i) => Math.abs(d.x + down[half - 1 - i].x - S.SIZE) < .2 && Math.abs(d.y - down[half - 1 - i].y) < .2), "sphere: the way goes up from the phone to the relay and down to the PC, the same on both sides");
  const steps = [S.placeAt(phone), ...up, S.placeAt(relay)].map((d, i, all) => (i ? far(d, all[i - 1]) : 0)).slice(1);
  assert.ok(Math.min(...steps) > 11 && Math.max(...steps) < 24, `sphere: the dots of the way are apart enough to be dots, and close enough to be a line (${steps.map((n) => n.toFixed(1))})`);
  assert.ok(S.light(.3) === 1 && S.wayLook(S.WAY[0]).fill === S.LIT[S.LIGHTS], "sphere: in the still picture the whole way is lit");
  assert.ok(S.light(.3, .3) === 1 && S.light(.3, .1) === 0 && S.light(.3, .5) > 0 && S.light(.3, .5) < 1 && S.light(.3, .9) === 0, "sphere: a message lights a dot as it arrives, leaves a tail that fades, and is gone");
  assert.ok(S.light(.3, .9, .4) === .4 && S.light(.3, .3, .4) === 1, "sphere: what is left of the still picture's light never dims a dot the message lights");
  const m0 = S.moment(0), early = S.moment(1500), late = S.moment(3600), again = S.moment(1500 + S.CYCLE);
  assert.ok(m0.by === 0 && m0.rest === 1 && S.wayLook(S.WAY[3], m0.head, m0.rest).fill === S.wayLook(S.WAY[3]).fill && S.wayLook(S.WAY[3], m0.head, m0.rest).r === S.wayLook(S.WAY[3]).r && S.placeLight(phone, m0.head) === 0, "sphere: the moving picture starts as the still one, before a message leaves");
  assert.ok(S.moment(400).rest > 0 && S.moment(400).rest < 1 && S.moment(900).rest === 0 && S.moment(850).head < -.08, "sphere: the still picture's light goes out before the first message leaves");
  assert.ok(early.head > 0 && early.head < late.head && again.head === early.head && again.by > late.by && late.by > early.by, "sphere: a message moves toward the PC, the next follows a cycle later, and the sphere keeps turning");
  assert.ok(S.moment(60000).by < Math.PI * 2 * 1.01 && S.moment(60000).by > Math.PI, "sphere: it turns slowly, less than once a minute");
  const pause = S.moment(S.CYCLE + 800);
  assert.ok(S.placeLight(pc, pause.head) === 0 && S.WAY.every((d) => S.wayLook(d, pause.head, pause.rest).fill === S.LIT[0]), "sphere: between two messages the whole way is at rest");
  const passes = (place) => Array.from({ length: 60 }, (_, i) => S.placeLight(place, S.moment(i * 100).head)).findIndex((v) => v > .5);
  assert.ok(passes(phone) > 0 && passes(phone) < passes(relay) && passes(relay) < passes(pc), `sphere: the message passes the phone, then the relay, then the PC (${[phone, relay, pc].map(passes)})`);
  const alpha = (fill) => Number(fill.match(/, ([\d.]+)\)$/)[1]);
  assert.ok(S.SHADES.length === S.DEPTHS && S.SHADES.every((fill, d) => /^rgba\(255, 255, 255, /.test(fill) && (!d || alpha(fill) >= alpha(S.SHADES[d - 1]))) && alpha(S.SHADES[0]) < .1 && alpha(S.SHADES[S.DEPTHS - 1]) < .5, "sphere: the sphere's dots are white, faint at the back, and never as bright as the way");
  assert.ok(S.LIT.length === S.LIGHTS + 1 && S.LIT.every((fill, l) => !l || alpha(fill) > alpha(S.LIT[l - 1])) && alpha(S.LIT[0]) >= .5 && /^rgba\(255, 255, 255, /.test(S.LIT[0]) && S.LIT[S.LIGHTS] === "rgba(196, 168, 255, 1.00)", "sphere: a dot of the way is white at rest and the page's light purple when lit");
  const nearDot = S.look([0, 0, 1]), farDot = S.look([0, 0, -1]);
  assert.ok(Number(nearDot.r) > Number(farDot.r) * 2 && nearDot.x === "200.0" && nearDot.y === "200.0" && nearDot.fill === S.SHADES[S.DEPTHS - 1] && farDot.fill === S.SHADES[0], "sphere: dots at the back are smaller and dimmer");
  assert.ok(Number(S.wayLook(S.WAY[0]).r) > Number(nearDot.r) && Number(S.wayLook(S.WAY[0], 2, 0).r) >= Number(nearDot.r), "sphere: a dot of the way is never smaller than a dot of the sphere");
  const still = S.POINTS.map((p) => S.look(S.turned(p, 0)));
  assert.ok(still.every((d) => Number(d.x) >= 48 && Number(d.x) <= 352 && Number(d.y) >= 48 && Number(d.y) <= 352 && S.SHADES.includes(d.fill)), "sphere: the still picture stays inside its square");
});

test("the website's checks of how far scrolling turns the sphere", () => {
  const ys = [0, 100, 400, 900, 1600];
  assert.deepEqual([S.scrollTurn(0), S.scrollTurn(-300)], [0, 0], "sphere: at the top of the page, or pulled above it, scrolling has turned it by nothing");
  assert.ok(ys.every((y, i) => !i || S.scrollTurn(y) > S.scrollTurn(ys[i - 1])), "sphere: the further down the page, the further it is turned");
  assert.ok(S.scrollTurn(99999) === S.scrollTurn(5000) && S.scrollTurn(99999) > .3 && S.scrollTurn(99999) < 1.2, "sphere: scrolling turns it a little, and not on and on in a long page");
  const seen = []; let v = 0;
  for (let i = 0; i < 60; i++) { v = S.follow(v, 1, 16); seen.push(v); }
  assert.ok(seen.every((x, i) => x <= 1 && x > (i ? seen[i - 1] : 0)) && seen[seen.length - 1] > .99, "sphere: it comes up to where scrolling wants it, step by step, and never past it");
  assert.ok(S.follow(0, 1, 1e6) <= 1 && S.follow(1, 0, 1e6) >= 0 && S.follow(.3, .9, 0) === .3 && S.follow(.3, .9, -40) === .3, "sphere: no time passed, or a long time, never throws it past the mark");
  assert.ok(Math.abs(S.follow(S.follow(0, 1, 16), 1, 16) - S.follow(0, 1, 32)) < 1e-9, "sphere: following does not depend on how often the pictures come");
});

test("the still picture holds the sphere's dots, the dots of the way and the three places (as the website's Connection page)", () => {
  const orb = S.sphereSvg(true);
  assert.deepEqual([(orb.match(/<circle /g) || []).length, (orb.match(/<circle cx="[\d.]+" cy="[\d.]+" r="[\d.]+" fill="rgba\([^"]+\)"\/>/g) || []).length, ((orb.match(/<g class="orb-way" data-orb-way>(.*?)<\/g>/) || ["", ""])[1].match(/<circle cx="[\d.]+" cy="[\d.]+" r="[\d.]+"\/>/g) || []).length], [S.COUNT + S.WAY.length + 3, S.COUNT, S.WAY.length]);
  assert.deepEqual([...orb.matchAll(/ data-orb-at="(\w+)"/g)].map((m) => m[1]), ["phone", "relay", "pc"]);
  assert.ok(!/\sstyle="/.test(orb), "no style attributes (the relay's start page allows none)");
});

// ---- The stylesheet: the same checks the website makes of its own ----
test("the names stand at their places, and the way as built is lit in the colour sphere.js starts from", () => {
  assert.ok(/--accent-hi: #c4a8ff;/.test(css) && /\.orb-way \{ fill: var\(--accent-hi\);/.test(css), "gg.css: the way as built is lit in the colour sphere.js starts from");
  const tag = (n) => { const m = css.match(new RegExp(`\\.orb-tag-${n} \\{ left: ([\\d.]+)%; (top|bottom): ([\\d.]+)%; \\}`)); return m ? { left: Number(m[1]), side: m[2], edge: Number(m[3]) } : {}; };
  for (const place of S.PLACES) {
    const { x, y } = S.placeAt(place), got = tag(place.name);
    const gap = got.side === "top" ? got.edge * 4 - y : (100 - got.edge) * 4 - y; // from the place to the name's near edge, in the drawing's units
    assert.ok(got.left === x / 4 && (place.name === "relay" ? got.side === "bottom" && gap <= -14 && gap >= -26 : got.side === "top" && gap >= 12 && gap <= 24), `gg.css: the name of "${place.name}" must stand at its place on the sphere (${JSON.stringify(got)})`);
  }
  assert.ok(/\.orb-tag \{[^}]*transform: translateX\(-50%\);[^}]*white-space: nowrap;/.test(css), "gg.css: a name on the sphere is centred on its place");
  assert.ok(/@media \(forced-colors: active\) \{[^@]*\.orb-svg circle \{ fill: CanvasText; \}/.test(css), "gg.css: with forced colours the sphere's dots take the text colour");
});

// ---- sphere.js on a stand-in page: the still dots, the 16 paths, the way and the three places ----
function stage({ calm = false, forced = false, observer = true, y = 0, timers = false } = {}) {
  const el = () => ({ attrs: {}, sets: 0, style: { fill: "", stroke: "", display: "" }, setAttribute(name, value) { this.attrs[name] = value; this.sets++; } });
  const dots = el(), paths = S.SHADES.map(el), way = Array.from({ length: S.WAY.length }, el);
  const marks = { phone: el(), relay: el(), pc: el() };
  const frames = [], waits = [];
  let report = null, watched = 0, gone = 0;
  const orb = {
    querySelectorAll: (q) => (q === "[data-orb-shades] path" ? paths : q === "[data-orb-way] circle" ? way : []),
    querySelector: (q) => (q === "[data-orb-dots]" ? dots : marks[(q.match(/data-orb-at="(\w+)"/) || [])[1]] || null),
  };
  const env = {
    scrollY: y,
    matchMedia: (q) => ({ matches: (calm && q.includes("reduced-motion")) || (forced && q.includes("forced-colors")) }),
    requestAnimationFrame: (fn) => { frames.push(fn); return frames.length; },
    setTimeout: timers ? (fn, ms) => { waits.push({ fn, ms }); return waits.length; } : undefined,
    IntersectionObserver: observer ? class { constructor(fn) { report = (seen) => fn([{ isIntersecting: seen }]); } observe(el) { if (el === orb) watched++; } disconnect() { gone++; } } : undefined,
  };
  const stop = startSphere(orb, env);
  let now = 1000;
  const tick = () => { now += 16; const fn = frames.shift(); if (fn) fn(now); return Boolean(fn); };
  const run = (ms) => { let n = 0; for (let t = 0; t < ms && tick(); t += 16) n++; return n; };
  const idle = (ms) => { now += ms; };
  const picture = () => paths.map((p) => p.attrs.d ?? "");
  const sets = () => paths.reduce((n, p) => n + p.sets, 0);
  const touched = () => sets() > 0 || dots.style.display !== "" || way.some((c) => c.sets || c.style.fill) || Object.values(marks).some((m) => m.style.fill || m.style.stroke);
  return { env, dots, paths, way, marks, frames, waits, run, tick, idle, picture, sets, touched, stop, see: (seen) => report && report(seen), watched: () => watched, gone: () => gone };
}

test("with less motion asked for, or forced colours, the picture stays as built and nothing runs", () => {
  for (const [what, opts] of [["less motion asked for", { calm: true }], ["forced colours", { forced: true }]]) {
    const p = stage(opts);
    assert.deepEqual([p.frames.length, p.watched(), p.touched()], [0, 0, false], `sphere.js: with ${what} the picture stays as built and nothing runs`);
    p.stop(); // and the page can still let it go
  }
});

test("it moves only once seen, about twenty pictures a second, and only its dots", () => {
  const p = stage();
  assert.deepEqual([p.frames.length, p.watched(), p.touched()], [0, 1, false], "sphere.js: until the picture is seen, nothing runs");
  p.see(true); p.see(true);
  assert.equal(p.frames.length, 1, "sphere.js: once seen it asks for one picture at a time");
  p.tick();
  assert.deepEqual(p.picture(), shadePaths(0), "sphere.js: the first moving picture is the still one, so nothing jumps");
  assert.deepEqual([p.dots.style.display, p.way[2].style.fill, p.way[2].attrs.r], ["none", S.LIT[S.LIGHTS], S.wayLook(S.WAY[2]).r], "sphere.js: the paths stand in for the still dots, and the way starts lit");
  const sets = p.sets();
  p.tick();
  assert.equal(p.sets(), sets, "sphere.js: it draws about twenty pictures a second, not every one the browser offers");
  p.run(2000);
  assert.ok(p.picture().join() !== shadePaths(0).join() && p.paths.every((c) => Object.keys(c.attrs).every((k) => k === "d")) && p.way.every((c) => Object.keys(c.attrs).join() === "r"), "sphere.js: the sphere's dots move, the way's stay where they are, and only the paths and sizes are set");
  p.stop();
});

test("no two pictures are closer than 50 ms, however often the browser offers one", () => {
  const p = stage();
  p.see(true);
  const drawn = [];
  let now = 1000;
  for (let i = 0; i < 600; i++) {
    now += 7; // a browser that offers a picture every 7 ms
    const sets = p.sets(), fn = p.frames.shift();
    fn(now);
    if (p.sets() !== sets) drawn.push(now);
  }
  assert.ok(drawn.length > 50, `pictures were drawn (${drawn.length})`);
  for (let i = 1; i < drawn.length; i++) assert.ok(drawn[i] - drawn[i - 1] >= 50, `${drawn[i] - drawn[i - 1]} ms between two pictures`);
  p.stop();
});

test("between two pictures it waits with a timer and asks the browser for the next only then", () => {
  const p = stage({ timers: true });
  p.see(true);
  p.tick();
  assert.deepEqual([p.frames.length, p.waits.length, p.waits[0]?.ms], [0, 1, 33], "after a picture no frame is asked for, only a timer");
  p.waits.shift().fn();
  assert.equal(p.frames.length, 1, "the timer asks for the next picture");
  p.idle(40); p.tick();
  assert.deepEqual([p.frames.length, p.waits.length], [0, 1], "which is drawn, and the next wait begins");
  p.stop();
  p.waits.shift().fn(); p.tick();
  assert.deepEqual([p.frames.length, p.waits.length], [0, 0], "after stop() a waiting timer ends it");
});

test("a message lights the phone, the relay and the PC in turn; out of view it stops and goes on where it left off", () => {
  const p = stage();
  p.see(true);
  const litAt = { phone: -1, relay: -1, pc: -1 }, wayAt = p.way.map(() => -1);
  for (let i = 0; i < 300; i++) {
    p.tick();
    for (const n of Object.keys(litAt)) if (litAt[n] < 0 && (n === "relay" ? p.marks[n].style.stroke : p.marks[n].style.fill)) litAt[n] = i;
    if (i > 60) p.way.forEach((c, n) => { if (wayAt[n] < 0 && c.style.fill === S.LIT[S.LIGHTS]) wayAt[n] = i; });
  }
  assert.ok(wayAt.every((at, n) => at > 60 && (!n || at >= wayAt[n - 1])) && wayAt[wayAt.length - 1] > wayAt[0] + 30, `sphere.js: the dots of the way light up one after the other, from the phone to the PC (${wayAt})`);
  assert.ok(p.way.every((c) => c.style.fill === S.LIT[0] && c.attrs.r === S.wayLook(S.WAY[0], 2, 0).r), "sphere.js: when the message has passed, the way is at rest");
  assert.ok(litAt.phone > 20 && litAt.phone < litAt.relay && litAt.relay < litAt.pc, `sphere.js: the message lights the phone, the relay and the PC in turn (${JSON.stringify(litAt)})`);
  assert.ok(p.marks.relay.style.fill === "" && p.marks.phone.style.stroke === "", "sphere.js: the relay stays an empty ring");
  p.see(false);
  const left = p.run(500), picture = p.picture().join(), drawn = p.sets();
  assert.deepEqual([left, p.frames.length, p.sets()], [1, 0, drawn], "sphere.js: out of view it stops asking for pictures");
  p.idle(60000);
  p.see(true); p.tick();
  assert.equal(p.picture().join(), picture, "sphere.js: back in view it goes on from where it stopped");
  assert.ok(p.run(200) > 5 && p.frames.length === 1, "sphere.js: and keeps moving while it is seen");
  p.stop();
});

test("after two messages the way lights up again and it stands still until the page is opened again", () => {
  assert.equal(MESSAGES, 2);
  // the last message has passed the PC before it stops, and the next one has not left
  assert.ok(S.WAY.every((d) => S.wayLook(d, S.moment(PLAY).head, 0).fill === S.LIT[0]) && S.moment(PLAY + BACK).head === S.moment(PLAY).head, "nothing is cut off");
  const p = stage();
  p.see(true);
  let frames = 0;
  while (p.tick()) frames++;
  assert.ok(frames * 16 >= PLAY + BACK && frames * 16 < PLAY + BACK + 200, `it moved for about ${(PLAY + BACK) / 1000} s (${frames * 16} ms)`);
  assert.ok(p.way.every((c) => c.style.fill === S.LIT[S.LIGHTS] && c.attrs.r === S.wayLook(S.WAY[0]).r), "it stands still with the whole way lit, as the still picture");
  assert.ok(Object.values(p.marks).every((m) => !m.style.fill && !m.style.stroke), "and the places unlit");
  assert.deepEqual([p.frames.length, p.gone()], [0, 1], "no more pictures are asked for, and the browser no longer says when it is seen");
  const sets = p.sets();
  p.env.scrollY = 900; p.see(false); p.see(true);
  assert.deepEqual([p.frames.length, p.sets()], [0, sets], "scrolling or coming back into view does not start it again");
  const again = stage();
  again.see(true); again.tick();
  assert.deepEqual(again.picture(), shadePaths(0), "a page opened again starts it anew from the still picture");
  again.stop();
});

test("where the browser cannot say when the picture is seen, it moves", () => {
  const p = stage({ observer: false });
  assert.ok(p.frames.length === 1 && p.run(200) > 5, "sphere.js: it moves without IntersectionObserver");
  p.stop();
  assert.equal(p.run(500), 1, "and stops with the page");
});

test("scrolling turns it a little: the first picture counts the page's place, and later scrolling is followed", () => {
  const down = stage({ y: 800 }), top = stage();
  for (const p of [down, top]) { p.see(true); p.tick(); }
  assert.deepEqual(down.picture(), shadePaths(S.scrollTurn(800)), "sphere.js: the first picture already counts how far the page is scrolled, so nothing jumps");
  assert.notDeepEqual(down.picture(), top.picture(), "sphere.js: scrolled further down, the sphere is turned further");
  const moving = stage(), steady = stage({ y: 1600 });
  for (const p of [moving, steady]) p.see(true);
  moving.run(96); // as many pictures in all as the steady one gets
  moving.env.scrollY = 1600;
  moving.run(3000); steady.run(3100);
  const spots = (p) => { const all = p.picture().flatMap(circlesIn); return [all.map((c) => Number(c.x)).sort((a, b) => a - b), all.map((c) => Number(c.y)).sort((a, b) => a - b)]; };
  const [mx, my] = spots(moving), [sx, sy] = spots(steady);
  assert.ok(mx.length === S.COUNT && mx.every((x, i) => Math.abs(x - sx[i]) < .15) && my.every((y, i) => Math.abs(y - sy[i]) < .15), "sphere.js: when the page is scrolled the sphere follows to where scrolling puts it");
  for (const p of [down, top, moving, steady]) p.stop();
});

test("after the page has let it go, nothing more is drawn or asked for", () => {
  const p = stage();
  p.see(true);
  p.run(300);
  p.stop();
  assert.equal(p.gone(), 1, "the browser is no longer asked when it is seen");
  const sets = p.sets();
  assert.equal(p.run(1000), 1, "the picture that was asked for already ends it");
  assert.deepEqual([p.frames.length, p.sets()], [0, sets], "no picture is drawn after stop()");
  p.see(true);
  assert.equal(p.frames.length, 0, "a late word that it is seen starts nothing");
});

test("a page without the picture starts nothing", () => {
  const frames = [];
  const stop = startSphere(null, { requestAnimationFrame: (fn) => frames.push(fn), matchMedia: () => ({ matches: false }) });
  assert.equal(typeof stop, "function");
  stop();
  const empty = { querySelectorAll: () => [], querySelector: () => null };
  startSphere(empty, { requestAnimationFrame: (fn) => frames.push(fn), matchMedia: () => ({ matches: false }) })();
  assert.equal(frames.length, 0);
});
