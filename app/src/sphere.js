// After the website's sphere.js (https://guardiangate.gaberstein.dev/assets/sphere.js, copied on 2026-12-27 to
// design/website/sphere-2026-12-27.js). It shows the same pictures, from the same model (sphereModel.js), with three
// changes that make each picture cheaper. The website's way cost about a third of one processor core while the
// picture was seen (audit numbers: about 20 s of processor time a minute), which the owner found too much.
//   1. The 520 dots of the sphere are not 520 circles that are each moved: they are drawn as one path for each of
//      the 16 shades (in the [data-orb-shades] group the page adds), so a picture is 16 writes instead of about 1600.
//      The still circles are hidden once the paths have the first picture. The paths go from the back to the front.
//   2. At most one picture every 50 ms instead of 27 ms. The front of the sphere moves less than half a pixel in that
//      time, so it looks the same.
//   3. Between two pictures it waits with a timer and asks the browser for the next one only then, so the page is not
//      woken for every picture the browser could show.
// The rest is the website's: a page that shows the picture starts it (startSphere) and stops it when the picture goes,
// it moves only while it can be seen, and it stands still as built for someone who asked for less motion or uses
// forced colours. app/test/sphere.test.mjs holds the pictures equal to the website's model.
import { POINTS, PLACES, WAY, LIT, LIGHTS, SHADES, turned, look, wayLook, moment, placeLight, scrollTurn, follow } from "./sphereModel.js";

const GAP = 50; // ms between two pictures at least
const LEAD = 17; // ms before the next picture is due that the browser is asked for it (about one screen refresh)

const still = () => {};
const SHADE = new Map(SHADES.map((fill, i) => [fill, i]));

// The sphere's dots after it has turned by `by`, as one path for each shade: each dot a full circle of its size, in
// the order of the dots. Gives back the 16 paths' "d", from the faintest (the back) to the brightest (the front).
export function shadePaths(by) {
  const parts = SHADES.map(() => []);
  for (const p of POINTS) {
    const d = look(turned(p, by)), x = Number(d.x), r = Number(d.r);
    parts[SHADE.get(d.fill)].push(`M${(x - r).toFixed(2)} ${d.y}a${d.r} ${d.r} 0 1 0 ${(2 * r).toFixed(2)} 0a${d.r} ${d.r} 0 1 0 -${(2 * r).toFixed(2)} 0`);
  }
  return parts.map((part) => part.join(""));
}

// The 16 paths the picture is drawn with, for Orb.jsx to put after the still dots: empty until the picture moves.
export const shadesSvg = () => `<g data-orb-shades>${SHADES.map((fill) => `<path fill="${fill}" d=""/>`).join("")}</g>`;

// Starts the picture in `orb` (the element with data-orb) and gives back what stops it. `env` is the window.
export function startSphere(orb, env = globalThis) {
  const asks = (query) => typeof env.matchMedia === "function" && env.matchMedia(query).matches;
  if (!(orb && typeof env.requestAnimationFrame === "function" && !asks("(prefers-reduced-motion: reduce)") && !asks("(forced-colors: active)"))) return still;
  const requestAnimationFrame = (fn) => env.requestAnimationFrame(fn);
  const later = (fn, ms) => (typeof env.setTimeout === "function" && ms > 0 ? env.setTimeout(fn, ms) : fn());

  const circles = orb.querySelector("[data-orb-dots]");
  const shades = [...orb.querySelectorAll("[data-orb-shades] path")].map((el) => ({ el, d: "" }));
  const way = [...orb.querySelectorAll("[data-orb-way] circle")].slice(0, WAY.length).map((el, i) => ({ el, at: WAY[i], fill: null }));
  const marks = PLACES.map((place) => ({ place, el: orb.querySelector(`[data-orb-at="${place.name}"]`), shade: "" })).filter((mark) => mark.el);
  if (!circles || shades.length !== SHADES.length) return still;
  let inView = false, running = false, stopped = false, watch = null, shown = false;
  let last = 0;   // when the last picture was drawn
  let clock = 0;  // ms the picture has been moving, not counting the time it was out of view
  const wanted = () => scrollTurn(typeof env.scrollY === "number" ? env.scrollY : 0);
  let scrolled = wanted(); // how far scrolling has turned it; it starts where the page is, so nothing jumps

  function draw(now) {
    if (!inView) { running = false; last = 0; return; }
    if (last && now - last < GAP) { requestAnimationFrame(draw); return; }
    later(() => requestAnimationFrame(draw), GAP - LEAD);
    const step = last ? Math.min(100, now - last) : 0;
    clock += step;
    last = now;
    scrolled = step ? follow(scrolled, wanted(), step) : wanted();
    const { by: self, head, rest } = moment(clock);
    const paths = shadePaths(self + scrolled);
    shades.forEach((shade, i) => { if (paths[i] !== shade.d) shade.el.setAttribute("d", shade.d = paths[i]); });
    if (!shown) { shown = true; circles.style.display = "none"; }
    // The way stays where it is. Its dots light up as the message reaches them and go back to rest behind it.
    for (const dot of way) {
      const d = wayLook(dot.at, head, rest);
      if (d.fill === dot.fill) continue;
      dot.el.setAttribute("r", d.r);
      dot.el.style.fill = dot.fill = d.fill;
    }
    // A place lights up while the message passes it: the phone and the PC as dots, the relay as its dotted ring.
    for (const mark of marks) {
      const lit = Math.ceil(placeLight(mark.place, head) * LIGHTS);
      const shade = lit ? LIT[lit] : "";
      if (shade === mark.shade) continue;
      mark.shade = shade;
      if (mark.place.name === "relay") mark.el.style.stroke = shade; else mark.el.style.fill = shade;
    }
  }
  function see(seen) {
    inView = seen && !stopped;
    if (!inView || running) return;
    running = true;
    requestAnimationFrame(draw);
  }

  if (typeof env.IntersectionObserver === "function") (watch = new env.IntersectionObserver((entries) => see(entries[entries.length - 1].isIntersecting))).observe(orb);
  else see(true);

  // The page goes: no more pictures are asked for, and the browser stops saying when it is seen.
  return () => {
    stopped = true;
    inView = false;
    if (watch) watch.disconnect();
  };
}
