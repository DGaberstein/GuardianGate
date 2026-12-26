// The question box before a change that cannot be undone at once (Confirm.jsx): the safe answer comes first,
// has the focus and is what Esc gives; both buttons say what they do, never just "OK" or "Yes".
const GENERIC = new Set(["", "ok", "yes", "no", "cancel", "ja", "nein", "abbrechen"]);

export function confirmModel({ title = null, question, yes, no }) {
  for (const label of [yes, no]) {
    if (GENERIC.has(String(label ?? "").trim().toLowerCase())) throw new Error("name the button after its action: " + label);
  }
  return {
    title: title || null,
    question,
    focus: "no",
    escape: false,
    buttons: [
      { id: "no", label: no, danger: false },
      { id: "yes", label: yes, danger: true },
    ],
  };
}
