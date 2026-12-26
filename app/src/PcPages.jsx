import { useEffect, useState } from "react";
import { call } from "./pcBridge.js";
import { Row, Switch, Choice } from "./Live.jsx";
import { LANGS } from "./i18n.js";
import { waitText } from "./staleness.js";
import { askConfirm } from "./Confirm.jsx";

// The pages only the program on the PC has: the children's Windows accounts, the paired phones and protection.
// Everything they change goes through the program (call), which checks it and does it as the administrator.

const de = () => document.documentElement.lang.startsWith("de");
const L = (en, deText) => (de() ? deText : en);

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
    if (!await askConfirm({ question: L(`Remove ${k.name}? Their rules end at once; the Windows account stays.`, `${k.name} entfernen? Die Regeln enden sofort; das Windows-Konto bleibt.`),
      yes: L(`Stop protecting ${k.name}`, `${k.name} nicht mehr schützen`), no: L(`Keep ${k.name}`, `${k.name} behalten`) })) return;
    await send({ type: "unlink", childId: k.childId }, L(`${k.name} removed.`, `${k.name} entfernt.`));
  };
  return (
    <div className="view on">
      <h1 style={{ marginBottom: 14 }}>{L("Children", "Kinder")}</h1>
      <ul className="list">
        {kids.map((k) => (
          <Row key={k.childId} title={k.name} hint={t("st_" + k.status)}>
            <button className="btn alt danger small" onClick={() => remove(k)}>{L("Remove", "Entfernen")}</button>
          </Row>
        ))}
        {kids.length === 0 && <Row title={L("No child yet", "Noch kein Kind")} hint={L("Add your child's Windows account.", "Füge das Windows-Konto deines Kindes hinzu.")} />}
      </ul>
      {adding
        ? <AddChild onDone={(name) => { setAdding(false); if (name) say(L(`${name} added.`, `${name} hinzugefügt.`)); send({ type: "get-state" }); }} />
        : <button className="btn" style={{ width: "100%", marginTop: 14 }} onClick={() => setAdding(true)}>{L("+ Add a child", "+ Kind hinzufügen")}</button>}
      {state && (
        <>
          <h2>{t("dns_title")}</h2>
          <p className="sub">{t("dns_sub")}</p>
          <Choice value={state.dnsFilter ?? "off"} onChange={(level) => send({ type: "set-dns", level }, t("t_saved"))}
            options={[["off", t("dns_off")], ["malware", t("dns_malware")], ["family", t("dns_family")]]} />
        </>
      )}
      <h2>{t("appearance")}</h2>
      <p className="sub" style={{ marginBottom: 0 }}>{t("language")}</p>
      <Choice value={langPref} onChange={setLangPref} options={[["auto", t("langAuto")], ...Object.entries(LANGS)]} />
    </div>
  );
}

function AddChild({ onDone }) {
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
        if (p1 !== p2) throw new Error(L("The two passwords are not the same.", "Die beiden Passwörter sind nicht gleich."));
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
    <div className="ask form" style={{ marginTop: 14 }}>
      <h3>{L("Add a child", "Kind hinzufügen")}</h3>
      <div className="seg">
        <button aria-pressed={mode === "pick"} onClick={() => setMode("pick")}>{L("Existing account", "Vorhandenes Konto")}</button>
        <button aria-pressed={mode === "new"} onClick={() => setMode("new")}>{L("New account", "Neues Konto")}</button>
      </div>
      {mode === "pick" ? (
        <>
          {!accounts && <p className="sub">{L("Loading the accounts…", "Konten werden geladen…")}</p>}
          {accounts?.length === 0 && <p className="sub">{L("There is no other account on this PC. Create a new one.", "Auf diesem PC gibt es kein anderes Konto. Lege ein neues an.")}</p>}
          <div className="accounts">
            {accounts?.map((a) => (
              <button key={a.sid} className="acct" aria-pressed={pick === a.sid} onClick={() => setPick(a.sid)}>
                {a.name}<small>{a.isAdmin ? L("Administrator", "Administrator") : L("Standard account", "Standard-Konto")}</small>
              </button>
            ))}
          </div>
          {chosen?.isAdmin && (
            <ul className="list" style={{ marginTop: 12 }}>
              <Row title={L("Make it a standard account", "In ein Standard-Konto umwandeln")} hint={L("Recommended: an administrator could switch GuardianGate off.", "Empfohlen: Ein Administrator könnte GuardianGate ausschalten.")}>
                <Switch label="standard" on={standard} onChange={setStandard} />
              </Row>
            </ul>
          )}
        </>
      ) : (
        <>
          <label className="field"><span>{L("Name (shown on the sign-in screen)", "Name (so steht es beim Anmelden)")}</span><input value={name} maxLength={20} onChange={(e) => setName(e.target.value)} /></label>
          <label className="field"><span>{L("Password (empty for none)", "Passwort (leer für keins)")}</span><input type="password" value={p1} onChange={(e) => setP1(e.target.value)} /></label>
          <label className="field"><span>{L("Repeat the password", "Passwort wiederholen")}</span><input type="password" value={p2} onChange={(e) => setP2(e.target.value)} /></label>
        </>
      )}
      {error && <p className="err" role="alert">{error}</p>}
      <div className="ask-actions" style={{ justifyContent: "space-between" }}>
        <button className="btn alt" onClick={() => onDone(null)}>{L("Cancel", "Abbrechen")}</button>
        <button className="btn" disabled={busy || (mode === "pick" ? !pick : !name.trim())} onClick={add}>{L("Add", "Hinzufügen")}</button>
      </div>
    </div>
  );
}

// ---------- phones: pairing with a QR code, the paired phones, the home Wi-Fi link ----------

export function PcPhones({ say }) {
  const [info, reload, error] = useLoad("phones");
  const [pairing, setPairing] = useState(null);
  const [busy, setBusy] = useState(false);

  const pair = async () => {
    setBusy(true);
    try { setPairing(await call("pair-phone")); reload(); }
    catch (e) { say(L("The relay could not be reached: ", "Das Relay ist nicht erreichbar: ") + e.message); }
    finally { setBusy(false); }
  };
  const remove = async (p) => {
    if (!await askConfirm({ question: L(`Remove "${p.name}"? It can no longer see or change anything.`, `"${p.name}" entfernen? Es kann dann nichts mehr sehen oder ändern.`),
      yes: L("Remove the phone", "Handy entfernen"), no: L("Keep the phone", "Handy behalten") })) return;
    try {
      const r = await call("remove-phone", { id: p.id });
      say(r?.relay === "failed"
        ? L(`${p.name} can no longer change anything on this PC. The relay could not be reached, so it may still show as paired there: ${r.error ?? ""}`, `${p.name} kann auf diesem PC nichts mehr ändern. Das Relay war nicht erreichbar, dort kann es noch als gekoppelt erscheinen: ${r.error ?? ""}`)
        : L(`${p.name} removed.`, `${p.name} entfernt.`));
      reload();
    }
    catch (e) { say(e.message); }
  };
  const copy = async () => { await call("copy", { text: pairing.link }); say(L("Link copied. Send it only to your own phone.", "Link kopiert. Schick ihn nur an dein eigenes Handy.")); };

  return (
    <div className="view on">
      <h1 style={{ marginBottom: 14 }}>{L("Phones", "Handys")}</h1>
      <p className="sub">{L("A paired phone sees the time used and can change the rules from anywhere. Messages between phone and PC are end-to-end encrypted.", "Ein gekoppeltes Handy sieht die genutzte Zeit und kann die Regeln von überall ändern. Nachrichten zwischen Handy und PC sind Ende-zu-Ende-verschlüsselt.")}</p>
      {error && <p className="err">{error}</p>}
      <ul className="list">
        {info?.phones?.map((p) => (
          <Row key={p.id} title={p.name} hint={p.last ?? p.paired}>
            {p.onRelay !== false && <span className={"tag" + (p.online ? "" : " warn")}>{p.online ? "Online" : "Offline"}</span>}
            <button className="btn alt danger small" onClick={() => remove(p)}>{L("Remove", "Entfernen")}</button>
          </Row>
        ))}
        {info && !info.phones?.length && <Row title={L("No phone yet", "Noch kein Handy")} hint={info.note} />}
      </ul>
      {pairing ? (
        <div className="pairbox">
          <img src={pairing.qr} alt={L("QR code to pair a phone", "QR-Code zum Koppeln eines Handys")} width="220" height="220" />
          <div>
            <p className="sub">{L("Scan it with the phone's camera within 10 minutes. It works once.", "Scanne ihn innerhalb von 10 Minuten mit der Kamera des Handys. Er funktioniert einmal.")}</p>
            <p className="code">{pairing.code}</p>
            <button className="btn alt" onClick={copy}>{L("Copy link", "Link kopieren")}</button>
          </div>
        </div>
      ) : (
        <button className="btn" style={{ width: "100%", marginTop: 14 }} disabled={busy} onClick={pair}>{busy ? "…" : L("Pair a phone", "Handy koppeln")}</button>
      )}
      {info && (
        <>
          <h2>{L("Direct link on the home Wi-Fi", "Direkte Verbindung im WLAN zu Hause")}</h2>
          <ul className="list">
            <Row title={L("Allow the direct link", "Direkte Verbindung erlauben")} hint={L(`For the installed phone app: works at home also without internet (port ${info.port}).`, `Für die installierte Handy-App: geht zu Hause auch ohne Internet (Port ${info.port}).`)}>
              <Switch label="lan" on={info.localLink} onChange={async (v) => { await call("set-local-link", { on: v }); reload(); }} />
            </Row>
          </ul>
        </>
      )}
    </div>
  );
}

// ---------- parent PIN for the child's screen (only here on the PC, never from a phone) ----------

function ParentPinSection({ pinSet, reload, say }) {
  const [open, setOpen] = useState(false);
  const [p1, setP1] = useState("");
  const [p2, setP2] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const digits = (v) => v.replace(/\D/g, "").slice(0, 12);
  const close = () => { setOpen(false); setP1(""); setP2(""); setError(""); };

  const save = async () => {
    if (p1.length < 6) { setError(L("The PIN needs 6 to 12 digits.", "Die PIN braucht 6 bis 12 Ziffern.")); return; }
    if (p1 !== p2) { setError(L("The two PINs are not the same.", "Die beiden PINs sind nicht gleich.")); return; }
    setBusy(true); setError("");
    try { await call("set-pin", { pin: p1 }); close(); say(L("PIN saved.", "PIN gespeichert.")); reload(); }
    catch (e) { setError(e.message); }
    finally { setBusy(false); }
  };
  const remove = async () => {
    if (!await askConfirm({ question: L("Remove the PIN? The child's screen then asks for a Windows administrator password again.", "PIN entfernen? Der Bildschirm des Kindes fragt dann wieder nach einem Windows-Administratorpasswort."),
      yes: L("Remove the PIN", "PIN entfernen"), no: L("Keep the PIN", "PIN behalten") })) return;
    try { await call("clear-pin"); say(L("PIN removed.", "PIN entfernt.")); reload(); } catch (e) { say(e.message); }
  };

  return (
    <>
      <h2>{L("Parent PIN for the child's screen", "Eltern-PIN für den Bildschirm des Kindes")}</h2>
      <p className="sub">{L("Use it on the child's PC instead of your Windows password. It can only unlock or give more time.", "Nutze sie auf dem PC des Kindes statt deines Windows-Passworts. Sie kann nur entsperren oder mehr Zeit geben.")}</p>
      <ul className="list">
        <Row title={pinSet ? L("A PIN is set", "Eine PIN ist gesetzt") : L("No PIN yet", "Noch keine PIN")}
          hint={pinSet ? L("The child's screen asks for the PIN, not for a Windows password.", "Der Bildschirm des Kindes fragt nach der PIN, nicht nach einem Windows-Passwort.")
            : L("Until you set one, the child's screen asks for a Windows administrator password.", "Bis du eine setzt, fragt der Bildschirm des Kindes nach einem Windows-Administratorpasswort.")}>
          {!open && <button className="btn alt small" onClick={() => setOpen(true)}>{pinSet ? L("Change", "Ändern") : L("Set a PIN", "PIN setzen")}</button>}
          {pinSet && !open && <button className="btn alt danger small" onClick={remove}>{L("Remove", "Entfernen")}</button>}
        </Row>
      </ul>
      {open && (
        <div className="ask form" style={{ marginTop: 14 }}>
          <label className="field"><span>{L("New PIN (6 to 12 digits)", "Neue PIN (6 bis 12 Ziffern)")}</span><input type="password" inputMode="numeric" autoComplete="new-password" value={p1} onChange={(e) => setP1(digits(e.target.value))} /></label>
          <label className="field"><span>{L("Repeat the PIN", "PIN wiederholen")}</span><input type="password" inputMode="numeric" autoComplete="new-password" value={p2} onChange={(e) => setP2(digits(e.target.value))} /></label>
          {error && <p className="err" role="alert">{error}</p>}
          <div className="ask-actions" style={{ justifyContent: "space-between" }}>
            <button className="btn alt" onClick={close}>{L("Cancel", "Abbrechen")}</button>
            <button className="btn" disabled={busy || !p1 || !p2} onClick={save}>{busy ? "…" : L("Save PIN", "PIN speichern")}</button>
          </div>
        </div>
      )}
    </>
  );
}

// ---------- protection: the checks, on or off, updates, problem reports, uninstall ----------

// Shown until the program answers; after 10 seconds (or an error) it says so and offers Retry.
function Loading({ title, error, onRetry }) {
  const [since, setSince] = useState(() => Date.now());
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => { const id = setInterval(() => setNow(Date.now()), 1000); return () => clearInterval(id); }, []);
  const slow = !!error || waitText(now - since, "offline", true) !== "waiting";
  return (
    <div className="view on">
      <h1>{title}</h1>
      <p className="sub" role="status">{slow
        ? L("GuardianGate on this PC does not answer. Try again, or restart the PC.", "GuardianGate auf diesem PC antwortet nicht. Versuche es nochmal oder starte den PC neu.")
        : L("Loading…", "Lädt…")}</p>
      {slow && <button className="btn alt" style={{ width: "100%", marginTop: 12 }} onClick={() => { setSince(Date.now()); setNow(Date.now()); onRetry(); }}>{L("Try again", "Nochmal versuchen")}</button>}
    </div>
  );
}

export function PcProtection({ say }) {
  const [info, reload, error] = useLoad("protection");
  if (!info) return <Loading title={L("Protection", "Schutz")} error={error} onRetry={reload} />;

  const toggle = async () => {
    if (info.on && !await askConfirm({ question: L("Turn protection off? Until you turn it on again there are no time limits, bedtimes or website rules on this PC.", "Schutz ausschalten? Bis du ihn wieder einschaltest, gibt es auf diesem PC keine Zeitlimits, Schlafenszeiten oder Webseiten-Regeln."),
      yes: L("Turn protection off", "Schutz ausschalten"), no: L("Keep protection on", "Schutz anlassen") })) return;
    try { await call("set-protection", { on: !info.on }); reload(); } catch (e) { say(e.message); }
  };

  return (
    <div className="view on">
      <h1 style={{ marginBottom: 14 }}>{L("Protection", "Schutz")}</h1>
      <ul className="list">
        {info.checks.map((c) => <Row key={c.text} title={c.text}><span className={"tag" + (c.ok ? "" : " bad")}>{c.ok ? "OK" : L("Check", "Prüfen")}</span></Row>)}
      </ul>
      <div className="actions" style={{ marginTop: 14 }}>
        <button className={"btn" + (info.on ? " alt" : "")} onClick={toggle}>{info.on ? L("Turn protection off", "Schutz ausschalten") : L("Turn protection on", "Schutz einschalten")}</button>
        <button className="btn alt danger" onClick={() => call("open-uninstall")}>{L("Uninstall…", "Deinstallieren…")}</button>
      </div>
      <h2>{L("Updates", "Updates")}</h2>
      <ul className="list">
        <Row title={L("Install updates automatically", "Updates automatisch installieren")} hint={L(`Version ${info.version}. Settings, rules and phones stay as they are; a copy is saved before each update.`, `Version ${info.version}. Einstellungen, Regeln und Handys bleiben; vor jedem Update wird eine Kopie gespeichert.`)}>
          <Switch label="updates" on={info.autoUpdate} onChange={async (v) => { await call("set-auto-update", { on: v }); reload(); }} />
        </Row>
      </ul>
      <h2>{L("After time is up", "Wenn die Zeit um ist")}</h2>
      <p className="sub">{L("The PC first goes to the sign-in screen; the child's programs stay open there. Saving is not possible while the notice is up.", "Der PC wechselt zuerst zum Anmeldebildschirm; die Programme des Kindes bleiben dort offen. Speichern geht nicht, solange der Hinweis zu sehen ist.")}</p>
      <ul className="list">
        <Row title={L("Close the child's programs (minutes)", "Programme des Kindes schließen (Minuten)")}
          hint={info.signOutAfterMinutes > 0
            ? L(`${info.signOutAfterMinutes} minutes after the PC signs out, GuardianGate signs the child out for real. Unsaved work is lost.`, `${info.signOutAfterMinutes} Minuten nach dem Abmelden meldet GuardianGate das Kind wirklich ab. Nicht Gespeichertes geht verloren.`)
            : L("Never: downloads, games and music keep running behind the sign-in screen.", "Nie: Downloads, Spiele und Musik laufen hinter dem Anmeldebildschirm weiter.")}>
          <Choice value={info.signOutAfterMinutes} options={[[0, L("Never", "Nie")], [5, "5"], [10, "10"], [30, "30"], [60, "60"]]}
            onChange={async (v) => { try { await call("phone", { type: "set-options", signOutAfterMinutes: v }); reload(); } catch (e) { say(e.message); } }} />
        </Row>
      </ul>
      <ParentPinSection pinSet={info.pinSet} reload={reload} say={say} />
      <h2>{L("Problem reports", "Problemberichte")}</h2>
      <p className="sub">{L("If something goes wrong, GuardianGate writes a short report (no passwords, rules or names).", "Wenn etwas schiefgeht, schreibt GuardianGate einen kurzen Bericht (ohne Passwörter, Regeln oder Namen).")}</p>
      <ul className="list">
        {info.reports.map((r) => (
          <Row key={r.path} title={r.title} hint={r.error}>
            <button className="btn alt small" onClick={async () => { await call("copy", { text: r.text }); say(L("Report copied.", "Bericht kopiert.")); }}>{L("Copy", "Kopieren")}</button>
            <button className="btn small" onClick={() => call("report", { text: r.text })}>{L("Report", "Melden")}</button>
          </Row>
        ))}
        {info.reports.length === 0 && <Row title={L("No problems so far.", "Bisher keine Probleme.")} />}
      </ul>
    </div>
  );
}
