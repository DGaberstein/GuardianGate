// The purple dots of the page's dot grid follow a mouse, as on the website (its site.js). The look draws them
// around --mx and --my (design/gg.css, body::after); without this they rest at the upper right.
// Touch screens and people who asked for less motion keep the still version.
export function startPointerGlow(root = document.documentElement) {
  const media = (query) => typeof matchMedia === "function" && matchMedia(query).matches;
  if (media("(prefers-reduced-motion: reduce)") || !media("(pointer: fine)")) return;

  // at most one change of the page for each frame, however often the pointer reports
  let x = 0, y = 0, waiting = false;
  addEventListener("pointermove", (event) => {
    x = event.clientX; y = event.clientY;
    if (waiting) return;
    waiting = true;
    requestAnimationFrame(() => {
      root.style.setProperty("--mx", `${x}px`);
      root.style.setProperty("--my", `${y}px`);
      waiting = false;
    });
  }, { passive: true });

  // A press of the mouse button turns the dots under the pointer up for a moment, as a display answers a touch.
  let pressed = 0;
  addEventListener("pointerdown", (event) => {
    if (event.pointerType !== "mouse") return;
    root.classList.add("press");
    clearTimeout(pressed);
    pressed = setTimeout(() => root.classList.remove("press"), 180);
  }, { passive: true });
}
