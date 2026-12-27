// The website's sphere of dots, https://guardiangate.gaberstein.dev/assets/sphere-model.js as copied on 2026-12-27
// (design/website/sphere-model-2026-12-27.js). Everything below the next empty line is that file, unchanged;
// app/test/sphere.test.mjs holds it equal to the copy. app/src/sphere.js moves the picture, as the website's sphere.js.

// A sphere of dots that turns slowly. It is the picture on the Connection page and the way into the parts of
// GuardianGate on the start page. On the Connection page three places stand still on the side that faces the viewer, the
// phone, the relay and the PC, joined by a way of dots, and a message runs along that way from the phone over the relay
// to the PC. On the start page eight pins stand there instead (PINS), and there is no way. The sphere's dots are smaller
// and dimmer at the back, which is all the depth there is. A page is built with one still picture of it (the whole way
// lit); sphere.js moves it. Both ask this file what a dot looks like, so they cannot disagree.

export const SIZE = 400;    // the drawing is SIZE by SIZE of its own units
export const RADIUS = 150;  // the sphere's radius in those units
export const COUNT = 520;   // dots on the sphere
const MID = SIZE / 2;
const TILT = .38;           // the sphere is tipped toward the viewer by this much (radians), so its top can be seen
const TURN = (2 * Math.PI) / 90000; // radians per ms: one turn in a minute and a half
const BETWEEN = 8;          // dots of the way between two places
const LEAD = .08;           // the message's front edge, as a share of the way
const TAIL = .42;           // how far behind the message the dots are still lit, as a share of the way
export const CYCLE = 6000;  // ms from one message to the next
const TRAVEL = 3000;        // ms a message takes from the phone until its tail has left the PC
const WAIT = 900;           // ms before the first message leaves
const SETTLE = 800;         // ms in which the still picture's lit way goes back to rest
export const DEPTHS = 16;   // steps of depth a dot's colour is kept in
export const LIGHTS = 8;    // steps of light

const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const unit = (a) => { const n = Math.hypot(a[0], a[1], a[2]); return [a[0] / n, a[1] / n, a[2] / n]; };
const angle = (a, b) => Math.acos(Math.min(1, Math.max(-1, dot(a, b))));

// The dots, spread evenly over the sphere (each one a golden angle further round than the one before).
const GOLD = Math.PI * (3 - Math.sqrt(5));
export const POINTS = Array.from({ length: COUNT }, (_, i) => {
  const y = 1 - (2 * i + 1) / COUNT, r = Math.sqrt(1 - y * y);
  return [Math.cos(i * GOLD) * r, y, Math.sin(i * GOLD) * r];
});

// A dot after the sphere has turned by `by`, as the viewer sees it: x to the right, y up, z toward the viewer.
const TC = Math.cos(TILT), TS = Math.sin(TILT);
export function turned([x, y, z], by) {
  const c = Math.cos(by), s = Math.sin(by);
  const x1 = x * c + z * s, z1 = z * c - x * s;
  return [x1, y * TC - z1 * TS, y * TS + z1 * TC];
}

// The three places, on the side of the sphere that faces the viewer. They do not turn with it.
const front = (x, y) => [x, y, Math.sqrt(1 - x * x - y * y)];
export const PLACES = [
  { name: "phone", at: front(-.56, -.34) },
  { name: "relay", at: front(0, .52) },
  { name: "pc", at: front(.56, -.34) },
];
// The start page's eight pins, four on each side of the front: where each one stands, as a share of the sphere's radius
// (x to the right, y up). They do not turn with the sphere either. The order is the order of the parts: down the left
// side, then down the right side. The stylesheet puts each name at `pinSpot` (tools/check.mjs compares them).
export const PINS = [
  ["time", -.48, .6], ["web", -.6, .2], ["activity", -.6, -.2], ["pc", -.48, -.6],
  ["phone", .48, .6], ["link", .6, .2], ["data", .6, -.2], ["get", .48, -.6],
].map(([key, x, y]) => ({ key, x, y, side: x < 0 ? "left" : "right" }));

// The way between them: two arcs on the sphere. `from` is where an arc starts, as a share of the whole way.
const ARCS = [[PLACES[0].at, PLACES[1].at], [PLACES[1].at, PLACES[2].at]].map(([a, b]) => {
  const n = unit(cross(a, b));
  return { a, b, n, m: cross(n, a), wide: angle(a, b) };
});
const LENGTH = ARCS.reduce((sum, arc) => sum + arc.wide, 0);
ARCS.reduce((from, arc) => { arc.from = from; return from + arc.wide / LENGTH; }, 0);
for (const place of PLACES) place.s = place.name === "phone" ? 0 : place.name === "pc" ? 1 : ARCS[1].from;

// The dots of the way, evenly spaced between the places. `s` is how far along the way a dot is: 0 at the phone,
// 1 at the PC. They do not turn either.
const spot = (v) => ({ x: +(MID + RADIUS * v[0]).toFixed(1), y: +(MID - RADIUS * v[1]).toFixed(1) });
export const WAY = ARCS.flatMap((arc) => Array.from({ length: BETWEEN }, (_, i) => {
  const share = (i + 1) / (BETWEEN + 1), turn = share * arc.wide, c = Math.cos(turn), k = Math.sin(turn);
  return { s: arc.from + (share * arc.wide) / LENGTH, ...spot([0, 1, 2].map((n) => arc.a[n] * c + arc.m[n] * k)) };
}));

// How brightly a spot on the way is lit, 0 to 1. `s` is where it is, `head` how far the message has come (null: no
// message, the picture is still and the whole way is lit) and `rest` how brightly the way shows without a message.
export function light(s, head = null, rest = 0) {
  if (head === null) return 1;
  const behind = head - s;
  const run = behind < -LEAD ? 0 : behind < 0 ? 1 + behind / LEAD : Math.max(0, 1 - behind / TAIL);
  return Math.max(run, rest);
}

// What the picture shows `ms` after it started to move: how far the sphere has turned, where the message is and how
// much of the still picture's light is left on the way. A message leaves every CYCLE ms; in between the way rests.
export function moment(ms) {
  const since = ms - WAIT;
  const share = since < 0 ? 0 : Math.min(1, (since % CYCLE) / TRAVEL);
  return {
    by: ms * TURN,
    head: since < 0 ? -1 : -LEAD + share * (1 + LEAD + TAIL + .02), // a little past the end, so nothing stays lit
    rest: Math.max(0, 1 - ms / SETTLE),
  };
}

// Scrolling turns the sphere a little more, the same way it turns by itself: a screen's worth of scrolling (900 px) is
// about 30 degrees, and no more than 55 degrees however far down the page it is. The turn follows the scroll
// with a short delay instead of jumping with it. `y` is how far the page has been scrolled, in px.
const PER_PX = .0006;
const MOST = 1600;
export const scrollTurn = (y) => Math.min(Math.max(y, 0), MOST) * PER_PX;
// One step of that delay: from where the turn is `now` toward where the scroll wants it, `ms` after the last step.
export const follow = (now, want, ms) => now + (want - now) * (1 - Math.exp(-Math.max(0, ms) / 160));

// The colours. A dot of the sphere is white, more of it the nearer the dot is. A dot of the way is white at rest
// and turns to the page's light purple as it is lit.
const mix = (a, b, k) => Math.round(a + (b - a) * k);
export const SHADES = Array.from({ length: DEPTHS }, (_, depth) => `rgba(255, 255, 255, ${(.04 + .4 * (depth / (DEPTHS - 1)) ** 2).toFixed(2)})`);
export const LIT = Array.from({ length: LIGHTS + 1 }, (_, lit) => {
  const k = lit / LIGHTS, tint = Math.min(1, k * 1.6);
  return `rgba(${mix(255, 196, tint)}, ${mix(255, 168, tint)}, 255, ${(.5 + .5 * k ** .8).toFixed(2)})`;
});

// One dot of the sphere as it is drawn: where, how large and in which colour. `v` is the dot as the viewer sees it.
export function look(v) {
  const near = (v[2] + 1) / 2;
  return { x: (MID + RADIUS * v[0]).toFixed(1), y: (MID - RADIUS * v[1]).toFixed(1), r: (.9 + 1.7 * near).toFixed(2), fill: SHADES[Math.round(near * (DEPTHS - 1))] };
}
// One dot of the way: lit, it is a little larger.
export function wayLook(dot, head = null, rest = 0) {
  const lit = light(dot.s, head, rest);
  return { r: (2.7 + .8 * lit).toFixed(2), fill: LIT[Math.ceil(lit * LIGHTS)] };
}
// How brightly one of the three places is lit by a passing message, 0 to 1 (0 while the picture is still).
export const placeLight = (place, head) => (head === null ? 0 : light(place.s, head));
// Where a place is drawn, in the drawing's units.
export const placeAt = (place) => spot(place.at);

// Where a pin stands, in percent of the picture's width and height.
export const pinSpot = (pin) => ({ left: +(((MID + RADIUS * pin.x) / SIZE) * 100).toFixed(1), top: +(((MID - RADIUS * pin.y) / SIZE) * 100).toFixed(1) });

// The still picture the page is built with: the sphere before it has turned. With `way` (the Connection page) the
// whole way is lit and the three places are marked; without it (the start page) there is only the sphere.
export function sphereSvg(way = true) {
  const dots = POINTS.map((p) => { const d = look(turned(p, 0)); return `<circle cx="${d.x}" cy="${d.y}" r="${d.r}" fill="${d.fill}"/>`; }).join("");
  if (!way) return `<svg class="orb-svg" viewBox="0 0 ${SIZE} ${SIZE}" aria-hidden="true" focusable="false"><g data-orb-dots>${dots}</g></svg>`;
  const ways = WAY.map((dot) => `<circle cx="${dot.x}" cy="${dot.y}" r="${wayLook(dot).r}"/>`).join("");
  const marks = PLACES.map((place) => { const { x, y } = placeAt(place); return `<circle class="orb-at${place.name === "relay" ? " orb-relay" : ""}" data-orb-at="${place.name}" cx="${x}" cy="${y}" r="${place.name === "relay" ? 9 : 6.5}"/>`; }).join("");
  return `<svg class="orb-svg" viewBox="0 0 ${SIZE} ${SIZE}" aria-hidden="true" focusable="false"><g data-orb-dots>${dots}</g><g class="orb-way" data-orb-way>${ways}</g>${marks}</svg>`;
}
