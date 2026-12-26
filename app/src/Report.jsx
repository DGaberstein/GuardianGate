import Dots, { Bar, barDots, dotTime } from "./Dots.jsx";
import { useState, useMemo } from "react";
import { makeWeek, demoWeekStart } from "./data.js";
import { State, Switch, Title } from "./Live.jsx";

const DAY = 86400000;
const sum = (list, pick) => list.reduce((s, x) => s + pick(x), 0);
// How many dots a day's column and an app's bar have.
const COLUMN = 10, APP_BAR = 16;

export default function Report({ t, lang, kid, weekly, onWeekly, onTest }) {
  const [week, setWeek] = useState(0);
  const cur = useMemo(() => makeWeek(kid.name, kid.limit, week), [kid.name, kid.limit, week]);
  const prev = useMemo(() => makeWeek(kid.name, kid.limit, week + 1), [kid.name, kid.limit, week]);

  const start = demoWeekStart() - week * 7 * DAY; // the sample week ends today
  const dayName = new Intl.DateTimeFormat(lang, { weekday: "short", timeZone: "UTC" });
  const dayLong = new Intl.DateTimeFormat(lang, { weekday: "long", timeZone: "UTC" });
  const dateFmt = new Intl.DateTimeFormat(lang, { day: "numeric", month: "short", timeZone: "UTC" });
  const range = `${dateFmt.format(start)} \u2013 ${dateFmt.format(start + 6 * DAY)}`;

  const { days, apps, total } = cur;
  const avg = Math.round(total / 7);
  const delta = prev.total ? Math.round(((total - prev.total) / prev.total) * 100) : 0;
  const max = Math.max(...days.map((d) => Math.max(d.used, d.cap)));
  const busiest = days.reduce((best, d, i) => (d.used > days[best].used ? i : best), 0);
  const bedNights = days.filter((d) => d.bedtimeOk).length;
  const limitDays = days.filter((d) => d.used >= d.cap).length;
  const asked = sum(days, (d) => d.asked);
  const given = sum(days, (d) => d.approved);
  const blocks = sum(days, (d) => d.webBlocks);
  const tamper = sum(days, (d) => d.tamper);
  const topApp = apps[0].minutes || 1;

  const vs = delta === 0 ? t("rep_vs_same") : delta > 0 ? t("rep_vs_up", { n: delta }) : t("rep_vs_down", { n: Math.abs(delta) });

  return (
    <div className="page">
      <Title text={t("rep_title")} />
      <p className="fine">{t("rep_for", { name: kid.name, range })}</p>
      <div className="seg" role="group" aria-label={t("rep_title")}>
        <button aria-pressed={week === 0} onClick={() => setWeek(0)}>{t("rep_w0")}</button>
        <button aria-pressed={week === 1} onClick={() => setWeek(1)}>{t("rep_w1")}</button>
      </div>

      <div className="panel screen">
        <p className="lbl">{t("rep_total")}</p>
        <Dots text={dotTime(total)} label={t.fmt(total)} className="big big-s" />
        <p className="hero-line">{t("rep_avg", { time: t.fmt(avg) })}</p>
        {week === 0 && <p className="hero-line">{vs}</p>}
      </div>

      {/* each day a column of dots; the lit ones are the time used, purple on a day that reached its limit */}
      <h2 className="lbl">{t("rep_days")}</h2>
      <div className="panel chart" role="img" aria-label={t("rep_days") + ": " + days.map((d, i) => t("rep_day_aria", { day: dayLong.format(start + i * DAY), used: t.fmt(d.used), limit: t.fmt(d.cap) })).join(", ")}>
        {days.map((d, i) => (
          <div key={i} className="col">
            <div className="plot">
              <Bar lit={barDots(d.used / max, COLUMN)} count={COLUMN} back={d.used >= d.cap} />
              <b className="capline" style={{ bottom: (d.cap / max) * 100 + "%" }} />
            </div>
            <small>{dayName.format(start + i * DAY)}</small>
            <small className="val">{Math.floor(d.used / 60)}:{String(d.used % 60).padStart(2, "0")}</small>
          </div>
        ))}
      </div>
      <p className="fine"><b className="capline inline" /> {t("rep_limit_mark")}</p>

      <h2 className="lbl">{t("rep_apps")}</h2>
      <ul className="panel rows">
        {apps.map((a) => (
          <li key={a.app}>
            <div>
              <b>{a.app}</b>
              <Bar lit={barDots(a.minutes / topApp, APP_BAR)} count={APP_BAR} />
            </div>
            <span className="pill">{t.fmt(a.minutes)}</span>
          </li>
        ))}
      </ul>

      <h2 className="lbl">{t("rep_habits")}</h2>
      <ul className="panel rows">
        <li><div><b>{t("rep_bedtime")}</b></div><State kind={bedNights < 5 ? "bed" : "ok"}>{t("rep_bedtime_val", { n: bedNights })}</State></li>
        <li><div><b>{t("rep_asks")}</b></div><State>{t("rep_asks_val", { asked, given })}</State></li>
        <li><div><b>{t("rep_web")}</b></div><State kind={blocks > 0 ? "bed" : "ok"}>{t("rep_web_val", { n: blocks })}</State></li>
        <li><div><b>{t("rep_tamper")}</b></div><State kind={tamper > 0 ? "up" : "ok"}>{tamper ? tamper : t("rep_none")}</State></li>
      </ul>

      <h2 className="lbl">{t("rep_best")}</h2>
      <ul className="highlights">
        <li>{t("rep_hl_busy", { day: dayLong.format(start + busiest * DAY), time: t.fmt(days[busiest].used) })}</li>
        <li>{t("rep_hl_bed", { n: bedNights })}</li>
        <li>{t("rep_hl_over", { n: limitDays })}</li>
      </ul>

      <ul className="panel rows">
        <li>
          <div><b>{t("rep_weekly")}</b><small>{t("rep_weekly_hint")}</small></div>
          <Switch label={t("rep_weekly")} on={weekly} onChange={onWeekly} />
        </li>
      </ul>
      <button className="btn wide" onClick={onTest}>{t("rep_send_test")}</button>
      <p className="fine">{t("rep_demo")}</p>
    </div>
  );
}
