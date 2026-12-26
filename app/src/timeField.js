// The choices of the 24-hour bedtime field: every quarter hour, plus the stored value when it is not on a
// quarter (set on the PC or by an older app), so showing a value never changes it.
export const TIMES = Array.from({ length: 96 }, (_, i) => `${String(Math.floor(i / 4)).padStart(2, "0")}:${String((i % 4) * 15).padStart(2, "0")}`);

export function timeChoices(value) {
  return TIMES.includes(value) || !/^([01]\d|2[0-3]):[0-5]\d$/.test(value ?? "") ? TIMES : [...TIMES, value].sort();
}

// "Time a day": quarter hours up to 12 h and "no limit", plus a stored value between the steps (a phone sent
// 100 minutes), so showing it never turns it into 105.
export const MINUTES = [...Array.from({ length: 49 }, (_, i) => i * 15), 1440];

export function minuteChoices(value) {
  return MINUTES.includes(value) || !Number.isInteger(value) || value < 0 || value >= 1440 ? MINUTES : [...MINUTES, value].sort((a, b) => a - b);
}

// A bedtime from 21:00 to 21:00 would never apply (ScheduleText.EqualBedtime on the PC refuses it too).
export const equalBedtime = (d) => !!d.bedtimeOn && d.bedtimeStart === d.bedtimeEnd;
