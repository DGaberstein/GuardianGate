import { ICONS } from "./tabIcons.js";
import { DotRows } from "./DotWords.jsx";

// A menu icon: the dots of its 9 by 9 grid, drawn as every dot of the look is.
export default function TabIcon({ id }) {
  return <DotRows rows={ICONS[id] || ICONS.today} className="tabicon" />;
}
