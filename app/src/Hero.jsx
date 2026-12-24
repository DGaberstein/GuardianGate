import Dots, { dotTime } from "./Dots.jsx";

// The top of the Today tab: a small pill, the time left in big glowing dots in the middle, a short line,
// a glowing curve with a marker for how much of the day's time is used, and three small figures under it.
export default function Hero({ pill, left, used, limit, caption, label, stats, low }) {
  const part = limit > 0 ? Math.min(1, Math.max(0, used / limit)) : 0;
  // the curve: a soft hill from left to right; the marker sits where the used time is
  const p0 = [12, 78], p1 = [160, -26], p2 = [308, 78];
  const at = (t) => [0, 1].map((k) => (1 - t) * (1 - t) * p0[k] + 2 * (1 - t) * t * p1[k] + t * t * p2[k]);
  const [mx, my] = at(part);

  return (
    <div className={"hero" + (low ? " low" : "")}>
      <span className="pill">{pill}</span>
      <div className="hero-num"><Dots text={dotTime(left)} label={label} size={9} /></div>
      <p className="hero-cap">{caption}</p>
      <svg className="arc" viewBox="0 0 320 92" aria-hidden="true">
        {Array.from({ length: 33 }, (_, i) => i / 32).map((k, i) => {
          const [x, y] = at(k);
          return <circle key={i} cx={x} cy={y} r={k <= part ? 2.3 : 1.6} className={k <= part ? "arc-on" : "arc-off"} style={{ "--i": i }} />;
        })}
        {Array.from({ length: 9 }, (_, i) => <circle key={"d" + i} cx={mx} cy={my + (78 - my) * (i + 1) / 10} r=".9" className="arc-off" />)}
        <circle cx={mx} cy={my} r="9" className="arc-halo" />
        <circle cx={mx} cy={my} r="4.2" className="arc-dot" />
      </svg>
      <div className="stats">
        {stats.map((s) => (
          <div key={s.label}><b>{s.value}</b><small>{s.label}</small></div>
        ))}
      </div>
    </div>
  );
}
