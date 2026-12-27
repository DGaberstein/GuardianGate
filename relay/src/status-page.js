// The page a browser sees at the relay's address. It shows that the relay is up and what it does, and nothing about
// any family. Its look is the one look of the product (design/gg.css, carried here by design.js): the dot grid, a
// dot word, the status plate, the buttons, and the website's sphere of dots between phone, relay and PC, as its still
// picture. No scripts, no images, and no fonts but the two the relay serves itself.
import { DESIGN_CSS } from "./design.js";
import { sphereSvg } from "../../app/src/sphereModel.js";

const TEXT = {
  en: {
    lang: "en",
    title: "GuardianGate relay",
    big: "RELAY",
    status: "Running",
    lead: "This relay connects a parent's phone with the family PC. Both only make outgoing connections, so nothing has to be opened on the home network.",
    // the sphere of dots, in the website's words (its Connection page)
    orb: "The phone sends an encrypted message to the relay. The relay passes it on to the PC and cannot read it.",
    places: { phone: "Phone", relay: "Relay", pc: "PC" },
    facts: [
      ["Pairing", "A phone joins by scanning a QR code on the PC, or with its 8-character code. It works once, for 10 minutes."],
      ["Encrypted, not kept", "Messages between phone and PC are end-to-end encrypted with a key only that phone and the PC have. The relay passes them on without being able to read them, and does not store them."],
      ["Little to keep", "The relay keeps only scrambled access keys, the names of paired phones and when the PC was last online."],
    ],
    footer: "Parents: open the GuardianGate app on your phone.",
    open: "Open the parent app",
    demo: "See the demo",
    source: "Source code",
  },
  de: {
    lang: "de",
    title: "GuardianGate-Relay",
    big: "RELAY",
    status: "Läuft",
    lead: "Dieses Relay verbindet das Handy der Eltern mit dem Familien-PC. Beide bauen nur ausgehende Verbindungen auf, im Heimnetz muss nichts geöffnet werden.",
    orb: "Das Handy schickt eine verschlüsselte Nachricht an das Relay. Das Relay reicht sie an den PC weiter und kann sie nicht lesen.",
    places: { phone: "Handy", relay: "Relay", pc: "PC" },
    facts: [
      ["Kopplung", "Ein Handy verbindet sich, indem es einen QR-Code am PC scannt, oder mit dessen 8-stelligem Code. Er gilt einmal, 10 Minuten lang."],
      ["Verschlüsselt, nicht gespeichert", "Nachrichten zwischen Handy und PC sind Ende-zu-Ende-verschlüsselt, mit einem Schlüssel, den nur dieses Handy und der PC haben. Das Relay reicht sie weiter, ohne sie lesen zu können, und speichert sie nicht."],
      ["Wenig gespeichert", "Das Relay speichert nur unlesbar gemachte Zugangsschlüssel, die Namen gekoppelter Handys und wann der PC zuletzt online war."],
    ],
    footer: "Eltern: Öffne die GuardianGate-App auf deinem Handy.",
    open: "Eltern-App öffnen",
    demo: "Demo ansehen",
    source: "Quellcode",
  },
};

// Dot-matrix drawing, all inline, as the website draws it (design/website, dots.js): 5 by 7 letters, 9 by 9 signs
// and the dotted shield, ten units to a dot.
const GLYPHS = {
  R: ["#### ", "#   #", "#   #", "#### ", "# #  ", "#  # ", "#   #"],
  E: ["#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####"],
  L: ["#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####"],
  A: [" ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"],
  Y: ["#   #", "#   #", " # # ", "  #  ", "  #  ", "  #  ", "  #  "],
};
// "#" is a dot, "." is the tick cut out of the shield.
const SHIELD = [
  "        #        ", "    #########    ", "  #############  ", "  #############  ", "  ##########.##  ", "  #########.###  ",
  "  ########..###  ", "  ##..###..####  ", "   ##..#..####   ", "   ###...#####   ", "    ###.#####    ", "    #########    ",
  "     #######     ", "       ###       ", "        #        ",
];
const SIGNS = {
  link: ["         ", " ##   ## ", "#  # #  #", "#  ###  #", " ##   ## ", "         ", "  #####  ", "         ", "         "],
  lock: ["    #    ", "   ###   ", "  #   #  ", "  #   #  ", " ####### ", " ### ### ", " ####### ", " ####### ", "         "],
  key: ["  ###    ", " #   #   ", " #   #   ", "  ###    ", "   # #   ", "   #  #  ", "   # # # ", "   #  #  ", "         "],
  phone: ["  #####  ", "  #   #  ", "  #   #  ", "  #   #  ", "  #   #  ", "  #   #  ", "  #####  ", "  # # #  ", "  #####  "],
  play: ["  #      ", "  ##     ", "  ###    ", "  ####   ", "  #####  ", "  ####   ", "  ###    ", "  ##     ", "  #      "],
};
// The sign of each fact, in the order of the facts.
const FACT_SIGNS = [SIGNS.link, SIGNS.lock, SIGNS.key];

const CELL = 10;

function dotsSvg(rows, cls, radius = 3.3) {
  const w = Math.max(...rows.map((row) => row.length));
  let dots = "";
  rows.forEach((row, y) => [...row].forEach((ch, x) => {
    if (ch === "#") dots += `<circle cx="${x * CELL + CELL / 2}" cy="${y * CELL + CELL / 2}" r="${radius}"/>`;
  }));
  return `<svg class="${cls}" viewBox="0 0 ${w * CELL} ${rows.length * CELL}" preserveAspectRatio="xMinYMid meet" aria-hidden="true" focusable="false">${dots}</svg>`;
}

// One word as one drawing, letters one column apart.
function dotWord(word) {
  return dotsSvg(Array.from({ length: 7 }, (_, y) => [...word].map((ch) => (GLYPHS[ch] || GLYPHS.L)[y]).join(" ")), "dw");
}

export function pickLanguage(acceptLanguage) {
  const first = (acceptLanguage || "").split(",")[0].trim().toLowerCase();
  return first.startsWith("de") ? "de" : "en";
}

const escape = (s) => s.replace(/[&<>"]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);

// The two fonts of the look. The relay serves them with the parent app, under /app/fonts/; a font on the device
// is used first, and without either the page shows the device's own fonts.
const FONTS = [["Atkinson Hyperlegible Next", "atkinson-next-latin"], ["Atkinson Hyperlegible Mono", "atkinson-mono-latin"]]
  .map(([family, file]) => `@font-face { font-family: "${family}"; src: local("${family}"), url(/app/fonts/${file}.woff2) format("woff2"); font-weight: 200 800; font-style: normal; font-display: swap; }`)
  .join("\n");

// Where the parts of this page stand. Every colour, font, edge and movement comes from the look above it.
const LAYOUT = `body { display: grid; place-items: center; padding: 28px 18px; }
main { display: grid; gap: 26px; width: min(600px, 100%); }
.head { display: flex; align-items: center; gap: 20px; }
.head .shield { flex: none; width: clamp(48px, 8vw, 68px); }
.head .lbl { margin-bottom: 10px; }
.state { justify-self: start; margin: 0; }
.lead, .fine { max-width: none; }
.orb { justify-self: center; max-width: 360px; }
.facts li { display: grid; grid-template-columns: 27px minmax(0, 1fr); gap: 16px; padding: 18px 0; }
.facts .bi { width: 27px; height: 27px; }
.facts h2 { margin-bottom: 4px; font-size: var(--t-lg); line-height: 1.25; }
.facts p { color: var(--text); }
.foot { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 8px 24px; }
@media (max-width: 480px) { .actions .btn { flex: 1 1 100%; } }`;

export function statusPage(language) {
  const t = TEXT[language] || TEXT.en;
  const facts = t.facts
    .map(([h, p], i) => `
    <li>${dotsSvg(FACT_SIGNS[i], "bi")}<div><h2>${escape(h)}</h2><p>${escape(p)}</p></div></li>`)
    .join("");

  return `<!doctype html>
<html lang="${t.lang}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<meta name="theme-color" content="#060607">
<title>${escape(t.title)}</title>
<style>
${FONTS}
${DESIGN_CSS}
${LAYOUT}
</style>
</head>
<body>
<main>
  <header class="head">
    ${dotsSvg(SHIELD, "shield", 3.7)}
    <div>
      <p class="lbl">GuardianGate</p>
      <h1 class="dh dh-xl"><span class="vh">${escape(t.title)}</span><span class="dots">${dotWord(t.big)}</span></h1>
    </div>
  </header>
  <p class="state st-ok" role="status"><span class="led"></span>${escape(t.status)}</p>
  <p class="lead">${escape(t.lead)}</p>
  <div class="orb" role="img" aria-label="${escape(t.orb)}">${sphereSvg(true)}${["phone", "relay", "pc"].map((n) => `<span class="orb-tag orb-tag-${n}">${escape(t.places[n])}</span>`).join("")}</div>
  <ul class="ruled facts">${facts}
  </ul>
  <div class="actions">
    <a class="btn btn-main" href="/app/">${dotsSvg(SIGNS.phone, "bi")}${escape(t.open)}</a>
    <a class="btn" href="/app/#demo">${dotsSvg(SIGNS.play, "bi")}${escape(t.demo)}</a>
  </div>
  <footer class="foot">
    <p class="fine">${escape(t.footer)}</p>
    <p class="fine"><a href="https://github.com/DGaberstein/GuardianGate">${escape(t.source)}</a></p>
  </footer>
</main>
</body>
</html>`;
}
// Locked down: the page loads nothing but its fonts, and those only from the relay itself. It cannot be framed.
export const STATUS_PAGE_HEADERS = {
  "content-type": "text/html; charset=utf-8",
  "content-security-policy": "default-src 'none'; style-src 'unsafe-inline'; font-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'",
  "x-content-type-options": "nosniff",
  "referrer-policy": "no-referrer",
  "cache-control": "public, max-age=300",
  vary: "Accept, Accept-Language",
};
