import { useState, useEffect, useRef, useMemo } from "react";
import AddChild from "./AddChild.jsx";
import { ChildAsk, ParentRequest, MAX_ASKS_PER_DAY } from "./MoreTime.jsx";
import Report from "./Report.jsx";
import { INITIAL_CHILDREN, PCS } from "./data.js";
import { LANGS, detectLang, makeT } from "./i18n.js";
import { useTheme } from "./theme.js";
import { APP_BUILD } from "./version.js";
import Dots, { Bar, barDots, dotTime } from "./Dots.jsx";
import DotWords, { Shield, Sign } from "./DotWords.jsx";
import Hero from "./Hero.jsx";
import TabIcon from "./TabIcon.jsx";
import { Switch, Row, Choice, State, Title } from "./Live.jsx";

const TABS = ["today", "rules", "web", "report", "family"];
const pcName = (id) => PCS.find((p) => p.id === id)?.name ?? id;
// The dots of the time bar in the child's window.
const BAR = 24;

// The demo ("#demo", linked from the pairing screen): the parent's phone and the child's PC side by side, with
// sample data. It is made of the same parts as the real app, in the same look.
export default function App() {
  useTheme();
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
  const [toast, setToast] = useState("");
  const [reqs, setReqs] = useState({});
  const [asked, setAsked] = useState({});
  const [sw, setSw] = useState({
    bedtime: true, installs: false,
    adult: true, safesearch: true, browsers: true,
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
  const isLocked = !!locked[kid.id];
  const pcsText = (links) => t.tp("pcs", links.length);
  const usage = t("usageLine", { used: t.fmt(used), limit: t.fmt(kid.limit), pcs: pcsText(kid.links) });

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
    say(t("toast_gave", { n, name: kid.name }));
  };
  const deny = () => {
    setReq({ ...req, status: "denied" });
    say(t("toast_denied"));
  };

  const added = (child) => {
    setChildren((list) => [...list, child]);
    setActiveId(child.id);
    setAdding(false);
    setTab("today");
    say(t("toast_added", { name: child.name, pcs: pcsText(child.links) }));
  };

  return (
    <main className="demo">
      <section className="demo-phone">
        <p className="lbl">{t("phoneLabel")} · {APP_BUILD}</p>
        <div className="handy">
          <div className="ph">
            <div className="ph-main">
              {!adding && (
                <header className="ph-top">
                  <div className="ph-kids">
                    {children.map((c) => (
                      <button key={c.id} className="chip" aria-pressed={c.id === kid.id} onClick={() => setActiveId(c.id)}>{c.name}</button>
                    ))}
                    <button className="chip" onClick={() => setAdding(true)}>{t("addChildChip")}</button>
                  </div>
                  <button className={"ph-online" + (cloud ? " off" : "")} onClick={() => setCloud(!cloud)} title={t("conn_title")}>
                    <i className="led" aria-hidden="true" />{cloud ? t("conn_cloud") : t("conn_home")}
                  </button>
                </header>
              )}
              <div className="ph-body">
                {adding ? (
                  <AddChild t={t} onDone={added} onCancel={() => setAdding(false)} />
                ) : (
                  <>
                    {tab === "today" && (
                      <div className="page">
                        <ParentRequest t={t} name={kid.name} req={req} onGive={give} onDeny={deny} />
                        <Hero pill={t("timeLeftCap")} left={rest} limit={kid.limit} label={t.fmt(rest)} low={rest <= 10} caption={usage}
                          stats={[{ value: t.fmt(used), label: t("statUsed") }, { value: t.fmt(kid.limit), label: t("statLimit") }, { value: String(kid.links.length), label: t("statPcs") }]} />
                        <State kind={used > 0 ? "ok" : undefined}>{used > 0 ? t("online") : t("noActivity")}</State>
                        <div className="actions">
                          <button className="btn btn-main grow" onClick={() => { setLocked({ ...locked, [kid.id]: !isLocked }); say(isLocked ? t("toast_unlocked") : t("toast_locked", { name: kid.name })); }}>
                            <Sign name={isLocked ? "key" : "lock"} />{isLocked ? t("unlockPcs") : t("lockPcs")}
                          </button>
                          <button className="btn" onClick={() => { patchKid({ limit: kid.limit + 30 }); say(t("toast_extra", { name: kid.name })); }}>{t("plus30")}</button>
                        </div>
                        <h2 className="lbl">{t("timeWent")}</h2>
                        <p className="fine">{t("timeWentSub")}</p>
                        <ul className="panel rows">
                          {kid.links.map((l) => (
                            <Row key={l.pc} title={pcName(l.pc)} hint={t("accountHint", { account: l.account })}>
                              <span className="pill">{t.fmt(l.used)}</span>
                            </Row>
                          ))}
                        </ul>
                      </div>
                    )}

                    {tab === "report" && (
                      <Report t={t} lang={lang} kid={kid} weekly={sw.weekly} onWeekly={flip("weekly")} onTest={() => say(t("toast_report"))} />
                    )}

                    {tab === "rules" && (
                      <div className="page">
                        <Title text={t("rulesTitle", { name: kid.name })} />
                        <h2 className="lbl">{t("dailyTime")}</h2>
                        <p className="fine">{t("dailyLine", { limit: t.fmt(kid.limit) })}</p>
                        <ul className="panel rows">
                          <Row title={t("bedtime")} hint={t("bedtimeHint")}><Switch label={t("bedtime")} on={sw.bedtime} onChange={flip("bedtime")} /></Row>
                          <Row title={t("installs")} hint={t("installsHint")}><Switch label={t("installs")} on={sw.installs} onChange={flip("installs")} /></Row>
                        </ul>
                      </div>
                    )}

                    {tab === "web" && (
                      <div className="page">
                        <Title text={t("webTitle")} />
                        <p className="fine">{t("webSub")}</p>
                        <ul className="panel rows">
                          <Row title={t("adult")} hint={t("byCategory")}><Switch label={t("adult")} on={sw.adult} onChange={flip("adult")} /></Row>
                          <Row title={t("safesearch")} hint={t("safesearchHint")}><Switch label={t("safesearch")} on={sw.safesearch} onChange={flip("safesearch")} /></Row>
                          <Row title={t("browsers")} hint={t("browsersHint")}><Switch label={t("browsers")} on={sw.browsers} onChange={flip("browsers")} /></Row>
                        </ul>
                      </div>
                    )}

                    {tab === "family" && (
                      <div className="page">
                        <Title text={t("familyTitle")} />
                        <ul className="panel rows">
                          <Row title={t("you")} hint={t("youHint")}><span className="pill">{t("admin")}</span></Row>
                          {children.map((c) => (
                            <Row key={c.id} title={c.name} hint={c.links.map((l) => t("linkedAs", { pc: pcName(l.pc), account: l.account })).join(", ")}>
                              <span className="pill">{t("child")}</span>
                            </Row>
                          ))}
                        </ul>
                        <button className="btn btn-main wide" onClick={() => setAdding(true)}>{t("addAChild")}</button>
                        <button className="btn wide" onClick={() => say(t("toast_code"))}>{t("addParent")}</button>
                        <h2 className="lbl">{t("alerts")}</h2>
                        <ul className="panel rows">
                          <Row title={t("tamper")} hint={t("tamperHint")}><Switch label={t("tamper")} on={sw.tamper} onChange={flip("tamper")} /></Row>
                          <Row title={t("limitReached")} hint={t("limitReachedHint")}><Switch label={t("limitReached")} on={sw.limits} onChange={flip("limits")} /></Row>
                        </ul>
                        <h2 className="lbl">{t("appearance")}</h2>
                        <p className="fine">{t("language")}</p>
                        <Choice value={langPref} onChange={setLangPref} options={[["auto", t("langAuto")], ...Object.entries(LANGS)]} />
                      </div>
                    )}
                  </>
                )}
              </div>
            </div>
            {!adding && (
              <nav className="ph-tabs">
                {TABS.map((id) => (
                  <button key={id} aria-current={tab === id ? "true" : undefined} onClick={() => setTab(id)}>
                    <TabIcon id={id} /><span>{t("tab_" + id)}</span>{id === "today" && pendingAny && tab !== "today" && <i className="led unsaved-dot" aria-hidden="true" />}
                  </button>
                ))}
              </nav>
            )}
            {toast && <div className="ph-toast" role="status">{toast}</div>}
          </div>
        </div>
      </section>

      {/* the child's PC: their window as the website draws it, and the notice over it while the PC is locked */}
      <section className="demo-pc">
        <p className="lbl">{t("pcLabel", { name: kid.name })}</p>
        <div className="win">
          <div className="win-bar"><span className="win-name">GuardianGate</span><span className="win-tag">{t("pcBar")}</span></div>
          <div className="win-body">
            <h1 className="dh win-hi"><DotWords text={t("pcHello", { name: kid.name })} /></h1>
            <p className="win-intro">{t("pcIntro", { pcs: kid.links.map((l) => pcName(l.pc)).join(t("and")) })}</p>
            <div className="panel screen">
              <p className="lbl">{t("timeLeftCap")}</p>
              <Dots text={dotTime(rest)} label={t.fmt(rest)} className="big" />
              <Bar lit={barDots(rest / kid.limit, BAR)} count={BAR} back={rest <= 10} />
              <p className="hero-line">{usage}</p>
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
            <div className="win-rules">
              <div className="panel"><h2 className="lbl">{t("pcRules")}</h2><ul><li>{t("pcRule1")}</li><li>{t("pcRule2")}</li><li>{t("pcRule3")}</li></ul></div>
              <div className="panel"><h2 className="lbl">{t("pcCan")}</h2><ul><li>{t("pcCan1")}</li><li>{t("pcCan2")}</li><li>{t("pcCan3")}</li></ul></div>
            </div>
          </div>
          {isLocked && (
            <div className="pc-notice" role="status">
              <Shield />
              <h2 className="dh"><DotWords text={t("lockedTitle")} /></h2>
              <p>{t("lockedMsg")}</p>
            </div>
          )}
        </div>
      </section>
    </main>
  );
}
