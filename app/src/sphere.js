// The website's sphere.js (https://guardiangate.gaberstein.dev/assets/sphere.js, copied on 2026-12-27 to
// design/website/sphere-2026-12-27.js), with one change: the website starts it once for the one picture on its page,
// and here a page that shows the picture starts it (startSphere) and stops it when the picture goes, because the
// app's pages come and go without the page being loaded again. Everything else is the website's: the picture moves
// only while it can be seen, at most one picture every 27 ms, and stands still as built for someone who asked for
// less motion or uses forced colours. app/test/sphere.test.mjs holds the drawing steps equal to the website's.
//
// The sphere of dots turns slowly, on the start page (with the pins standing still on its front) and on the Connection
// page, where a message also lights the dots of the way from the phone over the relay to the PC, again and again. It
// moves only while it can be seen, and scrolling turns it a little more. Without this script, or for someone who asked
// for less motion, the picture stands still as the page was built: on the Connection page with the whole way lit.
import { POINTS, PLACES, WAY, LIT, LIGHTS, turned, look, wayLook, moment, placeLight, scrollTurn, follow } from "./sphereModel.js";

const GAP = 27; // ms between two pictures at least: about thirty a second is plenty for something this slow

const still = () => {};

// Starts the picture in `orb` (the element with data-orb) and gives back what stops it. `env` is the window.
export function startSphere(orb, env = globalThis) {
  const asks = (query) => typeof env.matchMedia === "function" && env.matchMedia(query).matches;
  if (!(orb && typeof env.requestAnimationFrame === "function" && !asks("(prefers-reduced-motion: reduce)") && !asks("(forced-colors: active)"))) return still;
  const requestAnimationFrame = (fn) => env.requestAnimationFrame(fn);

  const dots = [...orb.querySelectorAll("[data-orb-dots] circle")].slice(0, POINTS.length).map((el, i) => ({ el, p: POINTS[i], fill: null }));
  const way = [...orb.querySelectorAll("[data-orb-way] circle")].slice(0, WAY.length).map((el, i) => ({ el, at: WAY[i], fill: null }));
  const marks = PLACES.map((place) => ({ place, el: orb.querySelector(`[data-orb-at="${place.name}"]`), shade: "" })).filter((mark) => mark.el);
  if (!dots.length) return still;
  let inView = false, running = false, stopped = false, watch = null;
  let last = 0;   // when the last picture was drawn
  let clock = 0;  // ms the picture has been moving, not counting the time it was out of view
  const wanted = () => scrollTurn(typeof env.scrollY === "number" ? env.scrollY : 0);
  let scrolled = wanted(); // how far scrolling has turned it; it starts where the page is, so nothing jumps

  function draw(now) {
    if (!inView) { running = false; last = 0; return; }
    requestAnimationFrame(draw);
    if (last && now - last < GAP) return;
    const step = last ? Math.min(100, now - last) : 0;
    clock += step;
    last = now;
    scrolled = step ? follow(scrolled, wanted(), step) : wanted();
    const { by: self, head, rest } = moment(clock);
    const by = self + scrolled;
    for (const dot of dots) {
      const d = look(turned(dot.p, by));
      dot.el.setAttribute("cx", d.x);
      dot.el.setAttribute("cy", d.y);
      dot.el.setAttribute("r", d.r);
      if (d.fill !== dot.fill) dot.el.style.fill = dot.fill = d.fill;
    }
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
