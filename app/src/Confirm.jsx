import { useEffect, useRef, useState } from "react";
import { confirmModel } from "./confirmModel.js";

// One styled question box for the phone app and the settings window, instead of the browser's own one.
// askConfirm({ title, question, yes, no }) resolves true only for the action button; Esc, a click beside the box
// and the focused first button give the safe answer.
let show = null;

export function askConfirm(options) {
  const model = confirmModel(options);
  if (!show) return Promise.resolve(false);
  return new Promise((resolve) => show({ model, resolve }));
}

export function ConfirmHost() {
  const [open, setOpen] = useState(null);
  const safe = useRef(null);
  useEffect(() => {
    show = setOpen;
    return () => { if (show === setOpen) show = null; };
  }, []);
  useEffect(() => { if (open) safe.current?.focus(); }, [open]);
  if (!open) return null;
  const { model, resolve } = open;
  const answer = (yes) => { setOpen(null); resolve(yes); };
  return (
    <div className="pinsheet confirm" role="presentation" onClick={(e) => { if (e.target === e.currentTarget) answer(model.escape); }}>
      <div className="sheet" role="alertdialog" aria-modal="true" aria-labelledby="confirm-q"
        onKeyDown={(e) => { if (e.key === "Escape") { e.preventDefault(); answer(model.escape); } }}>
        {model.title && <h2>{model.title}</h2>}
        <p id="confirm-q">{model.question}</p>
        <div className="actions">
          {model.buttons.map((b) => (
            <button key={b.id} ref={b.id === model.focus ? safe : undefined} type="button"
              className={"btn" + (b.danger ? " alt danger" : "")} onClick={() => answer(b.id === "yes")}>{b.label}</button>
          ))}
        </div>
      </div>
    </div>
  );
}
