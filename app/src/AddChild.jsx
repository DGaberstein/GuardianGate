import { useState } from "react";
import { PRESETS, PCS, COLORS } from "./data.js";

const STEPS = ["step_who", "step_pcs", "step_confirm"];

export default function AddChild({ t, onDone, onCancel }) {
  const [step, setStep] = useState(0);
  const [name, setName] = useState("");
  const [color, setColor] = useState(COLORS[0]);
  const [preset, setPreset] = useState("mid");
  const [picks, setPicks] = useState({});
  const [fix, setFix] = useState({});
  const [detail, setDetail] = useState(false);

  const setPick = (pc, value) => setPicks((p) => ({ ...p, [pc]: p[pc] === value ? "" : value }));
  const chosen = PCS.filter((pc) => picks[pc.id]);
  const accountOf = (pc) => pc.accounts.find((a) => a.name === picks[pc.id]);
  const blocked = chosen.filter((pc) => accountOf(pc)?.type === "Administrator" && !fix[pc.id]);
  const cleanName = name.trim();
  const canNext = step === 0 ? cleanName.length > 0 : step === 1 ? chosen.length > 0 && blocked.length === 0 : true;
  const rule = PRESETS.find((p) => p.id === preset);
  const typeLabel = (type) => t(type === "Administrator" ? "administrator" : "standard");

  const plan = chosen.flatMap((pc) => {
    if (picks[pc.id] === "__new") return [t("planCreate", { name: cleanName, pc: pc.name })];
    const a = accountOf(pc);
    const lines = [t("planLink", { account: a.name, pc: pc.name })];
    if (a.type === "Administrator") lines.push(t("planDemote", { account: a.name }));
    return lines;
  });

  const finish = () =>
    onDone({
      id: cleanName.toLowerCase() + Date.now(),
      name: cleanName,
      color,
      limit: rule.limit,
      links: chosen.map((pc) => ({ pc: pc.id, account: picks[pc.id] === "__new" ? cleanName : picks[pc.id], used: 0 })),
    });

  return (
    <div className="view on addchild">
      <ol className="steps" aria-label={t("progress")}>
        {STEPS.map((s, i) => (
          <li key={s} className={i < step ? "done" : i === step ? "now" : ""} aria-current={i === step ? "step" : undefined}>
            <span>{i < step ? "\u2713" : i + 1}</span>{t(s)}
          </li>
        ))}
      </ol>

      {step === 0 && (
        <>
          <h1>{t("whoTitle")}</h1>
          <div className="preview-avatar" style={{ background: color }}>{cleanName ? cleanName[0].toUpperCase() : "?"}</div>
          <label className="field">{t("nameLabel")}
            <input value={name} onChange={(e) => setName(e.target.value)} placeholder={t("namePh")} autoFocus maxLength={20} />
          </label>
          <div className="swatches" role="radiogroup" aria-label={t("colour")}>
            {COLORS.map((c) => (
              <button key={c} role="radio" aria-checked={c === color} aria-label={t("pickColour")} className="swatch" style={{ background: c }} onClick={() => setColor(c)} />
            ))}
          </div>
          <h2>{t("startRules")}</h2>
          <p className="sub">{t("startRulesSub")}</p>
          <div className="cards">
            {PRESETS.map((p) => (
              <button key={p.id} className="card" aria-pressed={preset === p.id} onClick={() => setPreset(p.id)}>
                <b>{t("preset_" + p.id)}</b>
                <span>{t("perDay", { limit: t.fmt(p.limit) })}</span>
                <small>{t("preset_" + p.id + "_note")}</small>
              </button>
            ))}
          </div>
        </>
      )}

      {step === 1 && (
        <>
          <h1>{t("pcsTitle", { name: cleanName })}</h1>
          <p className="sub">{t("pcsSub")}</p>
          {PCS.map((pc) => {
            const a = accountOf(pc);
            return (
              <div key={pc.id} className={"pccard" + (picks[pc.id] ? " on" : "")}>
                <h2>{pc.name}</h2>
                <div className="accounts">
                  {pc.accounts.filter((x) => !x.parent).map((x) => (
                    <button key={x.sid} className="acct" aria-pressed={picks[pc.id] === x.name} onClick={() => setPick(pc.id, x.name)}>
                      {x.name}<small>{typeLabel(x.type)}</small>
                    </button>
                  ))}
                  <button className="acct new" aria-pressed={picks[pc.id] === "__new"} onClick={() => setPick(pc.id, "__new")}>
                    {t("newAccount")}<small>{t("standard")}</small>
                  </button>
                </div>
                {a?.type === "Administrator" && (
                  <label className="warnbox">
                    <input type="checkbox" checked={!!fix[pc.id]} onChange={(e) => setFix((f) => ({ ...f, [pc.id]: e.target.checked }))} />
                    <span><b>{t("adminWarnA", { account: a.name })}</b>{t("adminWarnB")}</span>
                  </label>
                )}
              </div>
            );
          })}
        </>
      )}

      {step === 2 && (
        <>
          <h1>{t("readyTitle", { name: cleanName })}</h1>
          <p className="sub">{t("readySub")}</p>
          <div className="summary">
            <div className="avatar" style={{ background: color }}>{cleanName[0].toUpperCase()}</div>
            <div><b>{cleanName}</b><small>{t("summaryLine", { limit: t.fmt(rule.limit) })}</small></div>
          </div>
          <ol className="plan">{plan.map((line) => <li key={line}>{line}</li>)}</ol>
          <button className="linkbtn" onClick={() => setDetail(!detail)} aria-expanded={detail}>
            {detail ? t("hideHow") : t("showHow")}
          </button>
          {detail && (
            <div className="detail">
              <p><b>{t("how1h")}</b>{t("how1")}</p>
              <p><b>{t("how2h")}</b>{t("how2")}</p>
              <p><b>{t("how3h")}</b>{t("how3")}</p>
              <p><b>{t("how4h")}</b>{t("how4")}</p>
            </div>
          )}
        </>
      )}

      <div className="actions" style={{ marginTop: 22, gridTemplateColumns: "1fr 1.6fr" }}>
        <button className="btn alt" onClick={step === 0 ? onCancel : () => setStep(step - 1)}>{step === 0 ? t("cancel") : t("back")}</button>
        {step < 2 ? (
          <button className="btn" disabled={!canNext} onClick={() => setStep(step + 1)}>{t("continue")}</button>
        ) : (
          <button className="btn" onClick={finish}>{t("confirm")}</button>
        )}
      </div>
    </div>
  );
}
