// The sphere of dots turns slowly, on the start page (with the pins standing still on its front) and on the Connection
// page, where a message also lights the dots of the way from the phone over the relay to the PC, again and again. It
// moves only while it can be seen, and scrolling turns it a little more. Without this script, or for someone who asked
// for less motion, the picture stands still as the page was built: on the Connection page with the whole way lit.
import { POINTS, PLACES, WAY, LIT, LIGHTS, turned, look, wayLook, moment, placeLight, scrollTurn, follow } from "./sphere-model.js";

const GAP = 27; // ms between two pictures at least: about thirty a second is plenty for something this slow

const asks = (query) => typeof matchMedia === "function" && matchMedia(query).matches;
const orb = typeof document === "object" ? document.querySelector("[data-orb]") : null;
if (orb && typeof requestAnimationFrame === "function" && !asks("(prefers-reduced-motion: reduce)") && !asks("(forced-colors: active)")) start();

function start() {
  const dots = [...orb.querySelectorAll("[data-orb-dots] circle")].slice(0, POINTS.length).map((el, i) => ({ el, p: POINTS[i], fill: null }));
  const way = [...orb.querySelectorAll("[data-orb-way] circle")].slice(0, WAY.length).map((el, i) => ({ el, at: WAY[i], fill: null }));
  const marks = PLACES.map((place) => ({ place, el: orb.querySelector(`[data-orb-at="${place.name}"]`), shade: "" })).filter((mark) => mark.el);
  if (!dots.length) return;
  let inView = false, running = false;
  let last = 0;   // when the last picture was drawn
  let clock = 0;  // ms the picture has been moving, not counting the time it was out of view
  const wanted = () => scrollTurn(typeof scrollY === "number" ? scrollY : 0);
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
    inView = seen;
    if (!seen || running) return;
    running = true;
    requestAnimationFrame(draw);
  }

  if (typeof IntersectionObserver === "function") new IntersectionObserver((entries) => see(entries[entries.length - 1].isIntersecting)).observe(orb);
  else see(true);
}
