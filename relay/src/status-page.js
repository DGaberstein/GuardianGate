// The page a browser sees at the relay's address, in the dot-matrix look. It shows that the relay is up and what it does,
// and nothing about any family. No scripts, no outside fonts or images.

const TEXT = {
  en: {
    lang: "en",
    title: "GuardianGate relay",
    big: "RELAY",
    status: "Running",
    lead: "This relay connects a parent's phone with the family PC. Both only make outgoing connections, so nothing has to be opened on the home network.",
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

// Dot-matrix drawing, all inline (the page may load nothing): 5 by 7 letters, 9 by 9 icons and the dotted shield.
const GLYPHS = {
  R: ["#### ", "#   #", "#   #", "#### ", "# #  ", "#  # ", "#   #"],
  E: ["#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####"],
  L: ["#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####"],
  A: [" ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"],
  Y: ["#   #", "#   #", " # # ", "  #  ", "  #  ", "  #  ", "  #  "],
};
const SHIELD = [
  "        #        ", "    #########    ", "  #############  ", "  #############  ", "  ##########.##  ", "  #########.###  ",
  "  ########..###  ", "  ##..###..####  ", "   ##..#..####   ", "   ###...#####   ", "    ###.#####    ", "    #########    ",
  "     #######     ", "       ###       ", "        #        ",
];
const ICONS = [
  ["         ", " ##   ## ", "#  # #  #", "#  ###  #", " ##   ## ", "         ", "  #####  ", "         ", "         "], // link
  ["    #    ", "   ###   ", "  #   #  ", "  #   #  ", " ####### ", " ### ### ", " #######", " ####### ", "         "], // lock
  ["  ###    ", " #   #   ", " #   #   ", "  ###    ", "   # #   ", "   #  #  ", "   # # # ", "   #  #  ", "         "], // key
];

function dotsSvg(rows, cell, r, cls) {
  const h = rows.length, w = Math.max(...rows.map((x) => x.length));
  let c = "";
  rows.forEach((row, y) => [...row].forEach((ch, x) => { if (ch === "#") c += `<circle cx="${x * cell + cell / 2}" cy="${y * cell + cell / 2}" r="${r}"/>`; }));
  return `<svg class="${cls}" viewBox="0 0 ${w * cell} ${h * cell}" aria-hidden="true">${c}</svg>`;
}

function dotWord(word) {
  const rows = Array.from({ length: 7 }, (_, y) => [...word].map((ch) => (GLYPHS[ch] || GLYPHS.L)[y]).join(" "));
  return dotsSvg(rows, 10, 3.4, "word");
}

export function pickLanguage(acceptLanguage) {
  const first = (acceptLanguage || "").split(",")[0].trim().toLowerCase();
  return first.startsWith("de") ? "de" : "en";
}

const escape = (s) => s.replace(/[&<>"]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);

export function statusPage(language) {
  const t = TEXT[language] || TEXT.en;
  const facts = t.facts
    .map(([h, p], i) => `
      <li>
        <span class="icon">${dotsSvg(ICONS[i], 2, 0.8, "ic")}</span>
        <div><h2>${escape(h)}</h2><p>${escape(p)}</p></div>
      </li>`)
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
  :root { color-scheme: dark; --bg:#060607; --surface:#111113; --raised:#1d1d20; --line:rgba(255,255,255,.08); --line2:rgba(255,255,255,.18);
    --ink:#f2f2f2; --soft:#96969c; --accent:#a076ff; --mono: ui-monospace, "Cascadia Mono", Consolas, monospace;
    --body: system-ui, "Segoe UI", sans-serif; --ease: cubic-bezier(.22,1,.36,1); }
  * { box-sizing: border-box; }
  body { margin: 0; min-height: 100vh; display: grid; place-items: center; padding: 28px 18px; font: 15.5px/1.55 var(--body); color: var(--ink);
    background: radial-gradient(circle, rgba(255,255,255,.07) 1px, transparent 1.4px) 0 0/22px 22px, var(--bg); }
  /* a soft purple spot of brighter dots behind the card */
  body::before { content: ""; position: fixed; inset: 0; pointer-events: none;
    background: radial-gradient(circle, var(--accent) 1.3px, transparent 1.8px) 0 0/22px 22px;
    -webkit-mask: radial-gradient(40% 45% at 50% 30%, rgba(0,0,0,.55), transparent 70%); mask: radial-gradient(40% 45% at 50% 30%, rgba(0,0,0,.55), transparent 70%); }
  main { position: relative; width: min(580px, 100%); background: var(--surface); border: 1px solid var(--line); border-radius: 22px; padding: 30px 30px 24px;
    animation: rise .5s var(--ease) both; }
  @keyframes rise { from { opacity: 0; transform: translateY(10px); } to { opacity: 1; transform: none; } }
  header { display: flex; align-items: center; gap: 16px; }
  .shield { width: 54px; height: 54px; flex: none; fill: #fff; padding: 6px; border-radius: 14px; background: #0b0b0d; border: 1px solid var(--line2);
    filter: drop-shadow(0 0 10px rgba(160,118,255,.35)); }
  .brand { font: 700 12px/1 var(--mono); letter-spacing: .14em; text-transform: uppercase; color: var(--soft); margin-bottom: 8px; }
  .word { display: block; height: 38px; width: auto; fill: #fff; filter: drop-shadow(0 0 3px rgba(255,255,255,.55)); }
  .word circle { animation: lit .45s var(--ease) both; }
  ${Array.from({ length: 5 }, (_, i) => `.word circle:nth-child(5n+${i + 1}){animation-delay:${i * 40}ms}`).join("")}
  @keyframes lit { from { opacity: 0; } to { opacity: 1; } }
  .pill { display: inline-flex; align-items: center; gap: 9px; margin-top: 20px; padding: 7px 13px; border-radius: 10px; background: var(--raised);
    border: 1px solid var(--line2); font: 700 11.5px/1 var(--mono); letter-spacing: .08em; text-transform: uppercase; }
  .dot { width: 8px; height: 8px; border-radius: 50%; background: var(--accent); box-shadow: 0 0 8px var(--accent); position: relative; }
  .dot::after { content: ""; position: absolute; inset: -4px; border-radius: 50%; border: 1.5px solid var(--accent); opacity: 0; animation: ping 2.4s var(--ease) infinite; }
  @keyframes ping { 0% { transform: scale(.5); opacity: .7; } 80%, 100% { transform: scale(1.7); opacity: 0; } }
  .lead { color: var(--soft); margin: 16px 0 6px; }
  ul { list-style: none; margin: 20px 0 0; padding: 4px 16px; display: grid; background: #0c0c0e; border: 1px solid var(--line); border-radius: 18px; }
  li { display: grid; grid-template-columns: 40px 1fr; gap: 14px; align-items: start; padding: 14px 0; border-bottom: 1px solid var(--line); transition: background .2s; }
  li:last-child { border-bottom: 0; }
  .icon { width: 40px; height: 40px; display: grid; place-items: center; border-radius: 12px; background: var(--raised); border: 1px solid var(--line); transition: border-color .2s, box-shadow .2s; }
  .ic { width: 20px; height: 20px; fill: var(--accent); }
  li:hover .icon { border-color: rgba(160,118,255,.6); box-shadow: 0 0 14px -4px var(--accent); }
  h2 { font: 700 12.5px/1.3 var(--mono); letter-spacing: .08em; text-transform: uppercase; margin: 3px 0 4px; }
  li p { margin: 0; color: var(--soft); font-size: 14.5px; }
  .actions { display: grid; grid-template-columns: 1.4fr 1fr; gap: 10px; margin-top: 22px; }
  .btn { display: block; padding: 14px; border-radius: 12px; text-align: center; text-decoration: none; font: 700 12.5px/1.2 var(--mono); letter-spacing: .08em; text-transform: uppercase;
    transition: transform .18s var(--ease), background .2s, box-shadow .2s; }
  .btn.main { background: var(--ink); color: var(--bg); }
  .btn.main:hover { background: #fff; box-shadow: 0 0 0 3px rgba(255,255,255,.12); }
  .btn.alt { background: var(--raised); color: var(--ink); box-shadow: inset 0 0 0 1px var(--line); }
  .btn.alt:hover { box-shadow: inset 0 0 0 1px var(--line2); }
  .btn:active { transform: scale(.97); }
  .btn:focus-visible, a:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }
  footer { margin-top: 22px; padding-top: 16px; border-top: 1px solid var(--line); display: flex; flex-wrap: wrap; justify-content: space-between; gap: 8px 16px; color: var(--soft); font-size: 13.5px; }
  footer a { color: var(--accent); font: 700 12px/1.6 var(--mono); letter-spacing: .06em; text-transform: uppercase; text-decoration: none; }
  footer a:hover { color: #c4a8ff; }
  @media (max-width: 480px) { main { padding: 24px 20px 20px; } .word { height: 30px; } .actions { grid-template-columns: 1fr; } }
  @media (prefers-reduced-motion: reduce) { *, *::after { animation: none !important; transition: none !important; } }
</style>
</head>
<body>
<main>
  <header>
    ${dotsSvg(SHIELD, 4, 1.45, "shield")}
    <div><div class="brand">GuardianGate</div>${dotWord(t.big)}</div>
  </header>
  <h1 style="position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0)">${escape(t.title)}</h1>
  <div class="pill" role="status"><span class="dot"></span>${escape(t.status)}</div>
  <p class="lead">${escape(t.lead)}</p>
  <ul>${facts}
  </ul>
  <div class="actions">
    <a class="btn main" href="/app/">${escape(t.open)}</a>
    <a class="btn alt" href="/app/#demo">${escape(t.demo)}</a>
  </div>
  <footer>
    <span>${escape(t.footer)}</span>
    <a href="https://github.com/DGaberstein/GuardianGate">${escape(t.source)}</a>
  </footer>
</main>
</body>
</html>`;
}
// Locked down: the page loads nothing from anywhere and cannot be framed.
export const STATUS_PAGE_HEADERS = {
  "content-type": "text/html; charset=utf-8",
  "content-security-policy": "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'",
  "x-content-type-options": "nosniff",
  "referrer-policy": "no-referrer",
  "cache-control": "public, max-age=300",
  vary: "Accept, Accept-Language",
};
