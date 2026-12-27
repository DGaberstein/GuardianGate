// The "now" line on the Today page: what the child does at the PC at this moment, as the PC tells it.
// now: { signedIn, atPc, app }, or nothing (an older PC, or the PC does not know right now): then there is no line.
// app is the name of the app in front, never a window title; it is missing when the parent turned it off.
export function nowText(now, t) {
  if (!now) return null;
  if (!now.signedIn) return t("now_out");
  if (!now.atPc) return t("now_away");
  return now.app ? t("now_app", { app: now.app }) : t("now_here");
}
