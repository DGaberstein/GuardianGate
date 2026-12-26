// How long the app waits before it says why the PC does not answer, and how old numbers are marked.

export const WAIT_MS = 10000;

// The text key while there is no answer yet: first a plain "waiting", after 10 seconds the likely reason.
// pc: the app inside the program on the PC, where the answer comes from GuardianGate on the same PC.
export function waitText(msSinceStart, status, pc = false) {
  if (msSinceStart < WAIT_MS) return "waiting";
  if (pc) return "wait_pc";
  return status === "offline" ? "wait_off" : "wait_pcoff";
}

// Numbers on the page are fresh only while the PC is reachable.
export const isStale = (status) => status !== "online" && status !== "home";

// "14:02" for a time today, "1.5. 20:30" for an earlier day; null when there was never an answer.
export function ageLabel(lastSeen, now = Date.now()) {
  if (lastSeen == null) return null;
  const d = new Date(lastSeen);
  const n = new Date(now);
  const two = (v) => String(v).padStart(2, "0");
  const time = `${two(d.getHours())}:${two(d.getMinutes())}`;
  const sameDay = d.getFullYear() === n.getFullYear() && d.getMonth() === n.getMonth() && d.getDate() === n.getDate();
  return sameDay ? time : `${d.getDate()}.${d.getMonth() + 1}. ${time}`;
}
