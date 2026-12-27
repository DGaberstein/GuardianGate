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

// The toast when the PC took nothing: the day has no limit ("no-limit"), or the child keeps what is left
// ("less-floor", with keepMinutes and leftMinutes). Null for any other answer.
export function keptText(error, reply, name, t) {
  if (error === "no-limit") return t("err_no_limit_less", { name });
  if (error !== "less-floor") return null;
  const left = reply?.leftMinutes ?? 0;
  const keep = reply?.keepMinutes ?? 0;
  return left > 0 && keep > 0 ? t("err_less_floor", { name, left: t.fmt(left), keep: t.fmt(keep) }) : t("err_less_none", { name });
}
