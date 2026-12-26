export const PRESETS = [
  { id: "young", limit: 120 },
  { id: "mid", limit: 180 },
  { id: "teen", limit: 270 },
];

export const PCS = [
  {
    id: "laptop",
    name: "Mia-Laptop",
    accounts: [
      { name: "Parent", sid: "S-1-5-21-4410-1001", type: "Administrator", parent: true },
      { name: "Mia", sid: "S-1-5-21-4410-1004", type: "Standard" },
      { name: "Guest", sid: "S-1-5-21-4410-1008", type: "Standard" },
    ],
  },
  {
    id: "desktop",
    name: "Family-Desktop",
    accounts: [
      { name: "Parent", sid: "S-1-5-21-7721-1001", type: "Administrator", parent: true },
      { name: "Gamer", sid: "S-1-5-21-7721-1003", type: "Administrator" },
      { name: "Kids", sid: "S-1-5-21-7721-1005", type: "Standard" },
    ],
  },
];

export const INITIAL_CHILDREN = [
  {
    id: "mia",
    name: "Mia",
    color: "var(--glow-violet)",
    limit: 270,
    links: [
      { pc: "laptop", account: "Mia", used: 100 },
      { pc: "desktop", account: "Kids", used: 65 },
    ],
  },
];

export const COLORS = ["var(--glow-violet)", "var(--glow-teal)", "var(--glow-blue)", "var(--glow-pink)"];

// Example data for the preview only. The real report will come from the PC's usage log.
const hash = (s) => [...s].reduce((a, c) => (a * 31 + c.charCodeAt(0)) >>> 0, 7);
const rnd = (seed) => {
  const x = Math.sin(seed) * 10000;
  return x - Math.floor(x);
};

const APPS = [["Minecraft", 0.38], ["Browser", 0.2], ["Roblox", 0.17], ["YouTube", 0.15], ["Discord", 0.1]];

export function makeWeek(name, limit, weekIdx) {
  const base = hash(name) + weekIdx * 101;
  const days = Array.from({ length: 7 }, (_, i) => {
    const cap = limit + (i >= 5 ? 60 : 0);
    const used = Math.min(Math.round((cap * (0.45 + 0.6 * rnd(base + i * 7.3))) / 5) * 5, cap);
    const asked = Math.floor(rnd(base + i * 2.3) * 2.2);
    return {
      used,
      cap,
      bedtimeOk: rnd(base + i * 3.1) > 0.18,
      webBlocks: Math.floor(rnd(base + i * 5.7) * 3.2),
      asked,
      approved: Math.min(asked, Math.floor(asked * rnd(base + i * 4.1) * 1.3)),
      tamper: i === 3 && rnd(base) > 0.8 ? 1 : 0,
    };
  });
  const total = days.reduce((s, d) => s + d.used, 0);
  const weights = APPS.map(([, w], i) => w * (0.8 + 0.4 * rnd(base + i * 11)));
  const wsum = weights.reduce((a, b) => a + b, 0);
  const apps = APPS.map(([app], i) => ({ app, minutes: Math.round((total * weights[i]) / wsum) })).sort((a, b) => b.minutes - a.minutes);
  return { days, apps, total };
}

// The first of the 7 demo days: the report always ends today, so the sample never looks out of date.
// Dates are midnight UTC of the local calendar day (the report formats them with timeZone UTC).
export function demoWeekStart(now = Date.now()) {
  const d = new Date(now);
  return Date.UTC(d.getFullYear(), d.getMonth(), d.getDate()) - 6 * 86400000;
}
