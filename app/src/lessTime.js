// "Less time today": what the Today page says when a parent takes time away. The PC decides how much really goes:
// the child keeps the time already used and a few minutes to finish up (5, 1 or none, set under Rules).

// The line under the buttons: "Today 30 min less than planned." Nothing while no time was taken away.
export function lessLine(kid, t) {
  const minutes = kid?.lessTodayMinutes ?? 0;
  return minutes > 0 ? t("less_today", { n: t.fmt(minutes) }) : null;
}

// The minutes today's time really dropped by, from the child before and after the PC's answer.
export function takenMinutes(before, after) {
  const limit = (kid) => kid?.today?.limitWithExtraMinutes ?? kid?.limitMinutes ?? 0;
  return Math.max(0, limit(before) - limit(after));
}

// The toast after a tap on "−30 min": what was really taken.
export function takenText(asked, before, after, t) {
  const taken = takenMinutes(before, after);
  const name = after?.name ?? before?.name ?? "";
  if (taken >= asked) return t("t_less", { n: taken, name });
  const keep = after?.wrapUpMinutes ?? 0;
  return keep > 0 ? t("t_less_part", { n: taken, name, keep: t.fmt(keep) }) : t("t_less_all", { n: taken, name });
}

// More time after less time. The PC first gives back what was taken away today, and only what goes beyond that
// is extra time and counts against the day's cap. So what was given is read from the day's time, not from the
// extra time: after −30 a tap on +15 leaves the extra time where it was and makes the day 15 minutes longer.

// The minutes today's time really rose by, from the child before and after the PC's answer. A day of 24 hours
// cannot get longer, and an older PC does not say the day's time: there the extra time that was added counts.
export function givenMinutes(asked, before, after) {
  const day = (kid) => kid?.today?.limitWithExtraMinutes;
  const extra = after?.extraTodayMinutes != null ? Math.max(0, after.extraTodayMinutes - (before?.extraTodayMinutes ?? 0)) : asked;
  if (day(before) == null || day(after) == null || day(after) >= 1440) return extra;
  return Math.max(0, day(after) - day(before));
}

// The toast after a tap on "+30 min": what the day really rose by. The cap of extra time is named only when
// the day rose by less than was asked.
export function givenText(asked, before, after, t) {
  const given = givenMinutes(asked, before, after);
  const name = after?.name ?? before?.name ?? "";
  if (given >= asked) return t("t_extra", { n: asked, name });
  return t("t_extra_part", { n: given, name, cap: t.fmt(after?.extraCapMinutes ?? before?.extraCapMinutes ?? 0) });
}

// Whether a tap on "+15 min" can do anything: extra time is left under the day's cap (an older PC sends none), or
// time that was taken away today can come back.
export function canGiveMore(kid) {
  const cap = kid?.extraCapMinutes;
  return cap == null || (kid.extraTodayMinutes ?? 0) < cap || (kid.lessTodayMinutes ?? 0) > 0;
}

// The toast when the PC took nothing: the day has no limit ("no-limit"), or the child keeps what is left
// ("less-floor", with keepMinutes and leftMinutes). Null for any other answer.
export function keptText(error, reply, name, t) {
  if (error === "no-limit") return t("err_no_limit_less", { name });
  if (error !== "less-floor") return null;
  const left = reply?.leftMinutes ?? 0;
  const keep = reply?.keepMinutes ?? 0;
  return left > 0 && keep > 0 ? t("err_less_floor", { name, left: t.fmt(left), keep: t.fmt(keep) }) : t("err_less_none", { name });
}
