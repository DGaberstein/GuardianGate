import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import * as S from "../src/sphereModel.js";
import { startSphere } from "../src/sphere.js";

// The sphere of dots between phone, relay and PC is the website's: its model is the website's sphere-model.js,
// unchanged, and app/src/sphere.js is the website's sphere.js, started by the page that shows the picture. The checks
// of the sphere in the website's own tests (tools/check.mjs) are taken here as they are, with the app's stylesheet
// in place of the website's. Then the motion: none for less motion or forced colours, none out of view, at most one
// picture every 27 ms, and none after the page has gone.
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

// The part of sphere.js that draws a picture, from "function draw" to the end of "function see".
const drawing = (code) => code.slice(code.indexOf("  function draw(now) {"), code.indexOf("  function see(seen) {"));

test("sphere.js draws each picture as the website's sphere.js does", () => {
  const copy = newest(/^sphere-\d{4}-\d{2}-\d{2}\.js$/);
  assert.ok(copy, "a dated copy of the website's sphere.js");
  const site = read(`design/website/${copy}`), ours = read("app/src/sphere.js");
  assert.ok(drawing(site).length > 500, "the website's drawing was found");
  assert.equal(drawing(ours), drawing(site));
  for (const line of ['const GAP = 27;', 'asks("(prefers-reduced-motion: reduce)")', 'asks("(forced-colors: active)")', "IntersectionObserver((entries) => see(entries[entries.length - 1].isIntersecting))", "let scrolled = wanted();"]) {
    assert.ok(site.includes(line) && ours.includes(line), line);
  }
  // as on the website, it may move and colour the picture's dots and nothing else on the page
  assert.ok(!/classList|className|innerHTML|addEventListener/.test(ours) && [...ours.matchAll(/setAttribute\("(\w+)"/g)].every((m) => ["cx", "cy", "r"].includes(m[1])));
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

// ---- sphere.js on a stand-in page: twelve dots and the three places (tools/check.mjs) ----
function stage({ calm = false, forced = false, observer = true, y = 0 } = {}) {
  const circle = () => ({ attrs: {}, sets: 0, style: { fill: "", stroke: "" }, setAttribute(name, value) { this.attrs[name] = value; this.sets++; } });
  const circles = Array.from({ length: 12 }, circle), way = Array.from({ length: S.WAY.length }, circle);
  const marks = { phone: circle(), relay: circle(), pc: circle() };
  const frames = [];
  let report = null, watched = 0, gone = 0;
  const orb = { querySelectorAll: (q) => (q === "[data-orb-dots] circle" ? circles : q === "[data-orb-way] circle" ? way : []), querySelector: (q) => marks[(q.match(/data-orb-at="(\w+)"/) || [])[1]] || null };
  const env = {
    scrollY: y,
    matchMedia: (q) => ({ matches: (calm && q.includes("reduced-motion")) || (forced && q.includes("forced-colors")) }),
    requestAnimationFrame: (fn) => { frames.push(fn); return frames.length; },
    IntersectionObserver: observer ? class { constructor(fn) { report = (seen) => fn([{ isIntersecting: seen }]); } observe(el) { if (el === orb) watched++; } disconnect() { gone++; } } : undefined,
  };
  const stop = startSphere(orb, env);
  let now = 1000;
  const tick = () => { now += 16; const fn = frames.shift(); if (fn) fn(now); return Boolean(fn); };
  const run = (ms) => { let n = 0; for (let t = 0; t < ms && tick(); t += 16) n++; return n; };
  const idle = (ms) => { now += ms; };
  const touched = () => [...circles, ...way].some((c) => c.sets || c.style.fill) || Object.values(marks).some((m) => m.style.fill || m.style.stroke);
  return { env, circles, way, marks, frames, run, tick, idle, touched, stop, see: (seen) => report && report(seen), watched: () => watched, gone: () => gone };
}

test("with less motion asked for, or forced colours, the picture stays as built and nothing runs", () => {
  for (const [what, opts] of [["less motion asked for", { calm: true }], ["forced colours", { forced: true }]]) {
    const p = stage(opts);
    assert.deepEqual([p.frames.length, p.watched(), p.touched()], [0, 0, false], `sphere.js: with ${what} the picture stays as built and nothing runs`);
    p.stop(); // and the page can still let it go
  }
});

test("it moves only once seen, about thirty pictures a second, and only its dots", () => {
  const p = stage();
  assert.deepEqual([p.frames.length, p.watched(), p.touched()], [0, 1, false], "sphere.js: until the picture is seen, nothing runs");
  p.see(true); p.see(true);
  assert.equal(p.frames.length, 1, "sphere.js: once seen it asks for one picture at a time");
  p.tick();
  const first = S.look(S.turned(S.POINTS[3], 0));
  assert.deepEqual([p.circles[3].attrs.cx, p.circles[3].attrs.cy, p.circles[3].style.fill, p.way[2].style.fill, p.way[2].attrs.r], [first.x, first.y, first.fill, S.LIT[S.LIGHTS], S.wayLook(S.WAY[2]).r], "sphere.js: the first moving picture is the still one, so nothing jumps");
  const sets = p.circles[3].sets;
  p.tick();
  assert.equal(p.circles[3].sets, sets, "sphere.js: it draws about thirty pictures a second, not every one the browser offers");
  p.run(2000);
  assert.ok(p.circles[3].attrs.cx !== first.x && p.circles.every((c) => Object.keys(c.attrs).sort().join() === "cx,cy,r") && p.way.every((c) => Object.keys(c.attrs).join() === "r"), "sphere.js: the sphere's dots move, the way's stay where they are, and only place and size are set");
  p.stop();
});

test("no two pictures are closer than 27 ms, however often the browser offers one", () => {
  const p = stage();
  p.see(true);
  const drawn = [];
  let now = 1000;
  for (let i = 0; i < 400; i++) {
    now += 7; // a browser that offers a picture every 7 ms
    const sets = p.circles[0].sets, fn = p.frames.shift();
    fn(now);
    if (p.circles[0].sets !== sets) drawn.push(now);
  }
  assert.ok(drawn.length > 50, `pictures were drawn (${drawn.length})`);
  for (let i = 1; i < drawn.length; i++) assert.ok(drawn[i] - drawn[i - 1] >= 27, `${drawn[i] - drawn[i - 1]} ms between two pictures`);
  p.stop();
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
  const left = p.run(500), cx = p.circles[3].attrs.cx, drawn = p.circles[3].sets;
  assert.deepEqual([left, p.frames.length, p.circles[3].sets], [1, 0, drawn], "sphere.js: out of view it stops asking for pictures");
  p.idle(60000);
  p.see(true); p.tick();
  assert.equal(p.circles[3].attrs.cx, cx, "sphere.js: back in view it goes on from where it stopped");
  assert.ok(p.run(200) > 5 && p.frames.length === 1, "sphere.js: and keeps moving while it is seen");
  p.stop();
});

test("where the browser cannot say when the picture is seen, it moves", () => {
  const p = stage({ observer: false });
  assert.ok(p.frames.length === 1 && p.run(200) > 5, "sphere.js: it moves without IntersectionObserver");
  p.stop();
  assert.equal(p.run(500), 1, "and stops with the page");
});

test("scrolling turns it a little: the first picture counts the page's place, and later scrolling is followed", () => {
  const turnedBy = (y) => S.look(S.turned(S.POINTS[3], S.scrollTurn(y)));
  const down = stage({ y: 800 }), top = stage();
  for (const p of [down, top]) { p.see(true); p.tick(); }
  assert.deepEqual([down.circles[3].attrs.cx, down.circles[3].attrs.cy], [turnedBy(800).x, turnedBy(800).y], "sphere.js: the first picture already counts how far the page is scrolled, so nothing jumps");
  assert.ok(down.circles[3].attrs.cx !== top.circles[3].attrs.cx, "sphere.js: scrolled further down, the sphere is turned further");
  const moving = stage(), steady = stage({ y: 1600 });
  for (const p of [moving, steady]) p.see(true);
  moving.run(96); // as many pictures in all as the steady one gets
  moving.env.scrollY = 1600;
  moving.run(3000); steady.run(3100);
  assert.ok(Math.abs(Number(moving.circles[3].attrs.cx) - Number(steady.circles[3].attrs.cx)) < .05 && Math.abs(Number(moving.circles[3].attrs.cy) - Number(steady.circles[3].attrs.cy)) < .05, "sphere.js: when the page is scrolled the sphere follows to where scrolling puts it");
  for (const p of [down, top, moving, steady]) p.stop();
});

test("after the page has let it go, nothing more is drawn or asked for", () => {
  const p = stage();
  p.see(true);
  p.run(300);
  p.stop();
  assert.equal(p.gone(), 1, "the browser is no longer asked when it is seen");
  const sets = p.circles[3].sets;
  assert.equal(p.run(1000), 1, "the picture that was asked for already ends it");
  assert.deepEqual([p.frames.length, p.circles[3].sets], [0, sets], "no picture is drawn after stop()");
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
