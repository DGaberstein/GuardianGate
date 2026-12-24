import { useEffect, useRef } from "react";

// The live background: a grid of faint dots. Around the pointer (mouse or finger) the dots grow and light up
// purple; a tap sends a ring of light out. It only draws while something moves, and stands still for people who
// turned motion off.
export default function DotField() {
  const ref = useRef(null);
  useEffect(() => {
    const canvas = ref.current;
    const ctx = canvas.getContext("2d");
    const still = matchMedia("(prefers-reduced-motion: reduce)").matches;
    const GAP = 22;
    let w = 0, h = 0, dpr = 1, frame = 0;
    let px = -999, py = -999, tx = -999, ty = -999;
    const rings = [];

    const size = () => {
      dpr = Math.min(2, devicePixelRatio || 1);
      w = innerWidth; h = innerHeight;
      canvas.width = w * dpr; canvas.height = h * dpr;
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      draw();
    };

    function draw() {
      ctx.clearRect(0, 0, w, h);
      const now = performance.now();
      for (let y = GAP / 2; y < h; y += GAP) {
        for (let x = GAP / 2; x < w; x += GAP) {
          let k = 0;
          const d = Math.hypot(x - px, y - py);
          if (d < 170) k = 1 - d / 170;
          for (const r of rings) {
            const age = (now - r.t) / 900;
            const off = Math.abs(Math.hypot(x - r.x, y - r.y) - age * 420);
            if (off < 34) k = Math.max(k, (1 - off / 34) * (1 - age));
          }
          const s = 1.3 + k * 3.2;
          ctx.fillStyle = k > 0.02 ? `rgba(160,118,255,${0.18 + k * 0.75})` : "rgba(255,255,255,0.07)";
          ctx.beginPath();
          ctx.arc(x, y, s / 2, 0, 6.2832);
          ctx.fill();
        }
      }
      for (let i = rings.length - 1; i >= 0; i--) if (now - rings[i].t > 900) rings.splice(i, 1);
    }

    function loop() {
      px += (tx - px) * 0.25; py += (ty - py) * 0.25;
      draw();
      const moving = Math.abs(tx - px) + Math.abs(ty - py) > 0.5 || rings.length > 0;
      frame = moving ? requestAnimationFrame(loop) : 0;
    }
    const wake = () => { if (!frame && !still && !document.hidden) frame = requestAnimationFrame(loop); };
    const move = (e) => { tx = e.clientX; ty = e.clientY; if (px < -900) { px = tx; py = ty; } wake(); };
    const leave = () => { tx = ty = -999; px = py = -999; draw(); };
    const tap = (e) => { if (still) return; rings.push({ x: e.clientX, y: e.clientY, t: performance.now() }); if (rings.length > 4) rings.shift(); wake(); };

    size();
    addEventListener("resize", size);
    addEventListener("pointermove", move, { passive: true });
    addEventListener("pointerdown", tap, { passive: true });
    document.addEventListener("pointerleave", leave);
    return () => {
      cancelAnimationFrame(frame);
      removeEventListener("resize", size);
      removeEventListener("pointermove", move);
      removeEventListener("pointerdown", tap);
      document.removeEventListener("pointerleave", leave);
    };
  }, []);
  return <canvas ref={ref} className="dotfield" aria-hidden="true" />;
}
