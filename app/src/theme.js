import { useEffect } from "react";

// The app has one look: dark, like the PC screens. Kept as a hook so the screens that call it need no change.
export function useTheme() {
  useEffect(() => { document.documentElement.dataset.theme = "dark"; }, []);
  return ["dark", () => {}, "dark"];
}
