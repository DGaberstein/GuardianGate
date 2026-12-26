// Dot-matrix drawing shared by the build (headlines are drawn into the HTML) and the browser (numbers that change).
// The 5 by 7 letters are the ones the GuardianGate PC program draws its screen titles with.

export const GLYPHS = {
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
  "%": ["##   ", "##  #", "   # ", "  #  ", " #   ", "#  ##", "   ##"],
  A: [" ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"],
  B: ["#### ", "#   #", "#   #", "#### ", "#   #", "#   #", "#### "],
  C: [" ### ", "#   #", "#    ", "#    ", "#    ", "#   #", " ### "],
  D: ["#### ", "#   #", "#   #", "#   #", "#   #", "#   #", "#### "],
  E: ["#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####"],
  F: ["#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#    "],
  G: [" ### ", "#   #", "#    ", "# ###", "#   #", "#   #", " ####"],
  H: ["#   #", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"],
  I: ["###", " # ", " # ", " # ", " # ", " # ", "###"],
  J: ["  ###", "   # ", "   # ", "   # ", "   # ", "#  # ", " ##  "],
  K: ["#   #", "#  # ", "# #  ", "##   ", "# #  ", "#  # ", "#   #"],
  L: ["#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####"],
  M: ["#   #", "## ##", "# # #", "# # #", "#   #", "#   #", "#   #"],
  N: ["#   #", "#   #", "##  #", "# # #", "#  ##", "#   #", "#   #"],
  O: [" ### ", "#   #", "#   #", "#   #", "#   #", "#   #", " ### "],
  P: ["#### ", "#   #", "#   #", "#### ", "#    ", "#    ", "#    "],
  Q: [" ### ", "#   #", "#   #", "#   #", "# # #", "#  # ", " ## #"],
  R: ["#### ", "#   #", "#   #", "#### ", "# #  ", "#  # ", "#   #"],
  S: [" ####", "#    ", "#    ", " ### ", "    #", "    #", "#### "],
  T: ["#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  "],
  U: ["#   #", "#   #", "#   #", "#   #", "#   #", "#   #", " ### "],
  V: ["#   #", "#   #", "#   #", "#   #", "#   #", " # # ", "  #  "],
  W: ["#   #", "#   #", "#   #", "# # #", "# # #", "# # #", " # # "],
  X: ["#   #", "#   #", " # # ", "  #  ", " # # ", "#   #", "#   #"],
  Y: ["#   #", "#   #", " # # ", "  #  ", "  #  ", "  #  ", "  #  "],
  Z: ["#####", "    #", "   # ", "  #  ", " #   ", "#    ", "#####"],
  "Ä": [" # # ", "     ", " ### ", "#   #", "#####", "#   #", "#   #"],
  "Ö": [" # # ", "     ", " ### ", "#   #", "#   #", "#   #", " ### "],
  "Ü": [" # # ", "     ", "#   #", "#   #", "#   #", "#   #", " ### "],
  ".": [" ", " ", " ", " ", " ", " ", "#"],
  ",": ["  ", "  ", "  ", "  ", " #", " #", "# "],
  "?": [" ### ", "#   #", "    #", "   # ", "  #  ", "     ", "  #  "],
  "!": ["#", "#", "#", "#", "#", " ", "#"],
  "'": ["#", "#", " ", " ", " ", " ", " "],
  "(": [" #", "# ", "# ", "# ", "# ", "# ", " #"],
  ")": ["# ", " #", " #", " #", " #", " #", "# "],
  "/": ["    #", "    #", "   # ", "  #  ", " #   ", "#    ", "#    "],
  "&": [" ##  ", "#  # ", "# #  ", " #   ", "# # #", "#  # ", " ## #"],
};

// The shield from the app icon: "#" is a dot, "." is the tick cut out of it.
export const SHIELD = [
  "        #        ", "    #########    ", "  #############  ", "  #############  ", "  ##########.##  ", "  #########.###  ",
  "  ########..###  ", "  ##..###..####  ", "   ##..#..####   ", "   ###...#####   ", "    ###.#####    ", "    #########    ",
  "     #######     ", "       ###       ", "        #        ",
];

export const shieldSvg = (cls = "shield") => rowsSvg(SHIELD.map((row) => row.replace(/\./g, " ")), cls, 3.7);

// 9 by 9 pictures: a link, a lock, a key, and the small signs on buttons.
export const ICONS = {
  down: ["    #    ", "    #    ", "    #    ", " #  #  # ", "  # # #  ", "   ###   ", "    #    ", "         ", "#########"],
  up: ["    #    ", "   ###   ", "  # # #  ", " #  #  # ", "    #    ", "    #    ", "    #    ", "    #    ", "    #    "],
  right: ["         ", "     #   ", "      #  ", "       # ", "#########", "       # ", "      #  ", "     #   ", "         "],
  play: ["  #      ", "  ##     ", "  ###    ", "  ####   ", "  #####  ", "  ####   ", "  ###    ", "  ##     ", "  #      "],
  mail: ["         ", "#########", "##     ##", "# #   # #", "#  # #  #", "#   #   #", "#       #", "#########", "         "],
  menu: ["         ", "#########", "         ", "         ", "#########", "         ", "         ", "#########", "         "],
  close: ["         ", " #     # ", "  #   #  ", "   # #   ", "    #    ", "   # #   ", "  #   #  ", " #     # ", "         "],
  phone: ["  #####  ", "  #   #  ", "  #   #  ", "  #   #  ", "  #   #  ", "  #   #  ", "  #####  ", "  # # #  ", "  #####  "],
  link: ["         ", " ##   ## ", "#  # #  #", "#  ###  #", " ##   ## ", "         ", "  #####  ", "         ", "         "],
  lock: ["    #    ", "   ###   ", "  #   #  ", "  #   #  ", " ####### ", " ### ### ", " ####### ", " ####### ", "         "],
  key: ["  ###    ", " #   #   ", " #   #   ", "  ###    ", "   # #   ", "   #  #  ", "   # # # ", "   #  #  ", "         "],
};

const CELL = 10;

function glyph(ch) {
  const g = GLYPHS[ch] || GLYPHS[ch.toUpperCase()];
  if (!g) throw new Error(`No dot letter for "${ch}"`);
  return g;
}

// Seven rows of "#" and " " for one word, letters one column apart.
export function wordRows(word) {
  const letters = [...word].flatMap((ch) => (GLYPHS[ch] ? [ch] : [...ch.toUpperCase()])).map(glyph);
  return Array.from({ length: 7 }, (_, y) => letters.map((g) => g[y]).join(" "));
}

export function rowsSvg(rows, cls = "", radius = 3.3) {
  const w = Math.max(...rows.map((r) => r.length));
  let dots = "";
  rows.forEach((row, y) => [...row].forEach((ch, x) => {
    if (ch === "#") dots += `<circle cx="${x * CELL + CELL / 2}" cy="${y * CELL + CELL / 2}" r="${radius}"/>`;
  }));
  return `<svg class="${cls}" viewBox="0 0 ${w * CELL} ${rows.length * CELL}" preserveAspectRatio="xMinYMid meet" aria-hidden="true" focusable="false">${dots}</svg>`;
}

// A line of text as dot words that wrap like words do. Screen readers get the text from the caller, not from here.
export function dotText(text, radius = 3.3) {
  return text.split(/\s+/).filter(Boolean).map((w) => rowsSvg(wordRows(w), "dw", radius)).join("");
}

// Headlines are drawn in capitals. The small "h" and "m" are only for times like 1h05m.
export const dotTitle = (text, radius = 3.3) => dotText(text.toUpperCase(), radius);

// A dot progress bar: `lit` of `count` dots are on. The last `back` of the lit ones are marked as about to go out.
export function barDots(count, lit, back = 0) {
  let out = "";
  for (let i = 0; i < count; i++) out += `<i${i < lit ? ` class="on${i >= lit - back ? " back" : ""}"` : ""}></i>`;
  return out;
}
