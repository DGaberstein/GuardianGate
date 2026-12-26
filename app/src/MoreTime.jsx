import { useState } from "react";

const MINUTES = [15, 30, 60];
const REASONS = ["homework", "game", "call", "other"];
export const MAX_ASKS_PER_DAY = 3;

// What the child sees on their PC. One open request at a time, a few requests per day.
export function ChildAsk({ t, req, asksLeft, onSend, onWithdraw, onDismiss }) {
  const [open, setOpen] = useState(false);
  const [minutes, setMinutes] = useState(30);
  const [reason, setReason] = useState("homework");
  const [note, setNote] = useState("");

  if (req?.status === "pending") {
    return (
      <div className="panel ask" role="status">
        <p><b>{t("ask_waiting")}</b></p>
        <p className="fine">{t("req_title_child", { n: req.minutes })}</p>
        <button className="btn" onClick={onWithdraw}>{t("ask_withdraw")}</button>
      </div>
    );
  }

  if (req?.status === "approved" || req?.status === "denied") {
    const yes = req.status === "approved";
    return (
      <div className="panel ask" role="status">
        <p><b>{yes ? t("ask_yes", { n: req.given }) : t("ask_no")}</b></p>
        {!yes && <p className="fine">{t("req_reply_no")}</p>}
        <button className="btn" onClick={onDismiss}>{t("ask_ok")}</button>
      </div>
    );
  }

  if (asksLeft <= 0) return <p className="fine">{t("ask_none")}</p>;

  if (!open) {
    return (
      <div className="ask-row">
        <button className="btn btn-main" onClick={() => setOpen(true)}>{t("ask_button")}</button>
        <span className="fine">{t.tp("ask_left", asksLeft)}</span>
      </div>
    );
  }

  const send = () => {
    onSend({ minutes, reason, note: note.trim() });
    setOpen(false);
    setNote("");
  };

  return (
    <div className="panel form">
      <h3 className="lbl">{t("ask_title")}</h3>
      <div className="seg" role="group" aria-label={t("ask_title")}>
        {MINUTES.map((m) => (
          <button key={m} aria-pressed={minutes === m} onClick={() => setMinutes(m)}>{t("ask_min", { n: m })}</button>
        ))}
      </div>
      <h3 className="lbl">{t("ask_why")}</h3>
      <div className="seg" role="group" aria-label={t("ask_why")}>
        {REASONS.map((r) => (
          <button key={r} aria-pressed={reason === r} onClick={() => setReason(r)}>{t("reason_" + r)}</button>
        ))}
      </div>
      <input className="field" value={note} onChange={(e) => setNote(e.target.value)} maxLength={80} placeholder={t("ask_note_ph")} aria-label={t("ask_note_ph")} />
      <div className="actions apart">
        <button className="btn" onClick={() => setOpen(false)}>{t("cancel")}</button>
        <button className="btn btn-main" onClick={send}>{t("ask_send")}</button>
      </div>
    </div>
  );
}

// What the parent sees on the Today tab: the child's request, with the answers as buttons.
export function ParentRequest({ t, name, req, onGive, onDeny, busy = false }) {
  if (req?.status !== "pending") return null;
  const less = req.minutes > 15 ? 15 : null;
  return (
    <div className="panel request" role="alert">
      <p className="request-title"><i className="led" aria-hidden="true" />{t("req_title", { name, min: req.minutes })}</p>
      <p className="fine">
        {t("req_reason", { reason: t("reason_" + req.reason) })}{req.note ? `: "${req.note}"` : ""}
      </p>
      <div className="actions">
        <button className="btn btn-main" disabled={busy} onClick={() => onGive(req.minutes)}>{t("req_approve", { n: req.minutes })}</button>
        {less && <button className="btn" disabled={busy} onClick={() => onGive(less)}>{t("req_less", { n: less })}</button>}
        <button className="btn" disabled={busy} onClick={onDeny}>{t("req_deny")}</button>
      </div>
    </div>
  );
}
