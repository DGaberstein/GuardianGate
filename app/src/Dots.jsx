// Big numbers as dots, like an LED board: the same 5 by 7 letters as on the PC (DotText in the PC program).
// Real dots (not a pattern laid over text), so they stay sharp and easy to read; each dot lights up in turn.
const GLYPHS = {
  "0": [" ### ", "#   #", "#  ##", "# # #", "##  #", "#   #", " ### "],
  "1": ["  #  ", " ##  ", "  #  ", "  #  ", "  #  ", "  #  ", " ### "],
  "2": [" ### ", "#   #", "    #", "   # ", "  #  ", " #   ", "#####"],
  "3": ["#####", "   # ", "  #  ", "   # ", "    #", "#   #", " ### "],
  "4": ["   # ", "  ## ", " # # ", "#  # ", "#####", "   # ", "   # "],
  "5": ["#####", "#    ", "#### ", "    #", "    #", "#   #", " ### "],
  "6": ["  ## ", " #   ", "#    ", "#### ", "#   #", "#   #", " ### "],
  "7": ["#####", "    #", "   # ", "  #  ", " #   ", " #   ", " #   "],
  "8": [" ### ", "#   #", "#   #", " ### ", "#   #", "#   #", " ### "],
  "9": [" ### ", "#   #", "#   #", " ####", "    #", "   # ", " ##  "],
  ":": [" ", " ", "#", " ", "#", " ", " "],
  h: ["    ", "#   ", "#   ", "### ", "#  #", "#  #", "#  #"],
  m: ["     ", "     ", "     ", "#### ", "# # #", "# # #", "# # #"],
  "+": ["     ", "  #  ", "  #  ", "#####", "  #  ", "  #  ", "     "],
  "-": ["     ", "     ", "     ", "#####", "     ", "     ", "     "],
  " ": ["  ", "  ", "  ", "  ", "  ", "  ", "  "],
};

// "1h45m"; under an hour "25m".
export const dotTime = (minutes) => {
  const m = Math.max(0, Math.round(minutes));
  return m >= 60 ? `${Math.floor(m / 60)}h${String(m % 60).padStart(2, "0")}m` : `${m}m`;
};

export default function Dots({ text, label, size = 7 }) {
  const cell = 10; // one dot every 10 units; the dot is 6.4 wide
  const shapes = [...String(text)].map((c) => GLYPHS[c] || GLYPHS[" "]);
  const cols = shapes.reduce((n, s) => n + s[0].length + 1, 0) - 1;
  const dots = [];
  let x = 0;
  shapes.forEach((s) => {
    s.forEach((row, r) => [...row].forEach((ch, c) => { if (ch === "#") dots.push([x + c, r]); }));
    x += s[0].length + 1;
  });
  return (
    <svg className="dots" viewBox={`0 0 ${cols * cell} ${7 * cell}`} style={{ height: size * 7 * 1.55 }} role="img" aria-label={label || text}>
      {dots.map(([cx, cy], i) => (
        <circle key={`${cx}-${cy}`} cx={cx * cell + cell / 2} cy={cy * cell + cell / 2} r={3.2} style={{ "--i": i }} />
      ))}
    </svg>
  );
}
