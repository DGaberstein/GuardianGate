// The page a browser sees at the relay's address. It shows that the relay is up and what it does,
// and nothing about any family. No scripts, no outside fonts or images.

const TEXT = {
  en: {
    lang: "en",
    title: "GuardianGate relay",
    status: "Running",
    lead: "This relay connects a parent's phone with the family PC. Both only make outgoing connections, so nothing has to be opened on the home network.",
    facts: [
      ["Pairing", "A phone joins with a 6-digit code from the PC. The code works once, for 10 minutes, with 5 tries."],
      ["Encrypted, not kept", "Messages between phone and PC are end-to-end encrypted: the relay hands them over without being able to read them, and does not store them."],
      ["Little to keep", "The relay keeps only scrambled access keys, the names of paired phones and when the PC was last online."],
    ],
    footer: "Parents: open the GuardianGate app on your phone.",
    open: "Open the parent app",
    source: "Source code",
  },
  de: {
    lang: "de",
    title: "GuardianGate-Relay",
    status: "Läuft",
    lead: "Dieses Relay verbindet das Handy der Eltern mit dem Familien-PC. Beide bauen nur ausgehende Verbindungen auf, im Heimnetz muss nichts geöffnet werden.",
    facts: [
      ["Kopplung", "Ein Handy verbindet sich mit einem 6-stelligen Code vom PC. Der Code gilt einmal, 10 Minuten lang, mit 5 Versuchen."],
      ["Verschlüsselt, nicht gespeichert", "Nachrichten zwischen Handy und PC sind Ende-zu-Ende-verschlüsselt: Das Relay reicht sie weiter, ohne sie lesen zu können, und speichert sie nicht."],
      ["Wenig gespeichert", "Das Relay speichert nur unlesbar gemachte Zugangsschlüssel, die Namen gekoppelter Handys und wann der PC zuletzt online war."],
    ],
    footer: "Eltern: Öffne die GuardianGate-App auf deinem Handy.",
    open: "Eltern-App öffnen",
    source: "Quellcode",
  },
};

const ICONS = [
  // link
  '<path d="M10 14a4 4 0 0 0 5.66 0l3-3a4 4 0 0 0-5.66-5.66l-1 1"/><path d="M14 10a4 4 0 0 0-5.66 0l-3 3a4 4 0 0 0 5.66 5.66l1-1"/>',
  // arrows
  '<path d="M4 8h13l-3-3"/><path d="M20 16H7l3 3"/>',
  // key
  '<circle cx="8" cy="15" r="4"/><path d="M11 12l8-8"/><path d="M16 7l2 2"/>',
];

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
        <svg viewBox="0 0 24 24" aria-hidden="true">${ICONS[i]}</svg>
        <div><h2>${escape(h)}</h2><p>${escape(p)}</p></div>
      </li>`)
    .join("");

  return `<!doctype html>
<html lang="${t.lang}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<title>${escape(t.title)}</title>
<style>
  :root {
    color-scheme: light dark;
    --paper: oklch(97% .012 85); --card: oklch(99% .006 85); --line: oklch(87% .02 85);
    --ink: oklch(26% .03 160); --soft: oklch(45% .025 160);
    --forest: oklch(43% .085 160); --moss: oklch(91% .045 150); --tang: oklch(70% .16 50);
    --bg: oklch(92% .02 85);
    --display: "Fraunces", Georgia, "Times New Roman", serif;
    --body: "Atkinson Hyperlegible", "Segoe UI", system-ui, sans-serif;
  }
  @media (prefers-color-scheme: dark) {
    :root {
      --paper: oklch(21% .02 160); --card: oklch(24% .022 160); --line: oklch(34% .025 160);
      --ink: oklch(93% .015 85); --soft: oklch(72% .02 120);
      --forest: oklch(70% .11 155); --moss: oklch(32% .05 155); --tang: oklch(72% .15 50);
      --bg: oklch(15% .02 160);
    }
  }
  * { box-sizing: border-box; }
  body {
    margin: 0; min-height: 100vh; display: grid; place-items: center; padding: 24px;
    font: 16px/1.55 var(--body); color: var(--ink);
    background:
      radial-gradient(1200px 600px at 15% -10%, color-mix(in oklch, var(--tang) 14%, transparent), transparent 60%),
      radial-gradient(900px 500px at 110% 110%, color-mix(in oklch, var(--forest) 16%, transparent), transparent 60%),
      var(--bg);
  }
  main {
    width: min(560px, 100%); background: var(--card); border: 1px solid var(--line); border-radius: 22px;
    padding: 36px 34px 28px; box-shadow: 0 1px 0 var(--line), 0 24px 60px -30px oklch(20% .03 160 / .35);
  }
  header { display: flex; align-items: center; gap: 14px; }
  .mark { width: 46px; height: 46px; flex: none; }
  h1 { font: 700 28px/1.15 var(--display); margin: 0; letter-spacing: -.01em; }
  .pill {
    display: inline-flex; align-items: center; gap: 8px; margin-top: 18px; padding: 6px 14px 6px 12px;
    border-radius: 999px; background: var(--moss); color: var(--forest); font-weight: 700; font-size: 14px;
  }
  .dot { width: 9px; height: 9px; border-radius: 50%; background: var(--forest); position: relative; }
  .dot::after {
    content: ""; position: absolute; inset: -4px; border-radius: 50%; border: 2px solid var(--forest);
    opacity: 0; animation: ping 2.4s cubic-bezier(.22,1,.36,1) infinite;
  }
  @keyframes ping { 0% { transform: scale(.5); opacity: .7; } 80%, 100% { transform: scale(1.6); opacity: 0; } }
  @media (prefers-reduced-motion: reduce) { .dot::after { animation: none; } }
  .lead { color: var(--soft); margin: 18px 0 8px; }
  ul { list-style: none; margin: 22px 0 0; padding: 0; display: grid; gap: 16px; }
  li { display: grid; grid-template-columns: 38px 1fr; gap: 14px; align-items: start; }
  li svg {
    width: 38px; height: 38px; padding: 8px; border-radius: 11px; background: var(--paper);
    border: 1px solid var(--line); fill: none; stroke: var(--tang); stroke-width: 1.8; stroke-linecap: round; stroke-linejoin: round;
  }
  h2 { font: 700 16px/1.3 var(--body); margin: 2px 0 2px; }
  li p { margin: 0; color: var(--soft); font-size: 15px; }
  footer {
    margin-top: 26px; padding-top: 18px; border-top: 1px solid var(--line);
    display: flex; flex-wrap: wrap; justify-content: space-between; gap: 8px 16px; color: var(--soft); font-size: 14px;
  }
  .open {
    display: block; margin-top: 24px; padding: 14px; border-radius: 14px; text-align: center; text-decoration: none;
    background: var(--forest); color: var(--card); font-weight: 700;
  }
  a { color: var(--forest); font-weight: 700; text-decoration-thickness: 1px; text-underline-offset: 3px; }
  @media (max-width: 480px) { main { padding: 28px 22px 22px; } h1 { font-size: 24px; } }
</style>
</head>
<body>
<main>
  <header>
    <svg class="mark" viewBox="0 0 48 48" aria-hidden="true">
      <path d="M24 4 7 10v12c0 11 7.3 18.6 17 22 9.7-3.4 17-11 17-22V10L24 4Z" fill="var(--forest)"/>
      <path d="M16.5 24.5 22 30l10-11" fill="none" stroke="var(--card)" stroke-width="3.4" stroke-linecap="round" stroke-linejoin="round"/>
    </svg>
    <h1>${escape(t.title)}</h1>
  </header>
  <div class="pill" role="status"><span class="dot"></span>${escape(t.status)}</div>
  <p class="lead">${escape(t.lead)}</p>
  <ul>${facts}
  </ul>
  <a class="open" href="/app/">${escape(t.open)}</a>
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
