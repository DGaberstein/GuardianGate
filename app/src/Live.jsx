import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { Connection, isInstalledApp, disableNotifications, enableNotifications, forgetPairing, loadPairing, notificationsOn, notificationsSupported, pair, parsePairLink } from "./relay.js";
import { LANGS, detectLang } from "./i18n.js";
import { makeLiveT, notifyKey } from "./liveText.js";
import { useTheme } from "./theme.js";
import { Bar, barDots } from "./Dots.jsx";
import DotWords, { Shield, Sign } from "./DotWords.jsx";
import Hero from "./Hero.jsx";
import TabIcon from "./TabIcon.jsx";
import { timeChoices, minuteChoices, equalBedtime } from "./timeField.js";
import { once } from "./busy.js";
import { PcConnection } from "./pcBridge.js";
import { PcPhones, PcProtection, PcChildren } from "./PcPages.jsx";
import { ParentRequest } from "./MoreTime.jsx";
import { WAIT_MS, waitText, ageLabel, isStale, nextStatus } from "./staleness.js";
import { stripPairHash } from "./pairLink.js";
import { changedDays } from "./weekDiff.js";
import { lockIsSet, setLock, clearLock, tryUnlock, validCode, needsParentPin } from "./appLock.js";
import { askConfirm, ConfirmHost } from "./Confirm.jsx";
import { call } from "./pcBridge.js";
import { lessLine, takenText, keptText, givenText, canGiveMore } from "./lessTime.js";
import { nowText } from "./nowLine.js";
import { hasDoto, titleLook } from "./doto.js";
import Orb from "./Orb.jsx";

// The real parent app: paired with one family PC through the relay.
const TABS = ["today", "rules", "web", "report", "family"];
// In the program on the PC: no phone pairing of its own, but the PC's phones and protection.
const PC_TABS = ["today", "rules", "web", "report", "family", "phones", "protection"];
const DAYS = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];
// What the PC does for a child right now, as the lamp of the status shows it: green, red or orange.
const LAMP = { Allowed: "ok", OutOfTime: "up", Bedtime: "bed", Locked: "locked" };
// The dots of a day's bar in the report.
const DAY_BAR = 24;

// Bedtime field: always 24-hour ("20:30"), whatever the Windows or phone region says. The browser's own time
// field drops "PM" in a narrow box, so an evening bedtime read like a morning one. A select can never be empty.
export function TimeField({ value, onChange, disabled, label }) {
  return (
    <select className="field timefield" aria-label={label} value={value} disabled={disabled} onChange={(e) => onChange(e.target.value)}>
      {timeChoices(value).map((v) => <option key={v} value={v}>{v}</option>)}
    </select>
  );
}

// The switch is a button that says its state (role="switch"); the look draws it as the website's switch.
export function Switch({ label, on, onChange, disabled }) {
  return <button className={"sw" + (on ? " on" : "")} role="switch" aria-checked={on} aria-label={label} disabled={disabled} onClick={() => onChange(!on)} />;
}

// A page's title: in the settings window on the PC text in Doto when its file came with the program, else dot
// words; plain bold letters on the phone.
export function Title({ text, pc }) {
  const look = titleLook({ pc, doto: hasDoto() });
  if (look === "font") return <h1 className="dh pc-title"><span className="dh-font">{text}</span></h1>;
  return look === "dots" ? <h1 className="dh pc-title"><DotWords text={text} /></h1> : <h1 className="ph-h">{text}</h1>;
}

// A status: a small plate with a lamp. kind "ok" is green, "up" and "locked" red, "bed" orange; without a kind
// the lamp is the purple one.
export function State({ kind, children }) {
  return <span className={"state" + (kind ? " st-" + kind : "")}><i className="led" aria-hidden="true" />{children}</span>;
}

// below: the control sits under the text at full width. For a choice with many options, which beside the text
// would wrap one button at a time.
export function Row({ title, hint, below, children }) {
  return (
    <li className={below ? "below" : undefined}>
      <div><b>{title}</b>{hint && <small>{hint}</small>}</div>
      {children}
    </li>
  );
}

export function Choice({ value, onChange, options }) {
  return (
    <div className="seg" role="group">
      {options.map(([id, text]) => (
        <button key={id} aria-pressed={value === id} onClick={() => onChange(id)}>{text}</button>
      ))}
    </div>
  );
}

export default function Live() {
  const [themePref, setThemePref] = useTheme();
  const [langPref, setLangPref] = useState(() => localStorage.getItem("gg.lang") || "auto");
  const lang = detectLang(langPref);
  const t = useMemo(() => makeLiveT(lang), [lang]);
  useEffect(() => {
    document.documentElement.lang = lang === "en" ? "en-GB" : lang;
    localStorage.setItem("gg.lang", langPref);
  }, [lang, langPref]);

  // Opened from the QR code: ".../app/#pair=CODE.KEY". The key is taken out of the address bar at once, also on a
  // phone that is already paired; the Pair screen gets what was in it.
  const [linkAtLoad, setLinkAtLoad] = useState(() => {
    const found = parsePairLink(location.hash);
    const rest = stripPairHash(location.hash);
    if (rest !== location.hash) history.replaceState(null, "", location.pathname + location.search + rest);
    return found;
  });
  const [pairing, setPairing] = useState(loadPairing);
  const unpair = async () => { await disableNotifications(pairing); forgetPairing(); clearLock(); setLinkAtLoad(null); setPairing(null); };
  // The app lock (Family page): nothing is shown until the code is typed.
  const [locked, setLocked] = useState(() => lockIsSet());

  return (
    <Frame>
      {pairing && locked
        ? <LockScreen t={t} onOpen={() => setLocked(false)} />
        : pairing
        ? <Home key={pairing.phoneToken} t={t} lang={lang} pairing={pairing} onUnpair={unpair}
            appearance={{ themePref, setThemePref, langPref, setLangPref }} onLock={() => setLocked(true)} />
        : <Pair t={t} fromLink={linkAtLoad} onPaired={(p) => { setLinkAtLoad(null); setPairing(p); }} />}
    </Frame>
  );
}

// The frame around the pages: the website's phone in a desktop browser, the whole screen on a phone, the whole
// window in the program on the PC (style.css).
function Frame({ children }) {
  return (
    <section className="app">
      <div className="handy"><div className="ph">{children}</div></div>
    </section>
  );
}

function Pair({ t, fromLink, onPaired }) {
  const [pasted, setPasted] = useState("");
  const [name, setName] = useState(() => t("pair_name_default"));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const link = fromLink ?? parsePairLink(pasted);

  const go = async (e) => {
    e.preventDefault();
    if (!link || busy) return;
    setBusy(true); setError("");
    try { onPaired(await pair(link.code, name.trim() || t("pair_name_default"), link.key)); }
    catch (err) { setError(t("pair_err_" + (["code", "tries", "network"].includes(err.message) ? err.message : "other"))); }
    finally { setBusy(false); }
  };

  return (
    <div className="ph-body">
      <div className="page pair">
        <Shield />
        <h1 className="ph-h">{t("pair_title")}</h1>
        <p className="fine">{fromLink ? t("pair_ready") : t("pair_intro")}</p>
        <form onSubmit={go}>
          {!fromLink && (
            <label className="labelled">
              <span className="lbl">{t("pair_paste")}</span>
              <input className="field" value={pasted} onChange={(e) => setPasted(e.target.value)} placeholder="https://…/app/#pair=…"
                autoCapitalize="none" autoComplete="off" spellCheck="false" aria-describedby="pair-error" />
            </label>
          )}
          <label className="labelled">
            <span className="lbl">{t("pair_name")}</span>
            <input className="field" value={name} maxLength={40} onChange={(e) => setName(e.target.value)} />
          </label>
          {error && <p className="form-error" id="pair-error" role="alert">{error}</p>}
          <button className="btn btn-main wide" type="submit" disabled={!link || busy}>
            <Sign name="link" />{busy ? t("pair_busy") : t("pair_go")}
          </button>
        </form>
        <Orb t={t} />
        <p className="fine">{t("pair_secure")}</p>
        <p className="fine">{t("pair_home")}</p>
        <a className="demo-link" href="#demo">{t("pair_demo")}</a>
      </div>
    </div>
  );
}
function LockScreen({ t, onOpen }) {
  const [code, setCode] = useState("");
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const open = async (e) => {
    e.preventDefault();
    if (busy) return;
    setBusy(true);
    try {
      const r = await tryUnlock(code);
      if (r.ok) { onOpen(); return; }
      setCode("");
      setNote(r.waitMs > 0 ? t("lock_wait", { n: Math.ceil(r.waitMs / 1000) }) : t("lock_wrong"));
    } finally { setBusy(false); }
  };
  return (
    <div className="ph-body">
      <div className="page pair lockscreen">
        <Shield />
        <h1 className="ph-h">{t("lock_open_title")}</h1>
        <p className="fine">{t("lock_open_sub")}</p>
        <form onSubmit={open}>
          <label className="labelled">
            <span className="lbl">{t("lock_code")}</span>
            <input className="field code" type="password" inputMode="numeric" autoComplete="off" autoFocus value={code}
              onChange={(e) => setCode(e.target.value.replace(/\D/g, ""))} maxLength={12} aria-describedby="lock-note" />
          </label>
          {note && <p className="form-error" id="lock-note" role="alert">{note}</p>}
          <button className="btn btn-main wide" type="submit" disabled={busy || !code}>{busy ? "…" : t("lock_open")}</button>
        </form>
        <p className="fine">{t("lock_forgot")}</p>
      </div>
    </div>
  );
}

// Asks for the parent PIN of the PC before a change that takes protection away (appLock.js needsParentPin).
// A box in the middle of the page over a plain dark veil.
function PinPrompt({ t, onDone }) {
  const [pin, setPin] = useState("");
  return (
    <div className="veil" role="dialog" aria-modal="true" aria-labelledby="pin-title">
      <form className="panel sheet" onSubmit={(e) => { e.preventDefault(); if (pin.length >= 6) onDone(pin); }}>
        <h2 id="pin-title" className="ph-h">{t("pin_title")}</h2>
        <p className="fine">{t("pin_sub")}</p>
        <input className="field code" type="password" inputMode="numeric" autoComplete="off" autoFocus maxLength={12}
          aria-label={t("pin_title")} value={pin} onChange={(e) => setPin(e.target.value.replace(/\D/g, ""))} />
        <div className="actions">
          <button type="button" className="btn" onClick={() => onDone(null)}>{t("cancel")}</button>
          <button type="submit" className="btn btn-main" disabled={pin.length < 6}>{t("pin_ok")}</button>
        </div>
      </form>
    </div>
  );
}

// pc: the settings window of the program on the PC. pcData: the phone layout, but the numbers come from the
// program on the PC instead of the relay (the preview's phone window).
export function Home({ t, lang, pairing, onUnpair, appearance, pc, pcData, onLock }) {
  // Set while the PIN prompt is open: the function that gets the typed PIN (or null for Cancel).
  const [pinAsk, setPinAsk] = useState(null);
  const [status, setStatus] = useState({ kind: "connecting", lastSeen: null });
  const [state, setStateOnly] = useState(null);
  // When the numbers on the page came from the PC, and when the app started waiting (Retry starts again).
  // The connection tells the page only of numbers that changed; it knows when the PC last sent them (stateAt).
  const [stateAt, setStateAt] = useState(null);
  const [startedAt, setStartedAt] = useState(() => Date.now());
  const [now, setNow] = useState(() => Date.now());
  const setState = (s) => { setStateOnly(s); setStateAt(Date.now()); };
  const [tab, setTabOnly] = useState("today");
  // Unsaved input per tab and child (Rules week, Web form), so a tab switch does not drop it.
  const drafts = useRef(new Map());
  const [reloads, setReloads] = useState(0); // a new count opens the Rules page afresh
  // Which drafts differ from what the PC has ("rules:<child>", "web:<child>"): a dot on the tab and the Save button.
  const [unsaved, setUnsaved] = useState({});
  const markUnsaved = (key, on) => setUnsaved((u) => (!!u[key] === on ? u : { ...u, [key]: on }));
  const tabUnsaved = (id) => Object.entries(unsaved).some(([k, on]) => on && k.startsWith(id + ":"));
  // Each tab change is a history entry: the phone's back gesture goes back a tab instead of leaving the app.
  useEffect(() => {
    history.replaceState({ ...(history.state ?? {}), ggTab: "today" }, "");
    const back = (e) => setTabOnly(e.state?.ggTab ?? "today");
    addEventListener("popstate", back);
    return () => removeEventListener("popstate", back);
  }, []);
  // Only the first page after the start fades in, once; after a tab change a page is there at once.
  const [firstPage, setFirstPage] = useState(true);
  const setTab = (id) => {
    if (id === tab) return;
    history.pushState({ ggTab: id }, "");
    setFirstPage(false);
    setTabOnly(id);
  };
  // The pages share one place that scrolls. A page opens at its top, also when the one before was scrolled down.
  const pages = useRef(null);
  useLayoutEffect(() => { if (pages.current) pages.current.scrollTop = 0; }, [tab]);
  const [activeId, setActiveId] = useState(null);
  const [toast, setToast] = useState("");
  const conn = useRef(null);
  const toastTimer = useRef();
  // The settings window: the version for the header, and whether the phones were unpaired (PcBridge "pc-info").
  const [pcInfo, setPcInfo] = useState(null);
  useEffect(() => { if (pc) call("pc-info").then(setPcInfo).catch(() => {}); }, [pc]);

  useEffect(() => {
    const handlers = {
      onStatus: (kind, lastSeen) => setStatus((old) => nextStatus(old, kind, lastSeen)),
      onState: (s) => setState(s),
      onNotify: (n) => say(t(notifyKey(n.kind, n.detail), { child: n.child || "", detail: n.detail || "", min: String(n.detail || "").split("|")[0] })),
    };
    const c = pc || pcData ? new PcConnection(handlers) : new Connection(pairing, handlers);
    conn.current = c;
    return () => c.close();
  }, [pairing, pc, pcData]);
  useEffect(() => () => clearTimeout(toastTimer.current), []);
  // A clock for the waiting text and the "as of" line; only runs while there is no answer or the numbers are old.
  const hasState = !!state;
  // Once, when the first numbers are on the page: the measuring run (--preview-perf) reads this mark.
  useEffect(() => { if (hasState) performance.mark("gg-first-state"); }, [hasState]);
  const stale = isStale(status.kind);
  useEffect(() => {
    if (hasState && !stale) return undefined;
    const id = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(id);
  }, [hasState, stale]);
  const retry = () => { setStartedAt(Date.now()); setNow(Date.now()); conn.current?.retry?.(); };
  const waited = now - startedAt;

  const say = (text) => {
    setToast(text);
    clearTimeout(toastTimer.current);
    toastTimer.current = setTimeout(() => setToast(""), 3200);
  };

  const askPin = () => new Promise((resolve) => setPinAsk(() => (pin) => { setPinAsk(null); resolve(pin); }));

  // Sends a command; the PC answers with the new state, which replaces ours.
  // From a phone, changes that take protection away go with the parent PIN (the PC window needs none).
  const send = async (msg, okText) => {
    if (!pc && needsParentPin(msg)) {
      const pin = await askPin();
      if (pin == null) return null;
      msg = { ...msg, pin };
    }
    try {
      const reply = await conn.current.request(msg);
      if (reply.type === "state") setState(reply);
      if (okText) say(okText);
      return reply;
    } catch (e) {
      // Time was to be taken away and the PC took none: it says why.
      const kept = keptText(e.message, e.reply, (state?.children ?? []).find((k) => k.childId === msg.childId)?.name ?? "", t);
      say(kept ?? (e.message === "pc-offline" ? t("err_pcoff") : e.message === "offline" ? t("err_off")
        : e.message === "extra-cap" ? t("err_extra_cap") : e.message === "clock" ? t("err_clock")
        : e.message === "needs-pin" ? t("err_needs_pin")
        : e.message === "wrong-pin" || e.message === "pin-required"
          ? (e.reply?.waitSeconds > 0 ? t("err_pin_wait", { n: e.reply.waitSeconds }) : t("err_wrong_pin"))
        : e.message === "changed" ? t("err_changed")
        : e.message === "pc-problem" ? t("err_pc_problem")
        : e.message === "pc-only" ? t("err_pc_only") : t("err_other", { e: e.message })));
      // The rules were changed elsewhere: drop this page's edits, load the plan again and show it afresh.
      if (e.message === "changed") {
        drafts.current.delete("rules:" + msg.childId);
        markUnsaved("rules:" + msg.childId, false);
        conn.current.request({ type: "get-state" }).then((r) => { if (r?.type === "state") setState(r); }).catch(() => {}).finally(() => setReloads((n) => n + 1));
      }
      return null;
    }
  };

  if (status.kind === "removed") {
    return (
      <div className="ph-body"><div className="page pair">
        <h1 className="ph-h">{t("removed_title")}</h1>
        <p className="fine">{t("removed_text")}</p>
        <button className="btn btn-main wide" onClick={onUnpair}>{t("removed_again")}</button>
      </div></div>
    );
  }

  const kids = state?.children ?? [];
  const kid = kids.find((k) => k.childId === activeId) ?? kids[0];
  // The children's chips stand in the header, as on the website's phone. The settings window names the child in
  // the page's title, so it shows them only where there is a choice.
  const showKids = !["family", "phones", "protection"].includes(tab) && kids.length > (pc ? 1 : 0);

  return (
    <>
      <div className="ph-main">
        <header className="ph-top">
          {showKids
            ? <div className="ph-kids">
                {kids.map((k) => <button key={k.childId} className="chip" aria-pressed={k === kid} onClick={() => setActiveId(k.childId)}>{k.name}</button>)}
              </div>
            : <span className="lbl">{pc ? "GuardianGate" : t(greeting())}</span>}
          {pc ? <PcVersion t={t} info={pcInfo} /> : <Online t={t} lang={lang} status={status} />}
        </header>
        <div ref={pages} className={"ph-body" + (firstPage ? " enter" : "")}>
          {pc && pcInfo?.phonesUnpaired && <p className="form-error" role="alert">{t("pc_phones_unpaired")}</p>}
          {!state && (
            <div className="waitbox" role="status">
              <p className="fine">{t(waitText(waited, status.kind, !!pc))}</p>
              {waited >= WAIT_MS && <button className="btn wide" onClick={retry}>{t("retry")}</button>}
            </div>
          )}
          {state && stale && (
            <p className="fine stale" role="status">
              <span>
                {t("as_of", { time: ageLabel(conn.current?.stateAt ?? stateAt, now, lang) })}
                {status.kind !== "connecting" && <>{" · "}{t(waitText(WAIT_MS, status.kind, !!pc))}</>}
              </span>{" "}
              <button className="btn btn-quiet btn-small" onClick={retry}>{t("retry")}</button>
            </p>
          )}
          {state && kids.length === 0 && <p className="fine">{t("nokids", { pc: state.machine })}</p>}
          {kid && tab === "today" && <Today t={t} lang={lang} kid={kid} pc={pc} fresh={!stale} send={send} say={say} />}
          {kid && tab === "rules" && <Rules key={kid.childId + ":" + reloads} t={t} lang={lang} kid={kid} pc={pc} send={send} say={say} drafts={drafts} onUnsaved={markUnsaved} />}
          {kid && tab === "web" && <Web key={kid.childId} t={t} kid={kid} pc={pc} send={send} drafts={drafts} onUnsaved={markUnsaved} />}
          {kid && tab === "report" && <Report key={kid.childId} t={t} lang={lang} kid={kid} pc={pc} send={send} />}
          {tab === "family" && (pc
            ? <PcChildren t={t} lang={lang} state={state} appearance={appearance} send={send} say={say} />
            : <Family t={t} lang={lang} state={state} pairing={pairing} onUnpair={onUnpair} appearance={appearance} send={send} say={say} onLock={onLock} />)}
          {pc && tab === "phones" && <PcPhones t={t} say={say} />}
          {pc && tab === "protection" && <PcProtection t={t} say={say} />}
        </div>
      </div>
      <nav className="ph-tabs" aria-label={t("nav_label")}>
        {(pc ? PC_TABS : TABS).map((id) => (
          <button key={id} aria-current={tab === id ? "true" : undefined} aria-label={t("tab_" + id) + (tabUnsaved(id) ? ", " + t("unsaved") : "")} title={t("tab_" + id)} onClick={() => setTab(id)}>
            <TabIcon id={id} /><span>{t("tab_" + id)}</span>
            {tabUnsaved(id) && <i className="led unsaved-dot" title={t("unsaved")}><span className="vh">{t("unsaved")}</span></i>}
          </button>
        ))}
      </nav>
      {toast && <div className="ph-toast" role="status">{toast}</div>}
      {pinAsk && <PinPrompt t={t} onDone={pinAsk} />}
      <ConfirmHost />
    </>
  );
}

// The settings window: the program's version at the top of every page.
function PcVersion({ t, info }) {
  return info?.version ? <span className="fine">{t("pc_version", { v: info.version })}</span> : null;
}

const greeting = () => {
  const hour = new Date().getHours();
  return hour < 12 ? "greet_morning" : hour < 18 ? "greet_afternoon" : "greet_evening";
};

// The phone's header says how the PC is reached; the lamp is green only while it is.
function Online({ t, lang, status }) {
  const time = status.lastSeen ? new Intl.DateTimeFormat(lang, { hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(status.lastSeen) : null;
  const text = {
    connecting: t("conn_connecting"),
    online: t("conn_online"),
    home: t("conn_home_link"),
    "pc-offline": time ? t("conn_pcoff_since", { time }) : t("conn_pcoff"),
    offline: t("conn_off"),
  }[status.kind];
  return (
    <span className={"ph-online" + (status.kind === "online" || status.kind === "home" ? "" : " off")} role="status">
      <i className="led" aria-hidden="true" />{text}
    </span>
  );
}

// One send at a time per page: while a command is on its way its buttons are off, so a double tap cannot count twice.
function useOneSend(send) {
  const latest = useRef(send);
  latest.current = send;
  const [busy, setBusy] = useState(false);
  const run = useMemo(() => once(async (...args) => {
    setBusy(true);
    try { return await latest.current(...args); } finally { setBusy(false); }
  }), []);
  return [run, busy];
}

// fresh: the numbers are from this moment (the PC is reached).
function Today({ t, lang, kid, pc, fresh, send: sendNow, say: sayNow }) {
  const [send, busy] = useOneSend(sendNow);
  const today = kid.today ?? {};
  const limit = today.limitWithExtraMinutes ?? kid.limitMinutes;
  const unlimited = limit >= 1440;
  const used = kid.usedMinutes;
  const left = kid.minutesLeft;
  const dayName = new Intl.DateTimeFormat(lang, { weekday: "long" }).format(new Date());
  // Extra time per day has a cap (older PCs do not send it).
  const cap = kid.extraCapMinutes;
  const extraToday = kid.extraTodayMinutes ?? 0;
  const atCap = cap != null && extraToday >= cap;
  // More time first gives back what was taken away today, and that does not count against the cap: the buttons
  // stay in use while there is time to give back, and the toast says what the day really rose by.
  const canGive = canGiveMore(kid);
  const giveExtra = async (n) => {
    const reply = await send({ type: "extra-time", childId: kid.childId, minutes: n });
    const after = reply?.children?.find((k) => k.childId === kid.childId);
    if (after) sayNow(givenText(n, kid, after, t));
  };
  // "Less time today" (a PC that can do it sends wrapUpMinutes). The PC says how much it really took.
  const takeAway = async (n) => {
    const reply = await send({ type: "extra-time", childId: kid.childId, minutes: -n });
    const after = reply?.children?.find((k) => k.childId === kid.childId);
    if (after) sayNow(takenText(n, kid, after, t));
  };
  const less = lessLine(kid, t);
  // What the child does at the PC at this moment (a PC that knows it sends "now"). Not while the numbers are old:
  // then nobody knows what happens now.
  const rightNow = fresh ? nowText(kid.now, t) : null;

  const bedtime = today.bedtimeOn && !kid.bedtimeSkipped ? t("bedAt", { from: today.bedtimeStart, to: today.bedtimeEnd }) : kid.bedtimeSkipped ? t("skipBedOn") : t("nobed");

  // The order is the one of the website's phone: the time panel, the status, the lock, more time, bedtime.
  return (
    <div className="page">
      {/* the phone names the child on the chip in its header */}
      {pc && <Title pc text={kid.name} />}
      {/* under the child's name: signed in or not, at the PC or away, and the app in front (its name only) */}
      {rightNow && <p className="fine">{rightNow}</p>}
      {/* The child asked for more time on the PC: say yes or no here (the PC window too). */}
      <ParentRequest t={t} name={kid.name} req={kid.ask} busy={busy}
        onGive={(n) => send({ type: "answer-ask", childId: kid.childId, minutes: n }, t("t_ask_yes", { n, name: kid.name }))}
        onDeny={() => send({ type: "answer-ask", childId: kid.childId, minutes: 0 }, t("t_ask_no", { name: kid.name }))} />
      <Hero pill={t("timeLeftCap")} left={left} limit={unlimited ? 0 : limit} label={t.fmt(left)} low={!unlimited && left <= 10}
        caption={t("usedOf", { used: t.fmt(used), limit: unlimited ? t("nolimit") : t.fmt(limit) }) + " · " + bedtime}
        stats={[{ value: t.fmt(used), label: t("statUsed") }, { value: unlimited ? "–" : t.fmt(limit), label: t("statLimit") },
          { value: today.bedtimeOn && !kid.bedtimeSkipped ? today.bedtimeStart : "–", label: t("statBed") }]} />
      <div className="today-state">
        <State kind={LAMP[kid.status]}>{t("st_" + kid.status)}</State>
        <p className="fine">{today.source === "exception" ? t("src_exception", { note: today.note || "–" }) : t("src_week", { day: dayName })}</p>
      </div>
      <button className="btn btn-main wide" disabled={busy}
        onClick={() => send({ type: "update-child", childId: kid.childId, locked: !kid.locked }, t(kid.locked ? "t_unlocked" : "t_locked", { name: kid.name }))}>
        <Sign name={kid.locked ? "key" : "lock"} />{kid.locked ? t("unlock") : t("lock")}
      </button>
      {/* More time and less time: one under the other on a phone, beside each other where the page is wide. */}
      <div className="today-times">
        <div>
          <h2 className="lbl">{t("more")}</h2>
          <div className="adds" role="group" aria-label={t("more")}>
            {[15, 30, 60].map((n) => (
              <button key={n} className="btn" disabled={busy || !canGive} onClick={() => giveExtra(n)}>+{n} min</button>
            ))}
          </div>
          {cap != null && (
            <p className="fine">
              {atCap ? t("extra_full", { cap: t.fmt(cap) }) : t("extra_today", { n: t.fmt(extraToday), cap: t.fmt(cap) })}
            </p>
          )}
        </div>
        {kid.wrapUpMinutes != null && (
          <div>
            <h2 className="lbl">{t("less")}</h2>
            <div className="adds" role="group" aria-label={t("less")}>
              {[15, 30, 60].map((n) => (
                <button key={n} className="btn" disabled={busy} onClick={() => takeAway(n)}>−{n} min</button>
              ))}
            </div>
            {less && <p className="fine">{less}</p>}
          </div>
        )}
      </div>
      {today.bedtimeOn && (
        <button className="btn wide" disabled={busy}
          onClick={() => send({ type: "update-child", childId: kid.childId, skipBedtimeTonight: !kid.bedtimeSkipped },
            kid.bedtimeSkipped ? t("t_unskip") : t("t_skip", { name: kid.name }))}>
          {kid.bedtimeSkipped ? t("undoSkip") : t("skipBed")}
        </button>
      )}
    </div>
  );
}

const minutesLabel = (t, m) => (m >= 1440 ? t("nolimit") : t.fmt(m));

// Save with a sign while the page holds changes the PC does not have yet.
function SaveButton({ t, busy, unsaved, onClick }) {
  return (
    <>
      {unsaved && <p className="unsaved" role="status"><i className="led" aria-hidden="true" />{t("unsaved")}</p>}
      <button className="btn btn-main wide" disabled={busy} onClick={onClick}>
        {unsaved && <i className="led" aria-hidden="true" />}{t("save")}
      </button>
    </>
  );
}

function MinuteSelect({ t, value, onChange, label, disabled }) {
  // A stored value between the steps stays as it is (no silent rounding on Save).
  return (
    <select className="field" aria-label={label} value={value} disabled={disabled} onChange={(e) => onChange(Number(e.target.value))}>
      {minuteChoices(value).map((m) => <option key={m} value={m}>{minutesLabel(t, m)}</option>)}
    </select>
  );
}

// Input that is not saved yet, kept in Home's draft store under key, so it survives a tab switch.
// reset(value) after a good save: the value is shown but no longer a draft, so the page follows the PC again
// next time it opens.
function useDraft(drafts, key, init) {
  const [value, setValue] = useState(() => (drafts?.current.has(key) ? drafts.current.get(key) : init()));
  const set = (v) => setValue((old) => {
    const next = typeof v === "function" ? v(old) : v;
    drafts?.current.set(key, next);
    return next;
  });
  const reset = (v) => { drafts?.current.delete(key); setValue(v); };
  return [value, set, reset];
}

// The plan as the PC sent it: the days as the page edits them, the same days to compare with, and the PC's
// fingerprint of the plan (rulesRev; older PCs send none).
const rulesDraft = (kid) => ({ days: DAYS.map((d) => ({ ...kid.week[d] })), base: { ...kid.week }, rev: kid.rulesRev });

function Rules({ t, lang, kid, pc, send: sendNow, say, drafts, onUnsaved }) {
  const [send, busy] = useOneSend(sendNow);
  const [draft, setDraft, resetDraft] = useDraft(drafts, "rules:" + kid.childId, () => rulesDraft(kid));
  const week = draft.days;
  const unsaved = Object.keys(changedDays(draft.base, Object.fromEntries(DAYS.map((d, i) => [d, week[i]])))).length > 0;
  useEffect(() => { onUnsaved?.("rules:" + kid.childId, unsaved); }, [unsaved]); // eslint-disable-line react-hooks/exhaustive-deps
  const setWeek = (f) => setDraft((d) => ({ ...d, days: f(d.days) }));
  const [adding, setAdding] = useState(false);
  const dayNames = useMemo(() => {
    const f = new Intl.DateTimeFormat(lang, { weekday: "long", timeZone: "UTC" });
    return DAYS.map((_, i) => f.format(Date.UTC(2026, 10, 9 + i))); // 9 Nov 2026 is a Monday
  }, [lang]);
  const set = (i, patch) => setWeek((w) => w.map((d, j) => (j === i ? { ...d, ...patch } : d)));
  const savedKid = (reply) => reply?.children?.find((k) => k.childId === kid.childId);

  // Only the changed days go to the PC, with the plan they were changed on; the PC refuses an outdated save.
  const save = async () => {
    if (week.some(equalBedtime)) { say(t("err_same_bedtime")); return; }
    const days = changedDays(draft.base, Object.fromEntries(DAYS.map((d, i) => [d, week[i]])));
    if (Object.keys(days).length === 0) { resetDraft(draft); say(t("t_saved")); return; }
    const reply = await send({ type: "update-child", childId: kid.childId, week: days, ...(draft.rev ? { rulesRev: draft.rev } : {}) }, t("t_saved"));
    const after = savedKid(reply);
    if (after) resetDraft(rulesDraft(after));
  };

  const exceptions = kid.exceptions ?? [];
  const saveExceptions = async (list) => {
    const reply = await send({ type: "update-child", childId: kid.childId, exceptions: list, ...(draft.rev ? { rulesRev: draft.rev } : {}) }, t("t_saved"));
    // The plan has a new fingerprint now; the week being edited stays as it is.
    const after = savedKid(reply);
    if (after) {
      const edited = Object.keys(changedDays(draft.base, Object.fromEntries(DAYS.map((d, i) => [d, week[i]])))).length > 0;
      if (edited) setDraft((d) => ({ ...d, rev: after.rulesRev }));
      else resetDraft(rulesDraft(after));
    }
    return reply;
  };
  const fmtDate = (s) => new Intl.DateTimeFormat(lang, { day: "numeric", month: "short", timeZone: "UTC" }).format(Date.parse(s + "T00:00:00Z"));

  return (
    <div className="page">
      <Title pc={pc} text={t("rules_title", { name: kid.name })} />
      <h2 className="lbl">{t("week")}</h2>
      <p className="fine">{t("week_sub")}</p>
      {/* A row of the plan is one line where the page is wide, two on a phone (style.css, .days). */}
      <ul className="panel rows days">
        <li className="dayhead" aria-hidden="true">
          <b>{t("col_day")}</b><span>{t("col_time")}</span><span>{t("bedtime")}</span><span>{t("exc_from")}</span><span>{t("exc_to")}</span>
        </li>
        {week.map((d, i) => (
          <li key={DAYS[i]}>
            <b>{dayNames[i]}</b>
            <MinuteSelect t={t} value={d.limitMinutes} label={dayNames[i]} onChange={(m) => set(i, { limitMinutes: m })} />
            <div className="bedrow">
              <span className="bedlbl" aria-hidden="true">{t("statBed")}</span>
              <Switch label={t("bedtime")} on={d.bedtimeOn} onChange={(v) => set(i, { bedtimeOn: v })} />
              <TimeField label={t("exc_from")} value={d.bedtimeStart} disabled={!d.bedtimeOn} onChange={(v) => set(i, { bedtimeStart: v })} />
              <TimeField label={t("exc_to")} value={d.bedtimeEnd} disabled={!d.bedtimeOn} onChange={(v) => set(i, { bedtimeEnd: v })} />
            </div>
          </li>
        ))}
      </ul>
      <button className="btn btn-quiet btn-small" onClick={() => setWeek((w) => [w[0], { ...w[0] }, { ...w[0] }, { ...w[0] }, ...w.slice(4)])}>{t("copyMon")}</button>
      <SaveButton t={t} busy={busy} unsaved={unsaved} onClick={save} />

      {kid.extraCapMinutes != null && (
        <>
          <h2 className="lbl">{t("extra_head")}</h2>
          <ul className="panel rows">
            <Row title={t("extra_cap")} hint={t("extra_cap_hint")}>
              <MinuteSelect t={t} value={kid.extraCapMinutes} label={t("extra_cap")} disabled={busy}
                onChange={(m) => send({ type: "update-child", childId: kid.childId, extraCapMinutes: m }, t("t_saved"))} />
            </Row>
          </ul>
        </>
      )}

      {/* What the child keeps to finish up when a parent takes time away on the Today page. */}
      {kid.wrapUpMinutes != null && (
        <>
          <h2 className="lbl">{t("less")}</h2>
          <ul className="panel rows">
            <Row below title={t("wrap_up", { name: kid.name })} hint={t("wrap_up_hint")}>
              <Choice value={kid.wrapUpMinutes} options={[[5, t("wrap_5")], [1, t("wrap_1")], [0, t("wrap_0")]]}
                onChange={(v) => send({ type: "update-child", childId: kid.childId, wrapUpMinutes: v }, t("t_saved"))} />
            </Row>
          </ul>
        </>
      )}

      <h2 className="lbl">{t("exc")}</h2>
      <p className="fine">{t("exc_sub")}</p>
      <ul className="panel rows">
        {exceptions.length === 0 && <li><small>{t("exc_none")}</small></li>}
        {exceptions.map((e, i) => (
          <Row key={e.from + i} title={e.from === e.to ? fmtDate(e.from) : `${fmtDate(e.from)} – ${fmtDate(e.to)}`}
            hint={[minutesLabel(t, e.rule.limitMinutes), e.rule.bedtimeOn ? `${e.rule.bedtimeStart}–${e.rule.bedtimeEnd}` : t("nobed"), e.note].filter(Boolean).join(" · ")}>
            <button className="btn btn-quiet btn-small" disabled={busy} onClick={() => saveExceptions(exceptions.filter((_, j) => j !== i))}>{t("remove")}</button>
          </Row>
        ))}
      </ul>
      {adding
        ? <AddException t={t} start={week[0]} busy={busy} onCancel={() => setAdding(false)}
            onAdd={async (ex) => { if (await saveExceptions([...exceptions, ex])) setAdding(false); }} />
        : <button className="btn wide" onClick={() => setAdding(true)}>{t("exc_add")}</button>}
    </div>
  );
}

function AddException({ t, start, busy, onAdd, onCancel }) {
  const today = new Date().toLocaleDateString("sv"); // yyyy-mm-dd in local time
  const [from, setFrom] = useState(today);
  const [to, setTo] = useState(today);
  const [minutes, setMinutes] = useState(start.limitMinutes);
  const [bed, setBed] = useState(start.bedtimeOn);
  const [bedStart, setBedStart] = useState(start.bedtimeStart);
  const [bedEnd, setBedEnd] = useState(start.bedtimeEnd);
  const [note, setNote] = useState("");
  const sameTimes = equalBedtime({ bedtimeOn: bed, bedtimeStart: bedStart, bedtimeEnd: bedEnd });
  const valid = from && to && to >= from && to >= today && !sameTimes;
  return (
    <div className="panel form">
      <div className="grid2">
        <label className="labelled"><span className="lbl">{t("exc_from")}</span><input className="field" type="date" value={from} min={today} onChange={(e) => { setFrom(e.target.value); if (to < e.target.value) setTo(e.target.value); }} /></label>
        <label className="labelled"><span className="lbl">{t("exc_to")}</span><input className="field" type="date" value={to} min={from} onChange={(e) => setTo(e.target.value)} /></label>
      </div>
      <label className="labelled"><span className="lbl">{t("exc_time")}</span><MinuteSelect t={t} value={minutes} label={t("exc_time")} onChange={setMinutes} /></label>
      <div className="labelled"><span className="lbl">{t("exc_bed")}</span>
        <div className="bedrow">
          <Switch label={t("exc_bed")} on={bed} onChange={setBed} />
          <TimeField value={bedStart} disabled={!bed} onChange={setBedStart} label={t("exc_from")} />
          <TimeField value={bedEnd} disabled={!bed} onChange={setBedEnd} label={t("exc_to")} />
        </div>
      </div>
      {sameTimes && <p className="form-error" role="alert">{t("err_same_bedtime")}</p>}
      <label className="labelled"><span className="lbl">{t("exc_note")}</span><input className="field" value={note} maxLength={60} onChange={(e) => setNote(e.target.value)} /></label>
      <div className="actions">
        <button className="btn btn-main" disabled={!valid || busy}
          onClick={() => onAdd({ from, to, note: note.trim() || null, rule: { limitMinutes: minutes, bedtimeOn: bed, bedtimeStart: bedStart, bedtimeEnd: bedEnd } })}>{t("exc_save")}</button>
        <button className="btn" onClick={onCancel}>{t("cancel")}</button>
      </div>
    </div>
  );
}

const webForm = (kid) => {
  const w = kid.web ?? {};
  return {
    on: !!w.on, safe: w.safeSearch ?? true, priv: w.noPrivateWindows ?? true,
    blocked: (w.blocked ?? []).join("\n"), only: ((w.onlyAllowed ?? []).length > 0 ? w.onlyAllowed : w.keptOnlyAllowed ?? []).join("\n"),
    mode: (w.onlyAllowed ?? []).length > 0 ? "only" : "block",
  };
};

function Web({ t, kid, pc, send: sendNow, drafts, onUnsaved }) {
  const [send, busy] = useOneSend(sendNow);
  const [form, setForm, clearForm] = useDraft(drafts, "web:" + kid.childId, () => webForm(kid));
  const unsaved = JSON.stringify(form) !== JSON.stringify(webForm(kid));
  useEffect(() => { onUnsaved?.("web:" + kid.childId, unsaved); }, [unsaved]); // eslint-disable-line react-hooks/exhaustive-deps
  const { on, safe, priv, blocked, only, mode } = form;
  const field = (name) => (v) => setForm((f) => ({ ...f, [name]: v }));
  const [setOn, setSafe, setPriv, setBlocked, setOnly, setMode] = ["on", "safe", "priv", "blocked", "only", "mode"].map(field);
  const sites = (text) => text.split(/[\s,;]+/).filter(Boolean);
  const save = async () => {
    const reply = await send({
      type: "update-child", childId: kid.childId,
      web: { on, safeSearch: safe, noPrivateWindows: priv, blocked: sites(blocked), onlyAllowed: mode === "only" ? sites(only) : [],
        // the allowed list is kept for later while blocking is chosen (the PC never uses it for the rules)
        keptOnlyAllowed: mode === "only" ? [] : sites(only) },
    }, t("t_saved"));
    const after = reply?.children?.find((k) => k.childId === kid.childId);
    if (reply) clearForm(after ? webForm(after) : form);
  };
  return (
    <div className="page">
      <Title pc={pc} text={t("web_title", { name: kid.name })} />
      <p className="fine">{t("web_sub")}</p>
      <ul className="panel rows">
        <Row title={t("web_on")}><Switch label={t("web_on")} on={on} onChange={setOn} /></Row>
        <Row title={t("web_safe")} hint={t("web_safe_hint")}><Switch label={t("web_safe")} on={safe} onChange={setSafe} disabled={!on} /></Row>
        <Row title={t("web_priv")} hint={t("web_priv_hint")}><Switch label={t("web_priv")} on={priv} onChange={setPriv} disabled={!on} /></Row>
      </ul>
      <Choice value={mode} onChange={setMode} options={[["block", t("web_mode_block")], ["only", t("web_mode_only")]]} />
      {mode === "block" ? (
        <label className="labelled">
          <span className="lbl">{t("web_block")}</span>
          <textarea className="field" rows={5} value={blocked} disabled={!on} onChange={(e) => setBlocked(e.target.value)} placeholder="tiktok.com" spellCheck="false" autoCapitalize="none" />
          <small>{t("web_block_hint")}</small>
        </label>
      ) : (
        <label className="labelled">
          <span className="lbl">{t("web_only")}</span>
          <textarea className="field" rows={5} value={only} disabled={!on} onChange={(e) => setOnly(e.target.value)} placeholder="wikipedia.org" spellCheck="false" autoCapitalize="none" />
          <small>{t("web_only_hint")}</small>
        </label>
      )}
      <SaveButton t={t} busy={busy} unsaved={unsaved} onClick={save} />
    </div>
  );
}

function Report({ t, lang, kid, pc, send }) {
  const [report, setReport] = useState(null);
  useEffect(() => {
    let live = true;
    send({ type: "get-report", childId: kid.childId, days: 7 }).then((r) => { if (live && r) setReport(r); });
    return () => { live = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [kid.childId]);
  const day = new Intl.DateTimeFormat(lang, { weekday: "short", day: "numeric", month: "short", timeZone: "UTC" });
  const days = report ? [...report.days].reverse() : [];
  const total = days.reduce((s, d) => s + d.usedMinutes, 0);
  return (
    <div className="page">
      <Title pc={pc} text={t("rep_live_title")} />
      <p className="fine">{t("rep_live_sub", { name: kid.name })}</p>
      {!report && <p className="fine">{t("waiting")}</p>}
      {report && total === 0 && <p className="fine">{t("rep_none")}</p>}
      {days.length > 0 && <ul className="panel rows">
        {days.map((d) => {
          const e = d.events ?? {};
          const notes = [
            e["extra-minutes"] && t("ev_extra", { n: e["extra-minutes"] }),
            e["parent-unlock"] && t("ev_unlock"),
            e["bedtime-skipped"] && t("ev_skip"),
            e["time-up"] && t("ev_timeup"),
            e["screen-closed"] && t("ev_closed", { n: e["screen-closed"] }),
            e["wrong-password"] && t("ev_wrong", { n: e["wrong-password"] }),
            e["signed-out"] && t("ev_signedout"),
            // what otherwise only comes as a notification: another browser was used, the PC's clock was set back,
            // GuardianGate's window on the child's screen was kept from running
            e["other-browser"] && t("ev_other_browser", { n: t.fmt(e["other-browser"]) }),
            e["clock-back"] && t("ev_clock"),
            e["window-missing"] && t("ev_window"),
          ].filter(Boolean);
          const unlimited = d.limitMinutes >= 1440;
          // the day's bar: the lit dots are the share of the limit that was used; purple when it was more
          const share = unlimited ? (d.usedMinutes ? 0.2 : 0) : Math.min(1, d.usedMinutes / Math.max(1, d.limitMinutes));
          return (
            <li key={d.date} className="repday">
              <div className="day-top"><b>{day.format(Date.parse(d.date + "T00:00:00Z"))}</b>
                <small>{t.fmt(d.usedMinutes)} / {unlimited ? t("nolimit") : t.fmt(d.limitMinutes)}</small></div>
              <Bar lit={barDots(share, DAY_BAR)} count={DAY_BAR} back={!unlimited && d.usedMinutes > d.limitMinutes} />
              {(d.apps.length > 0 || notes.length > 0) && (
                <p className="fine">{[...d.apps.slice(0, 3).map((a) => `${a.app} ${t.fmt(a.minutes)}`), ...notes].join(" · ")}</p>
              )}
            </li>
          );
        })}
      </ul>}
    </div>
  );
}

const ALERT_KINDS = ["ask", "time-up", "bedtime", "got-around", "wrong-password", "parent-used", "other-browser"];

function Notifications({ t, lang, pairing, send }) {
  const supported = notificationsSupported();
  if (isInstalledApp() && !supported) {
    return (<><h2 className="lbl">{t("ntf_title")}</h2><p className="fine">{t("ntf_native")}</p></>);
  }
  const [on, setOn] = useState(false);
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState("");
  const [kinds, setKinds] = useState(null);
  useEffect(() => { notificationsOn().then(setOn).catch(() => {}); }, []);
  useEffect(() => {
    if (!on) return;
    send({ type: "get-alerts" }).then((r) => { if (r?.kinds) setKinds(r.kinds); });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [on]);

  const turnOn = async () => {
    setBusy(true); setNote("");
    try { await enableNotifications(pairing, lang); setOn(true); }
    catch (e) { setNote(t(e.message === "denied" ? "ntf_denied" : "ntf_unavailable")); }
    finally { setBusy(false); }
  };
  const turnOff = async () => { setBusy(true); await disableNotifications(pairing); setOn(false); setBusy(false); };
  const flip = async (kind, value) => {
    const next = value ? [...(kinds ?? []), kind] : (kinds ?? []).filter((k) => k !== kind);
    const r = await send({ type: "set-alerts", kinds: next });
    if (r?.kinds) setKinds(r.kinds);
  };

  return (
    <>
      <h2 className="lbl">{t("ntf_title")}</h2>
      <p className="fine">{supported ? t("ntf_sub") : t("ntf_ios")}</p>
      {supported && !on && <button className="btn btn-main wide" disabled={busy} onClick={turnOn}>{t("ntf_on")}</button>}
      {note && <p className="form-error" role="alert">{note}</p>}
      {on && (
        <>
          <ul className="panel rows">
            {ALERT_KINDS.map((k) => (
              <Row key={k} title={t("ntfk_" + k)}><Switch label={t("ntfk_" + k)} on={!!kinds?.includes(k)} onChange={(v) => flip(k, v)} disabled={!kinds} /></Row>
            ))}
          </ul>
          <button className="btn wide" disabled={busy} onClick={turnOff}>{t("ntf_off")}</button>
        </>
      )}
    </>
  );
}

// "Lock this app": a code asked for each time the app opens (appLock.js).
function AppLock({ t, say, onLock }) {
  const [isSet, setIsSet] = useState(() => lockIsSet());
  const [editing, setEditing] = useState(false);
  const [code, setCode] = useState("");
  const [again, setAgain] = useState("");
  const [note, setNote] = useState("");
  const digits = (v) => v.replace(/\D/g, "");
  const save = async (e) => {
    e.preventDefault();
    if (code !== again) { setNote(t("lock_mismatch")); return; }
    await setLock(code);
    setIsSet(true); setEditing(false); setCode(""); setAgain(""); setNote("");
    say(t("lock_saved"));
  };
  return (
    <>
      <h2 className="lbl">{t("lock_title")}</h2>
      <p className="fine">{t("lock_sub")}</p>
      {editing ? (
        <form className="panel form" onSubmit={save}>
          <label className="labelled"><span className="lbl">{t("lock_code")}</span>
            <input className="field" type="password" inputMode="numeric" autoComplete="new-password" maxLength={12} value={code} onChange={(e) => setCode(digits(e.target.value))} /></label>
          <label className="labelled"><span className="lbl">{t("lock_again")}</span>
            <input className="field" type="password" inputMode="numeric" autoComplete="new-password" maxLength={12} value={again} onChange={(e) => setAgain(digits(e.target.value))} /></label>
          {note && <p className="form-error" role="alert">{note}</p>}
          <div className="actions">
            <button type="submit" className="btn btn-main" disabled={!validCode(code)}>{t("save")}</button>
            <button type="button" className="btn" onClick={() => { setEditing(false); setNote(""); }}>{t("cancel")}</button>
          </div>
        </form>
      ) : isSet ? (
        <div className="actions">
          <button className="btn btn-main" onClick={onLock}><Sign name="lock" />{t("lock_now")}</button>
          <button className="btn" onClick={() => { clearLock(); setIsSet(false); say(t("lock_removed")); }}>{t("lock_off")}</button>
        </div>
      ) : (
        <button className="btn wide" onClick={() => setEditing(true)}>{t("lock_set")}</button>
      )}
    </>
  );
}

function Family({ t, lang, state, pairing, onUnpair, appearance, send, say, onLock }) {
  const { themePref, setThemePref, langPref, setLangPref } = appearance;
  return (
    <div className="page">
      <Title text={t("familyTitle")} />
      <ul className="panel rows">
        <Row title={t("fam_pc")} hint={state?.machine ?? "–"}><span className="pill">Windows</span></Row>
        <Row title={t("fam_phone")} hint={pairing.name}><span className="pill">{t("admin")}</span></Row>
      </ul>
      <h2 className="lbl">{t("fam_kids")}</h2>
      <ul className="panel rows">
        {(state?.children ?? []).map((k) => <Row key={k.childId} title={k.name} hint={t("st_" + k.status)}><span className="pill">{t("child")}</span></Row>)}
        {state?.signOutAfterMinutes != null && (
          <Row below title={t("fam_signout")} hint={state.signOutAfterMinutes > 0 ? t("fam_signout_n", { n: state.signOutAfterMinutes }) : t("fam_signout_0")}>
            <Choice value={state.signOutAfterMinutes} options={[[0, t("fam_never")], [5, "5"], [10, "10"], [30, "30"], [60, "60"]]}
              onChange={(v) => send({ type: "set-options", signOutAfterMinutes: v }, t("t_saved"))} />
          </Row>
        )}
        {/* a PC that can name the app in front says so; the change goes with the parent PIN, like the option above */}
        {state?.showAppNow != null && (
          <Row title={t("now_show")} hint={t("now_show_hint")}>
            <Switch label={t("now_show")} on={state.showAppNow} onChange={(v) => send({ type: "set-options", showAppNow: v }, t("t_saved"))} />
          </Row>
        )}
      </ul>
      <p className="fine">{t("fam_add")}</p>
      {state && (
        <>
          <h2 className="lbl">{t("dns_title")}</h2>
          <p className="fine">{t("dns_sub")}</p>
          <Choice value={state.dnsFilter ?? "off"} onChange={(level) => send({ type: "set-dns", level }, t("t_saved"))}
            options={[["off", t("dns_off")], ["malware", t("dns_malware")], ["family", t("dns_family")]]} />
          <h2 className="lbl">{t("lan_title")}</h2>
          <p className="fine">{state.localLink ? (isInstalledApp() ? t("lan_on_app") : t("lan_on_web")) : t("lan_off")}</p>
        </>
      )}
      <Notifications t={t} lang={lang} pairing={pairing} send={send} />
      <AppLock t={t} say={say} onLock={onLock} />
      <h2 className="lbl">{t("appearance")}</h2>
      <p className="fine">{t("language")}</p>
      <Choice value={langPref} onChange={setLangPref} options={[["auto", t("langAuto")], ...Object.entries(LANGS)]} />
      <button className="btn btn-danger wide unpair"
        onClick={async () => { if (await askConfirm({ question: t("unpair_sure"), yes: t("unpair_yes"), no: t("unpair_no") })) onUnpair(); }}>{t("unpair")}</button>
    </div>
  );
}

// The settings window of the program on the PC: the same screens, connected to the PC itself.
export function PcApp() {
  const [langPref, setLangPref] = useState(() => localStorage.getItem("gg.lang") || "auto");
  const lang = detectLang(langPref);
  const t = useMemo(() => makeLiveT(lang), [lang]);
  useEffect(() => { document.documentElement.lang = lang === "en" ? "en-GB" : lang; localStorage.setItem("gg.lang", langPref); }, [lang, langPref]);
  useEffect(() => { document.body.classList.add("pc"); return () => document.body.classList.remove("pc"); }, []);
  return (
    <Frame>
      <Home t={t} lang={lang} pc appearance={{ themePref: "dark", setThemePref: () => {}, langPref, setLangPref }} />
    </Frame>
  );
}

// The phone app inside the program on the PC, for the preview and its pictures: the phone's layout and pages,
// with the PC itself as the source of the numbers. The page comes with the "pc" class on its body; it goes.
export function PhonePreview() {
  const [langPref, setLangPref] = useState(() => localStorage.getItem("gg.lang") || "auto");
  const lang = detectLang(langPref);
  const t = useMemo(() => makeLiveT(lang), [lang]);
  useEffect(() => { document.documentElement.lang = lang === "en" ? "en-GB" : lang; localStorage.setItem("gg.lang", langPref); }, [lang, langPref]);
  useEffect(() => { document.body.classList.remove("pc"); }, []);
  return (
    <Frame>
      <Home t={t} lang={lang} pcData pairing={{ name: t("pair_name_default") }} onUnpair={() => {}} onLock={() => {}}
        appearance={{ themePref: "dark", setThemePref: () => {}, langPref, setLangPref }} />
    </Frame>
  );
}

// The phone app before it is paired, inside the program on the PC, for its picture: the first screen a parent
// sees on a phone. It is the screen itself, in the phone's frame; no phone is paired from here.
export function PairPreview() {
  const lang = detectLang(localStorage.getItem("gg.lang") || "auto");
  const t = useMemo(() => makeLiveT(lang), [lang]);
  useEffect(() => { document.documentElement.lang = lang === "en" ? "en-GB" : lang; document.body.classList.remove("pc"); }, [lang]);
  return (
    <Frame>
      <Pair t={t} fromLink={null} onPaired={() => {}} />
    </Frame>
  );
}
