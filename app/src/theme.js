import { useEffect, useState } from "react";

const query = () => window.matchMedia("(prefers-color-scheme: dark)");

// Follows the device setting unless the parent picked light or dark by hand.
export function useTheme() {
  const [pref, setPref] = useState(() => localStorage.getItem("gg.theme") || "auto");
  const [systemDark, setSystemDark] = useState(() => query().matches);

  useEffect(() => {
    const mq = query();
    const on = (e) => setSystemDark(e.matches);
    mq.addEventListener("change", on);
    return () => mq.removeEventListener("change", on);
  }, []);

  const resolved = pref === "auto" ? (systemDark ? "dark" : "light") : pref;

  useEffect(() => {
    document.documentElement.dataset.theme = resolved;
    localStorage.setItem("gg.theme", pref);
  }, [pref, resolved]);

  return [pref, setPref, resolved];
}
