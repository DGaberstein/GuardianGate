// The choices of the 24-hour bedtime field: every quarter hour, plus the stored value when it is not on a
// quarter (set on the PC or by an older app), so showing a value never changes it.
export const TIMES = Array.from({ length: 96 }, (_, i) => `${String(Math.floor(i / 4)).padStart(2, "0")}:${String((i % 4) * 15).padStart(2, "0")}`);

export function timeChoices(value) {
  return TIMES.includes(value) || !/^([01]\d|2[0-3]):[0-5]\d$/.test(value ?? "") ? TIMES : [...TIMES, value].sort();
}
