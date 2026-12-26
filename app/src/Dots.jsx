import { DotRows } from "./DotWords.jsx";
import { dotWords } from "./dotGlyphs.js";

// "1h45m"; under an hour "25m".
export const dotTime = (minutes) => {
  const m = Math.max(0, Math.round(minutes));
  return m >= 60 ? `${Math.floor(m / 60)}h${String(m % 60).padStart(2, "0")}m` : `${m}m`;
};

// A number in dots, like an LED board: real dots in the letters of the titles (dotGlyphs.js), the same as on
// the PC. How tall it is comes from where it stands (className "big", or --dh of the place around it).
export default function Dots({ text, label, className }) {
  return (
    <span className={"dots" + (className ? " " + className : "")} role="img" aria-label={label || text}>
      {dotWords(text).map((rows, i) => <DotRows key={i} rows={rows} className="dw" />)}
    </span>
  );
}

// How many of a bar's dots are lit for a share from 0 to 1. Any share above nothing lights one dot.
export const barDots = (share, count) => (share > 0 ? Math.min(count, Math.max(1, Math.round(share * count))) : 0);

// A bar of dots: `lit` of `count` are on. `back` draws the lit ones purple (little time left, or over the limit).
export function Bar({ lit, count = 24, back = false }) {
  return (
    <div className="bar" aria-hidden="true">
      {Array.from({ length: count }, (_, i) => <i key={i} className={i < lit ? (back ? "on back" : "on") : undefined} />)}
    </div>
  );
}
