import { useState, useEffect, useRef, useMemo } from "react";
import AddChild from "./AddChild.jsx";
import { ChildAsk, ParentRequest, MAX_ASKS_PER_DAY } from "./MoreTime.jsx";
import Report from "./Report.jsx";
import { INITIAL_CHILDREN, PCS } from "./data.js";
import { LANGS, detectLang, makeT } from "./i18n.js";
import { useTheme } from "./theme.js";
import { APP_BUILD } from "./version.js";
import Dots, { dotTime } from "./Dots.jsx";
import Hero from "./Hero.jsx";
import TabIcon from "./TabIcon.jsx";

const TABS = ["today", "rules", "web", "report", "family"];
const pcName = (id) => PCS.find((p) => p.id === id)?.name ?? id;

function Switch({ label, on, onChange }) {
  return <button className="switch" role="switch" aria-checked={on} aria-label={label} onClick={() => onChange(!on)} />;
}

function Row({ title, hint, children }) {
  return (
    <li>
      <div><b>{title}</b><small>{hint}</small></div>
      {children}
    </li>
  );
}

function Choice({ value, onChange, options }) {
  return (
    <div className="seg" role="group">
      {options.map(([id, text]) => (
        <button key={id} aria-pressed={value === id} onClick={() => onChange(id)}>{text}</button>
      ))}
    </div>
  );
}

export default function App() {
  const [themePref, setThemePref] = useTheme();
  const [langPref, setLangPref] = useState(() => localStorage.getItem("gg.lang") || "auto");
  const lang = detectLang(langPref);
  const t = useMemo(() => makeT(lang), [lang]);
  useEffect(() => {
    document.documentElement.lang = lang;
    localStorage.setItem("gg.lang", langPref);
  }, [lang, langPref]);

  const [tab, setTab] = useState("today");
  const [cloud, setCloud] = useState(false);
  const [children, setChildren] = useState(INITIAL_CHILDREN);
  const [activeId, setActiveId] = useState(INITIAL_CHILDREN[0].id);
  const [adding, setAdding] = useState(false);
  const [locked, setLocked] = useState({});
  const [shot, setShot] = useState(false);
  const [toast, setToast] = useState("");
  const [reqs, setReqs] = useState({});
  const [asked, setAsked] = useState({});
  const [grew, setGrew] = useState(0);
  const [sw, setSw] = useState({
    bedtime: true, homework: true, installs: false,
    adult: true, gambling: true, safesearch: true, browsers: true,
    tamper: true, limits: true, weekly: true,
  });
  const timer = useRef();
  const flip = (k) => (v) => setSw((s) => ({ ...s, [k]: v }));
  useEffect(() => () => clearTimeout(timer.current), []);

  const say = (text) => {
    setToast(text);
    clearTimeout(timer.current);
    timer.current = setTimeout(() => setToast(""), 2800);
  };

  const kid = children.find((c) => c.id === activeId) ?? children[0];
  const used = kid.links.reduce((sum, l) => sum + l.used, 0);
  const rest = Math.max(kid.limit - used, 0);
  const pct = Math.min((used / kid.limit) * 100, 100);
  const isLocked = !!locked[kid.id];
  const hour = new Date().getHours();
  const greet = hour < 12 ? "greet_morning" : hour < 18 ? "greet_afternoon" : "greet_evening";
  const pcsText = (links) => t.tp("pcs", links.length);

  const patchKid = (patch) => setChildren((list) => list.map((c) => (c.id === kid.id ? { ...c, ...patch } : c)));

  const req = reqs[kid.id];
  const pendingAny = Object.values(reqs).some((r) => r?.status === "pending");
  const setReq = (value) => setReqs((r) => ({ ...r, [kid.id]: value }));
  const sendAsk = ({ minutes, reason, note }) => {
    setReq({ status: "pending", minutes, reason, note });
    setAsked((a) => ({ ...a, [kid.id]: (a[kid.id] || 0) + 1 }));
    say(t("toast_asked", { name: kid.name }));
  };
  const give = (n) => {
    patchKid({ limit: kid.limit + n });
    setReq({ ...req, status: "approved", given: n });
    setGrew((g) => g + 1);
    say(t("toast_gave", { n, name: kid.name }));
  };
  const deny = () => {
    setReq({ ...req, status: "denied" });
    say(t("toast_denied"));
  };

  const requestShot = () => {
    say(t("toast_shot", { name: kid.name }));
    setShot(true);
    setTimeout(() => setShot(false), 4000);
  };

  const added = (child) => {
    setChildren((list) => [...list, child]);
    setActiveId(child.id);
    setAdding(false);
    setTab("today");
    say(t("toast_added", { name: child.name, pcs: pcsText(child.links) }));
  };

  return (
    <>
      <section>
        <p className="label">{t("phoneLabel")} · {APP_BUILD}</p>
        <div className="phone">
          <div className="screen">
            {adding ? (
              <AddChild t={t} onDone={added} onCancel={() => setAdding(false)} />
            ) : (
              <>
                {tab === "today" && (
                  <div className="view on">
                    <div className="top">
                      <span className="hello">{t(greet)}</span>
                      <button className={"conn" + (cloud ? " cloud" : "")} onClick={() => setCloud(!cloud)} title={t("conn_title")}>
                        {cloud ? t("conn_cloud") : t("conn_home")}
                      </button>
                    </div>
                    <div className="chips">
                      {children.map((c) => (
                        <button key={c.id} className="chip" aria-pressed={c.id === kid.id} onClick={() => setActiveId(c.id)}>{c.name}</button>
                      ))}
                      <button className="chip" onClick={() => setAdding(true)}>{t("addChildChip")}</button>
                    </div>
                    <ParentRequest t={t} name={kid.name} req={req} onGive={give} onDeny={deny} />
                    <div className="kid">
                      <div className="avatar" style={{ background: kid.color }}>{kid.name[0]}</div>
                      <div><h1>{kid.name}</h1><small>{used > 0 ? t("online") : t("noActivity")}</small></div>
                    </div>
                    <Hero key={kid.id + grew} pill={t("timeLeftCap")} left={rest} used={used} limit={kid.limit} label={t.fmt(rest)} low={rest <= 10}
                      caption={t("usageLine", { used: t.fmt(used), limit: t.fmt(kid.limit), pcs: pcsText(kid.links) })}
                      stats={[{ value: t.fmt(used), label: t("statUsed") }, { value: t.fmt(kid.limit), label: t("statLimit") }, { value: String(kid.links.length), label: t("statPcs") }]} />
                    <div className="actions">
                      <button className={"btn" + (isLocked ? " locked" : "")} onClick={() => { setLocked({ ...locked, [kid.id]: !isLocked }); say(isLocked ? t("toast_unlocked") : t("toast_locked", { name: kid.name })); }}>
                        {isLocked ? t("unlockPcs") : t("lockPcs")}
                      </button>
                      <button className="btn alt" onClick={() => { patchKid({ limit: kid.limit + 30 }); say(t("toast_extra", { name: kid.name })); }}>{t("plus30")}</button>
                    </div>
                    <h2>{t("timeWent")}</h2>
                    <p className="sub">{t("timeWentSub")}</p>
                    <ul className="list">
                      {kid.links.map((l) => (
                        <Row key={l.pc} title={pcName(l.pc)} hint={t("accountHint", { account: l.account })}>
                          <span className="tag">{t.fmt(l.used)}</span>
                        </Row>
                      ))}
                    </ul>
                    <button className="btn alt" style={{ width: "100%", marginTop: 18 }} onClick={requestShot}>{t("askShot")}</button>
                  </div>
                )}

                {tab === "report" && (
                  <Report t={t} lang={lang} kid={kid} weekly={sw.weekly} onWeekly={flip("weekly")} onTest={() => say(t("toast_report"))} />
                )}

                {tab === "rules" && (
                  <div className="view on">
                    <h1 style={{ marginBottom: 14 }}>{t("rulesTitle", { name: kid.name })}</h1>
                    <h2>{t("dailyTime")}</h2>
                    <p className="sub">{t("dailyLine", { limit: t.fmt(kid.limit) })}</p>
                    <ul className="list">
                      <Row title={t("bedtime")} hint={t("bedtimeHint")}><Switch label={t("bedtime")} on={sw.bedtime} onChange={flip("bedtime")} /></Row>
                      <Row title={t("homework")} hint={t("homeworkHint")}><Switch label={t("homework")} on={sw.homework} onChange={flip("homework")} /></Row>
                      <Row title={t("installs")} hint={t("installsHint")}><Switch label={t("installs")} on={sw.installs} onChange={flip("installs")} /></Row>
                    </ul>
                  </div>
                )}

                {tab === "web" && (
                  <div className="view on">
                    <h1 style={{ marginBottom: 14 }}>{t("webTitle")}</h1>
                    <p className="sub">{t("webSub")}</p>
                    <ul className="list">
                      <Row title={t("adult")} hint={t("byCategory")}><Switch label={t("adult")} on={sw.adult} onChange={flip("adult")} /></Row>
                      <Row title={t("gambling")} hint={t("byCategory")}><Switch label={t("gambling")} on={sw.gambling} onChange={flip("gambling")} /></Row>
                      <Row title={t("safesearch")} hint={t("safesearchHint")}><Switch label={t("safesearch")} on={sw.safesearch} onChange={flip("safesearch")} /></Row>
                      <Row title={t("browsers")} hint={t("browsersHint")}><Switch label={t("browsers")} on={sw.browsers} onChange={flip("browsers")} /></Row>
                    </ul>
                  </div>
                )}

                {tab === "family" && (
                  <div className="view on">
                    <h1 style={{ marginBottom: 14 }}>{t("familyTitle")}</h1>
                    <ul className="list">
                      <Row title={t("you")} hint={t("youHint")}><span className="tag">{t("admin")}</span></Row>
                      {children.map((c) => (
                        <Row key={c.id} title={c.name} hint={c.links.map((l) => t("linkedAs", { pc: pcName(l.pc), account: l.account })).join(", ")}>
                          <span className="tag warn">{t("child")}</span>
                        </Row>
                      ))}
                    </ul>
                    <button className="btn" style={{ width: "100%", marginTop: 18 }} onClick={() => setAdding(true)}>{t("addAChild")}</button>
                    <button className="btn alt" style={{ width: "100%", marginTop: 10 }} onClick={() => say(t("toast_code"))}>{t("addParent")}</button>
                    <h2 style={{ marginTop: 18 }}>{t("alerts")}</h2>
                    <ul className="list">
                      <Row title={t("tamper")} hint={t("tamperHint")}><Switch label={t("tamper")} on={sw.tamper} onChange={flip("tamper")} /></Row>
                      <Row title={t("limitReached")} hint={t("limitReachedHint")}><Switch label={t("limitReached")} on={sw.limits} onChange={flip("limits")} /></Row>
                    </ul>
                    <h2 style={{ marginTop: 18 }}>{t("appearance")}</h2>
                    <p className="sub" style={{ marginBottom: 0 }}>{t("language")}</p>
                    <Choice value={langPref} onChange={setLangPref} options={[["auto", t("langAuto")], ...Object.entries(LANGS)]} />
                  </div>
                )}
              </>
            )}
          </div>
          {!adding && (
            <nav className="nav">
              {TABS.map((id) => (
                <button key={id} aria-current={tab === id ? "true" : undefined} onClick={() => setTab(id)}>
                  <TabIcon id={id} /><span>{t("tab_" + id)}</span>{id === "today" && pendingAny && tab !== "today" && <i className="dot" aria-hidden="true" />}
                </button>
              ))}
            </nav>
          )}
        </div>
      </section>

      <section className="pc">
        <p className="label">{t("pcLabel", { name: kid.name })}</p>
        <div className="win">
          <div className="winbar"><span>GuardianGate</span><span>{t("pcBar")}</span></div>
          <div className="winbody">
            <h1>{t("pcHello", { name: kid.name })}</h1>
            <p style={{ color: "var(--soft)", margin: 0 }}>{t("pcIntro", { pcs: kid.links.map((l) => pcName(l.pc)).join(t("and")) })}</p>
            <div className="time pctime">
              <p className="cap">{t("timeLeftCap")}</p>
              <div className="big"><Dots text={dotTime(rest)} label={t.fmt(rest)} size={8} /></div>
              <div className="bar"><i style={{ width: Math.max(0, 100 - pct) + "%" }} /></div>
              <p>{t("usageLine", { used: t.fmt(used), limit: t.fmt(kid.limit), pcs: pcsText(kid.links) })}</p>
            </div>
            {!isLocked && (
              <ChildAsk
                t={t}
                req={req}
                asksLeft={MAX_ASKS_PER_DAY - (asked[kid.id] || 0)}
                onSend={sendAsk}
                onWithdraw={() => setReq(undefined)}
                onDismiss={() => setReq(undefined)}
              />
            )}
            <div className="pcgrid">
              <div><h3>{t("pcRules")}</h3><ul><li>{t("pcRule1")}</li><li>{t("pcRule2")}</li><li>{t("pcRule3")}</li></ul></div>
              <div><h3>{t("pcCan")}</h3><ul><li>{t("pcCan1")}</li><li>{t("pcCan2")}</li><li>{t("pcCan3")}</li></ul></div>
            </div>
            {shot && <div className="notice"><b>{t("shotNoticeA")}</b>{t("shotNoticeB")}</div>}
            {isLocked && <div className="lockpc"><h2>{t("lockedTitle")}</h2><p>{t("lockedMsg")}</p></div>}
          </div>
        </div>
      </section>

      {toast && (
        <div role="status" style={{ position: "fixed", bottom: 28, left: "50%", transform: "translateX(-50%)", background: "var(--raised)", color: "var(--ink)", border: "1px solid var(--line2)", padding: "12px 20px", borderRadius: 99, fontSize: 14, zIndex: 9 }}>
          {toast}
        </div>
      )}
    </>
  );
}
