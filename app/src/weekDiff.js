// The week page sends only the days the parent changed, so a day changed meanwhile on another phone or on the PC
// is not overwritten with what this page loaded earlier.

// What the PC needs for one day.
export const dayRule = (d) => ({ limitMinutes: d.limitMinutes, bedtimeOn: d.bedtimeOn, bedtimeStart: d.bedtimeStart, bedtimeEnd: d.bedtimeEnd });

const same = (a, b) => a != null && b != null && JSON.stringify(dayRule(a)) === JSON.stringify(dayRule(b));

// before and after: { monday: {...}, ... }. The days of after that differ from before, ready to send.
export function changedDays(before, after) {
  const out = {};
  for (const [name, day] of Object.entries(after)) if (!same(before?.[name], day)) out[name] = dayRule(day);
  return out;
}
