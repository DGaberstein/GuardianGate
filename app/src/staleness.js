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

// The status the page keeps after the connection said (kind, lastSeen). While the PC is reached the same way as
// before, it is the one the page already has, so nothing is drawn again: the time in it is only shown once the PC
// is no longer reached, and that is a new status with the time of then.
export const nextStatus = (old, kind, lastSeen) => (old.kind === kind && !isStale(kind) ? old : { kind, lastSeen });

// "14:02" for a time today; for an earlier day the date as the language writes it ("1.5. 20:30", "01/05 20:30").
// Times are always 24-hour, like the bedtime fields. null when there was never an answer.
export function ageLabel(lastSeen, now = Date.now(), lang = undefined) {
  if (lastSeen == null) return null;
  const d = new Date(lastSeen);
  const n = new Date(now);
  const time = new Intl.DateTimeFormat(lang, { hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(d);
  const sameDay = d.getFullYear() === n.getFullYear() && d.getMonth() === n.getMonth() && d.getDate() === n.getDate();
  return sameDay ? time : `${new Intl.DateTimeFormat(lang, { day: "numeric", month: "numeric" }).format(d)} ${time}`;
}
