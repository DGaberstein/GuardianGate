// Dot icons for the menu (in the spirit of "Doticons"): each one a 9 by 9 grid of dots.
const ICONS = {
  today: ["   ###   ", " ##   ## ", " #  #  # ", "#   #   #", "#   ##  #", "#     # #", " #     # ", " ##   ## ", "   ###   "],
  rules: ["         ", " ####### ", "     #   ", " ####### ", "   #     ", " ####### ", "       # ", " ####### ", "         "],
  web: ["   ###   ", " ## # ## ", " #  #  # ", "#########", "#   #   #", "#########", " #  #  # ", " ## # ## ", "   ###   "],
  report: ["       # ", "       # ", "   #   # ", "   #   # ", "   # # # ", " # # # # ", " # # # # ", " # # # # ", "         "],
  phones: ["  #####  ", "  #   #  ", "  #   #  ", "  #   #  ", "  #   #  ", "  #   #  ", "  # # #  ", "  #####  ", "         "],
  protection: ["   ###   ", " ##   ## ", " #     # ", " #   # # ", " # # #  #", " #  #  # ", "  #   #  ", "   # #   ", "    #    "],
  family: ["         ", " ##   ## ", "#  # #  #", " ##   ## ", "         ", " ##   ## ", "#  # #  #", "#  # #  #", "         "],
};

export default function TabIcon({ id }) {
  const rows = ICONS[id] || ICONS.today;
  return (
    <svg className="tabicon" viewBox="0 0 18 18" aria-hidden="true">
      {rows.flatMap((row, y) => [...row].map((c, x) => c === "#" ? <circle key={`${x}-${y}`} cx={x * 2 + 1} cy={y * 2 + 1} r=".78" /> : null))}
    </svg>
  );
}
