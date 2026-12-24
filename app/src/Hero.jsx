import Dots, { dotTime } from "./Dots.jsx";

// The top of the Today tab: a small pill, the time left in big glowing dots in the middle, a short line,
// a glowing curve with a marker for how much of the day's time is used, and three small figures under it.
export default function Hero({ pill, left, used, limit, caption, label, stats, low }) {
  const part = limit > 0 ? Math.min(1, Math.max(0, used / limit)) : 0;
  // the curve: a soft hill from left to right; the marker sits where the used time is
  const p0 = [12, 78], p1 = [160, -26], p2 = [308, 78];
  const at = (t) => [0, 1].map((k) => (1 - t) * (1 - t) * p0[k] + 2 * (1 - t) * t * p1[k] + t * t * p2[k]);
  const [mx, my] = at(part);
  const d = `M${p0[0]} ${p0[1]} Q${p1[0]} ${p1[1]} ${p2[0]} ${p2[1]}`;
  return (
    <div className={"hero" + (low ? " low" : "")}>
      <span className="pill">{pill}</span>
      <div className="hero-num"><Dots text={dotTime(left)} label={label} size={9} /></div>
      <p className="hero-cap">{caption}</p>
      <svg className="arc" viewBox="0 0 320 92" aria-hidden="true">
        <defs>
          <linearGradient id="arcg" x1="0" x2="1">
            <stop offset="0" stopColor="#4f8bff" /><stop offset=".45" stopColor="#a076ff" /><stop offset="1" stopColor={low ? "#ffa652" : "#ff6fb5"} />
          </linearGradient>
          <filter id="arcglow" x="-20%" y="-50%" width="140%" height="200%"><feGaussianBlur stdDeviation="4" /></filter>
        </defs>
        <line x1="0" y1="78" x2="320" y2="78" className="arc-base" />
        <path d={d} className="arc-rest" pathLength="100" />
        <path d={d} className="arc-glow" pathLength="100" style={{ strokeDasharray: `${part * 100} 100` }} filter="url(#arcglow)" />
        <path d={d} className="arc-used" pathLength="100" style={{ strokeDasharray: `${part * 100} 100` }} />
        <line x1={mx} y1={my} x2={mx} y2="78" className="arc-drop" />
        <circle cx={mx} cy={my} r="11" className="arc-halo" />
        <circle cx={mx} cy={my} r="5" className="arc-dot" />
      </svg>
      <div className="stats">
        {stats.map((s) => (
          <div key={s.label}><b>{s.value}</b><small>{s.label}</small></div>
        ))}
      </div>
    </div>
  );
}
