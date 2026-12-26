import { ICONS } from "./tabIcons.js";

// A menu icon: the dots of its 9 by 9 grid as small circles.
export default function TabIcon({ id }) {
  const rows = ICONS[id] || ICONS.today;
  return (
    <svg className="tabicon" viewBox="0 0 18 18" aria-hidden="true">
      {rows.flatMap((row, y) => [...row].map((c, x) => c === "#" ? <circle key={`${x}-${y}`} cx={x * 2 + 1} cy={y * 2 + 1} r=".78" /> : null))}
    </svg>
  );
}
