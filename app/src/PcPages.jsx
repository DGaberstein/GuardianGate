import { useEffect, useState } from "react";
import { call } from "./pcBridge.js";
import { Row, Switch, Choice, Title, State } from "./Live.jsx";
import { Sign } from "./DotWords.jsx";
import { LANGS } from "./i18n.js";
import { waitText } from "./staleness.js";
import { askConfirm } from "./Confirm.jsx";
import Orb from "./Orb.jsx";

// The pages only the program on the PC has: the children's Windows accounts, the paired phones and protection.
// Everything they change goes through the program (call), which checks it and does it as the administrator.

// Every text comes from liveText.js (keys pc_*), in English and German.

function useLoad(cmd, args) {
  const [data, setData] = useState(null);
  const [error, setError] = useState("");
  const load = () => call(cmd, args).then((d) => { setData(d); setError(""); }).catch((e) => setError(e.message));
  useEffect(() => { load(); }, []); // eslint-disable-line react-hooks/exhaustive-deps
  return [data, load, error];
}

// ---------- children: linked accounts, add and remove, the web filter for the whole PC, language ----------

export function PcChildren({ t, state, appearance, send, say }) {
  const { langPref, setLangPref } = appearance;
  const [adding, setAdding] = useState(false);
  const kids = state?.children ?? [];
  const remove = async (k) => {
    if (!await askConfirm({ question: t("pc_remove_name_their_rules", { name: k.name }),
      yes: t("pc_stop_protecting_name", { name: k.name }), no: t("pc_keep_name", { name: k.name }) })) return;
    await send({ type: "unlink", childId: k.childId }, t("pc_name_removed", { name: k.name }));
  };
  return (
    <div className="page">
      <Title pc text={t("pc_children")} />
      <ul className="panel rows">
        {kids.map((k) => (
          <Row key={k.childId} title={k.name} hint={t("st_" + k.status)}>
            <button className="btn btn-danger btn-small" onClick={() => remove(k)}>{t("pc_remove")}</button>
          </Row>
        ))}
        {kids.length === 0 && <Row title={t("pc_no_child_yet")} hint={t("pc_add_your_child_s")} />}
      </ul>
      {adding
        ? <AddChild t={t} onDone={(name) => { setAdding(false); if (name) say(t("pc_name_added", { name })); send({ type: "get-state" }); }} />
        : <button className="btn btn-main wide" onClick={() => setAdding(true)}>{t("pc_add_a_child")}</button>}
      {state && (
        <>
          <h2 className="lbl">{t("dns_title")}</h2>
          <p className="fine">{t("dns_sub")}</p>
          <Choice value={state.dnsFilter ?? "off"} onChange={(level) => send({ type: "set-dns", level }, t("t_saved"))}
            options={[["off", t("dns_off")], ["malware", t("dns_malware")], ["family", t("dns_family")]]} />
        </>
      )}
      <h2 className="lbl">{t("appearance")}</h2>
      <p className="fine">{t("language")}</p>
      <Choice value={langPref} onChange={setLangPref} options={[["auto", t("langAuto")], ...Object.entries(LANGS)]} />
    </div>
  );
}

function AddChild({ t, onDone }) {
  const [accounts] = useLoad("free-accounts");
  const [pick, setPick] = useState(null);
  const [standard, setStandard] = useState(true);
  const [mode, setMode] = useState("pick");
  const [name, setName] = useState("");
  const [p1, setP1] = useState("");
  const [p2, setP2] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const chosen = accounts?.find((a) => a.sid === pick);

  const add = async () => {
    setBusy(true); setError("");
    try {
      if (mode === "new") {
        if (p1 !== p2) throw new Error(t("pc_the_two_passwords_are"));
        const r = await call("add-child", { newName: name.trim(), password: p1 });
        onDone(r.name);
      } else {
        const r = await call("add-child", { sid: pick, makeStandard: !!chosen?.isAdmin && standard });
        onDone(r.name);
      }
    } catch (e) { setError(e.message); }
    finally { setBusy(false); }
  };

  return (
    <div className="panel form">
      <h3 className="ph-h">{t("pc_add_a_child_2")}</h3>
      <div className="seg">
        <button aria-pressed={mode === "pick"} onClick={() => setMode("pick")}>{t("pc_existing_account")}</button>
        <button aria-pressed={mode === "new"} onClick={() => setMode("new")}>{t("pc_new_account")}</button>
      </div>
      {mode === "pick" ? (
        <>
          {!accounts && <p className="fine">{t("pc_loading_the_accounts")}</p>}
          {accounts?.length === 0 && <p className="fine">{t("pc_there_is_no_other")}</p>}
          <div className="accounts">
            {accounts?.map((a) => (
              <button key={a.sid} className="chip acct" aria-pressed={pick === a.sid} onClick={() => setPick(a.sid)}>
                {a.name}<small>{a.isAdmin ? t("pc_administrator") : t("pc_standard_account")}</small>
              </button>
            ))}
          </div>
          {chosen?.isAdmin && (
            <ul className="rows inset">
              <Row title={t("pc_make_it_a_standard")} hint={t("pc_recommended_an_administrator_could")}>
                <Switch label="standard" on={standard} onChange={setStandard} />
              </Row>
            </ul>
          )}
        </>
      ) : (
        <>
          <label className="labelled"><span className="lbl">{t("pc_name_shown_on_the")}</span><input className="field" value={name} maxLength={20} onChange={(e) => setName(e.target.value)} /></label>
          <label className="labelled"><span className="lbl">{t("pc_password_empty_for_none")}</span><input className="field" type="password" value={p1} onChange={(e) => setP1(e.target.value)} /></label>
          <label className="labelled"><span className="lbl">{t("pc_repeat_the_password")}</span><input className="field" type="password" value={p2} onChange={(e) => setP2(e.target.value)} /></label>
        </>
      )}
      {error && <p className="form-error" role="alert">{error}</p>}
      <div className="actions apart">
        <button className="btn" onClick={() => onDone(null)}>{t("pc_cancel")}</button>
        <button className="btn btn-main" disabled={busy || (mode === "pick" ? !pick : !name.trim())} onClick={add}>{t("pc_add")}</button>
      </div>
    </div>
  );
}

// ---------- phones: pairing with a QR code, the paired phones, the home Wi-Fi link ----------

export function PcPhones({ t, say }) {
  const [info, reload, error] = useLoad("phones");
  const [pairing, setPairing] = useState(null);
  const [busy, setBusy] = useState(false);

  const pair = async () => {
    setBusy(true);
    try { setPairing(await call("pair-phone")); reload(); }
    catch (e) { say(t("pc_the_relay_could_not") + e.message); }
    finally { setBusy(false); }
  };
  const remove = async (p) => {
    if (!await askConfirm({ question: t("pc_remove_name_it_can", { name: p.name }),
      yes: t("pc_remove_the_phone"), no: t("pc_keep_the_phone") })) return;
    try {
      const r = await call("remove-phone", { id: p.id });
      say(r?.relay === "failed"
        ? t("pc_name_can_no_longer", { name: p.name, error: r.error ?? "" })
        : t("pc_name_removed", { name: p.name }));
      reload();
    }
    catch (e) { say(e.message); }
  };
  const copy = async () => { await call("copy", { text: pairing.link }); say(t("pc_link_copied_send_it")); };

  return (
    <div className="page">
      <Title pc text={t("pc_phones")} />
      <div className="orb-row">
        <Orb t={t} />
        <div className="orb-text">
          <p className="fine">{t("pc_a_paired_phone_sees")}</p>
          {info && <p className="fine">{t("pc_words_relay", { port: info.port })}</p>}
        </div>
      </div>
      {error && <p className="form-error">{error}</p>}
      {info && <ul className="panel rows">
        {info.phones?.map((p) => (
          <Row key={p.id} title={p.name} hint={p.last ?? p.paired}>
            {p.onRelay !== false && <State kind={p.online ? "ok" : "bed"}>{p.online ? "Online" : "Offline"}</State>}
            <button className="btn btn-danger btn-small" onClick={() => remove(p)}>{t("pc_remove")}</button>
          </Row>
        ))}
        {!info.phones?.length && <Row title={t("pc_no_phone_yet")} hint={info.note} />}
      </ul>}
      {pairing ? (
        <div className="panel pairbox">
          <img src={pairing.qr} alt={t("pc_qr_code_to_pair")} width="220" height="220" />
          <div>
            <p className="fine">{t("pc_scan_it_with_the")}</p>
            <p className="paircode">{pairing.code}</p>
            <button className="btn" onClick={copy}><Sign name="link" />{t("pc_copy_link")}</button>
          </div>
        </div>
      ) : (
        <button className="btn btn-main wide" disabled={busy} onClick={pair}><Sign name="phone" />{busy ? "…" : t("pc_pair_a_phone")}</button>
      )}
      {info && (
        <>
          <h2 className="lbl">{t("pc_direct_link_on_the")}</h2>
          <ul className="panel rows">
            <Row title={t("pc_allow_the_direct_link")} hint={t("pc_for_the_installed_phone", { port: info.port })}>
              <Switch label="lan" on={info.localLink} onChange={async (v) => { await call("set-local-link", { on: v }); reload(); }} />
            </Row>
          </ul>
        </>
      )}
    </div>
  );
}

// ---------- parent PIN for the child's screen (only here on the PC, never from a phone) ----------

function ParentPinSection({ t, pinSet, reload, say }) {
  const [open, setOpen] = useState(false);
  const [p1, setP1] = useState("");
  const [p2, setP2] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const digits = (v) => v.replace(/\D/g, "").slice(0, 12);
  const close = () => { setOpen(false); setP1(""); setP2(""); setError(""); };

  const save = async () => {
    if (p1.length < 6) { setError(t("pc_the_pin_needs_6")); return; }
    if (p1 !== p2) { setError(t("pc_the_two_pins_are")); return; }
    setBusy(true); setError("");
    try { await call("set-pin", { pin: p1 }); close(); say(t("pc_pin_saved")); reload(); }
    catch (e) { setError(e.message); }
    finally { setBusy(false); }
  };
  const remove = async () => {
    if (!await askConfirm({ question: t("pc_remove_the_pin_the"),
      yes: t("pc_remove_the_pin"), no: t("pc_keep_the_pin") })) return;
    try { await call("clear-pin"); say(t("pc_pin_removed")); reload(); } catch (e) { say(e.message); }
  };

  return (
    <>
      <h2 className="lbl">{t("pc_parent_pin_for_the")}</h2>
      <p className="fine">{t("pc_use_it_on_the")}</p>
      <ul className="panel rows">
        <Row title={pinSet ? t("pc_a_pin_is_set") : t("pc_no_pin_yet")}
          hint={pinSet ? t("pc_the_child_s_screen")
            : t("pc_until_you_set_one")}>
          {!open && <button className="btn btn-small" onClick={() => setOpen(true)}>{pinSet ? t("pc_change") : t("pc_set_a_pin")}</button>}
          {pinSet && !open && <button className="btn btn-danger btn-small" onClick={remove}>{t("pc_remove")}</button>}
        </Row>
      </ul>
      {open && (
        <div className="panel form">
          <label className="labelled"><span className="lbl">{t("pc_new_pin_6_to")}</span><input className="field" type="password" inputMode="numeric" autoComplete="new-password" value={p1} onChange={(e) => setP1(digits(e.target.value))} /></label>
          <label className="labelled"><span className="lbl">{t("pc_repeat_the_pin")}</span><input className="field" type="password" inputMode="numeric" autoComplete="new-password" value={p2} onChange={(e) => setP2(digits(e.target.value))} /></label>
          {error && <p className="form-error" role="alert">{error}</p>}
          <div className="actions apart">
            <button className="btn" onClick={close}>{t("pc_cancel")}</button>
            <button className="btn btn-main" disabled={busy || !p1 || !p2} onClick={save}>{busy ? "…" : t("pc_save_pin")}</button>
          </div>
        </div>
      )}
    </>
  );
}

// ---------- protection: the checks, on or off, updates, problem reports, uninstall ----------

// Shown until the program answers; after 10 seconds (or an error) it says so and offers Retry.
function Loading({ t, title, error, onRetry }) {
  const [since, setSince] = useState(() => Date.now());
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => { const id = setInterval(() => setNow(Date.now()), 1000); return () => clearInterval(id); }, []);
  const slow = !!error || waitText(now - since, "offline", true) !== "waiting";
  return (
    <div className="page">
      <Title pc text={title} />
      <p className="fine" role="status">{slow
        ? t("pc_guardiangate_on_this_pc")
        : t("pc_loading")}</p>
      {slow && <button className="btn wide" onClick={() => { setSince(Date.now()); setNow(Date.now()); onRetry(); }}>{t("pc_try_again")}</button>}
    </div>
  );
}

export function PcProtection({ t, say }) {
  const [info, reload, error] = useLoad("protection");
  if (!info) return <Loading t={t} title={t("pc_protection")} error={error} onRetry={reload} />;

  const toggle = async () => {
    if (info.on && !await askConfirm({ question: t("pc_turn_protection_off_until"),
      yes: t("pc_turn_protection_off"), no: t("pc_keep_protection_on") })) return;
    try { await call("set-protection", { on: !info.on }); reload(); } catch (e) { say(e.message); }
  };

  return (
    <div className="page">
      <Title pc text={t("pc_protection")} />
      <ul className="panel rows">
        {info.checks.map((c) => <Row key={c.text} title={c.text}><State kind={c.ok ? "ok" : "up"}>{c.ok ? "OK" : t("pc_check")}</State></Row>)}
      </ul>
      <div className="actions">
        <button className={"btn" + (info.on ? "" : " btn-main")} onClick={toggle}>{info.on ? t("pc_turn_protection_off") : t("pc_turn_protection_on")}</button>
        <button className="btn btn-danger" onClick={() => call("open-uninstall")}>{t("pc_uninstall")}</button>
      </div>
      <h2 className="lbl">{t("pc_updates")}</h2>
      <ul className="panel rows">
        <Row title={t("pc_install_updates_automatically")} hint={t("pc_version_version_settings_rules", { version: info.version })}>
          <Switch label="updates" on={info.autoUpdate} onChange={async (v) => { await call("set-auto-update", { on: v }); reload(); }} />
        </Row>
      </ul>
      {/* a program that can name the app in front says so (an older one does not) */}
      {info.showAppNow != null && (
        <>
          <h2 className="lbl">{t("pc_what_you_see")}</h2>
          <ul className="panel rows">
            <Row title={t("now_show")} hint={t("pc_now_show_hint")}>
              <Switch label={t("now_show")} on={info.showAppNow}
                onChange={async (v) => { try { await call("phone", { type: "set-options", showAppNow: v }); reload(); } catch (e) { say(e.message); } }} />
            </Row>
          </ul>
        </>
      )}
      <h2 className="lbl">{t("pc_after_time_is_up")}</h2>
      <p className="fine">{t("pc_the_pc_first_goes")}</p>
      <ul className="panel rows">
        <Row below title={t("pc_close_the_child_s")}
          hint={info.signOutAfterMinutes > 0
            ? t("pc_n_minutes_after_the", { n: info.signOutAfterMinutes })
            : t("pc_never_downloads_games_and")}>
          <Choice value={info.signOutAfterMinutes} options={[[0, t("pc_never")], [5, "5"], [10, "10"], [30, "30"], [60, "60"]]}
            onChange={async (v) => { try { await call("phone", { type: "set-options", signOutAfterMinutes: v }); reload(); } catch (e) { say(e.message); } }} />
        </Row>
      </ul>
      <ParentPinSection t={t} pinSet={info.pinSet} reload={reload} say={say} />
      <h2 className="lbl">{t("pc_problem_reports")}</h2>
      <p className="fine">{t("pc_if_something_goes_wrong")}</p>
      <ul className="panel rows">
        {info.reports.map((r) => (
          <Row key={r.path} title={r.title} hint={r.error}>
            <button className="btn btn-small" onClick={async () => { await call("copy", { text: r.text }); say(t("pc_report_copied")); }}>{t("pc_copy")}</button>
            <button className="btn btn-main btn-small" onClick={() => call("report", { text: r.text })}>{t("pc_report")}</button>
          </Row>
        ))}
        {info.reports.length === 0 && <Row title={t("pc_no_problems_so_far")} />}
      </ul>
    </div>
  );
}
