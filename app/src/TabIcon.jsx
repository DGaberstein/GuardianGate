// Line icons for the menu, drawn in the text colour.
const PATHS = {
  today: "M12 7v5l3 2M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0Z",
  rules: "M4 7h10M18 7h2M4 17h4M12 17h8M16 5v4M10 15v4",
  web: "M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0ZM3.6 9h16.8M3.6 15h16.8M12 3c2.5 2.6 3.8 5.6 3.8 9s-1.3 6.4-3.8 9c-2.5-2.6-3.8-5.6-3.8-9S9.5 5.6 12 3Z",
  report: "M5 20V11M10 20V5M15 20v-7M20 20V9",
  family: "M9 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7ZM3 20c.6-3.4 3-5.5 6-5.5s5.4 2.1 6 5.5M16.5 11a3 3 0 1 0 0-6M17.5 14.6c1.9.6 3.1 2.4 3.5 5.4",
};

export default function TabIcon({ id }) {
  return (
    <svg className="tabicon" viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
      <path d={PATHS[id] || PATHS.today} />
    </svg>
  );
}
