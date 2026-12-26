import { CELL, SHIELD, SIGNS, canDot, dotWords } from "./dotGlyphs.js";

// One drawing in dots: every "#" of its rows is a small circle, as the website draws them (dots.js, rowsSvg).
export function DotRows({ rows, className, radius = 3.3 }) {
  const width = Math.max(...rows.map((row) => row.length));
  return (
    <svg className={className} viewBox={`0 0 ${width * CELL} ${rows.length * CELL}`} preserveAspectRatio="xMinYMid meet" aria-hidden="true" focusable="false">
      {rows.flatMap((row, y) => [...row].map((ch, x) => (ch === "#" ? <circle key={`${x}-${y}`} cx={x * CELL + CELL / 2} cy={y * CELL + CELL / 2} r={radius} /> : null)))}
    </svg>
  );
}

const SHIELD_ROWS = SHIELD.map((row) => row.replace(/\./g, " "));

// The shield of the app icon.
export const Shield = () => <DotRows rows={SHIELD_ROWS} className="shield" radius={3.7} />;

// The small sign in front of a button's label: "lock", "key", "phone", "link" and the other 9 by 9 pictures.
export const Sign = ({ name }) => <DotRows rows={SIGNS[name]} className="bi" />;

// A title in dots, in capitals. Each word is one drawing, so the line breaks between words as text does; screen
// readers get the text. A title with a letter the dots do not have ("Zoé") is written in plain bold letters.
export default function DotWords({ text }) {
  if (!canDot(text)) return <span className="plain">{text}</span>;
  return (
    <>
      <span className="vh">{text}</span>
      <span className="dots" aria-hidden="true">
        {dotWords(String(text).toUpperCase()).map((rows, i) => <DotRows key={i} rows={rows} className="dw" />)}
      </span>
    </>
  );
}
