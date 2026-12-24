import Dots, { dotTime } from "./Dots.jsx";
import { useState, useMemo } from "react";
import { makeWeek } from "./data.js";

const WEEK0_START = Date.UTC(2026, 10, 2); // Monday 2 Nov 2026, the last full week
const DAY = 86400000;
const sum = (list, pick) => list.reduce((s, x) => s + pick(x), 0);

export default function Report({ t, lang, kid, weekly, onWeekly, onTest }) {
  const [week, setWeek] = useState(0);
  const cur = useMemo(() => makeWeek(kid.name, kid.limit, week), [kid.name, kid.limit, week]);
  const prev = useMemo(() => makeWeek(kid.name, kid.limit, week + 1), [kid.name, kid.limit, week]);

  const start = WEEK0_START - week * 7 * DAY;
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
    <div className="view on report">
      <h1 style={{ marginBottom: 4 }}>{t("rep_title")}</h1>
      <p className="sub">{t("rep_for", { name: kid.name, range })}</p>
      <div className="seg" role="group" aria-label={t("rep_title")}>
        <button aria-pressed={week === 0} onClick={() => setWeek(0)}>{t("rep_w0")}</button>
        <button aria-pressed={week === 1} onClick={() => setWeek(1)}>{t("rep_w1")}</button>
      </div>

      <div className="time" style={{ marginTop: 14 }}>
        <p>{t("rep_total")}</p>
        <div className="big"><Dots text={dotTime(total)} label={t.fmt(total)} size={6} /></div>
        <p>{t("rep_avg", { time: t.fmt(avg) })}</p>
        {week === 0 && <p className={"delta " + (delta > 0 ? "up" : "down")}>{vs}</p>}
      </div>

      <h2>{t("rep_days")}</h2>
      <div className="chart" role="img" aria-label={t("rep_days") + ": " + days.map((d, i) => t("rep_day_aria", { day: dayLong.format(start + i * DAY), used: t.fmt(d.used), limit: t.fmt(d.cap) })).join(", ")}>
        {days.map((d, i) => (
          <div key={i} className="col">
            <div className="plot">
              <i className={"colbar" + (d.used >= d.cap ? " hit" : "")} style={{ height: (d.used / max) * 100 + "%" }} />
              <b className="capline" style={{ bottom: (d.cap / max) * 100 + "%" }} />
            </div>
            <small>{dayName.format(start + i * DAY)}</small>
            <small className="val">{Math.floor(d.used / 60)}:{String(d.used % 60).padStart(2, "0")}</small>
          </div>
        ))}
      </div>
      <p className="legend"><b className="capline inline" /> {t("rep_limit_mark")}</p>

      <h2>{t("rep_apps")}</h2>
      <ul className="list apps">
        {apps.map((a) => (
          <li key={a.app}>
            <div style={{ flex: 1 }}>
              <b>{a.app}</b>
              <span className="appbar"><i style={{ width: (a.minutes / topApp) * 100 + "%" }} /></span>
            </div>
            <span className="tag">{t.fmt(a.minutes)}</span>
          </li>
        ))}
      </ul>

      <h2 style={{ marginTop: 18 }}>{t("rep_habits")}</h2>
      <ul className="list">
        <li><div><b>{t("rep_bedtime")}</b></div><span className={"tag" + (bedNights < 5 ? " warn" : "")}>{t("rep_bedtime_val", { n: bedNights })}</span></li>
        <li><div><b>{t("rep_asks")}</b></div><span className="tag">{t("rep_asks_val", { asked, given })}</span></li>
        <li><div><b>{t("rep_web")}</b></div><span className={"tag" + (blocks > 0 ? " warn" : "")}>{t("rep_web_val", { n: blocks })}</span></li>
        <li><div><b>{t("rep_tamper")}</b></div><span className={"tag" + (tamper > 0 ? " bad" : "")}>{tamper ? tamper : t("rep_none")}</span></li>
      </ul>

      <h2 style={{ marginTop: 18 }}>{t("rep_best")}</h2>
      <ul className="highlights">
        <li>{t("rep_hl_busy", { day: dayLong.format(start + busiest * DAY), time: t.fmt(days[busiest].used) })}</li>
        <li>{t("rep_hl_bed", { n: bedNights })}</li>
        <li>{t("rep_hl_over", { n: limitDays })}</li>
      </ul>

      <ul className="list" style={{ marginTop: 18 }}>
        <li>
          <div><b>{t("rep_weekly")}</b><small>{t("rep_weekly_hint")}</small></div>
          <button className="switch" role="switch" aria-checked={weekly} aria-label={t("rep_weekly")} onClick={() => onWeekly(!weekly)} />
        </li>
      </ul>
      <button className="btn alt" style={{ width: "100%", marginTop: 12 }} onClick={onTest}>{t("rep_send_test")}</button>
      <p className="sub" style={{ marginTop: 14, fontSize: 13 }}>{t("rep_demo")}</p>
    </div>
  );
}
