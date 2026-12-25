// One command id per parent action. The PC does each command id once and answers a repeat with the first
// result (service/CommandLog.cs). When the PC did not answer in time and the parent taps the same button
// again ("Try again"), the same id goes out, so the first message arriving late cannot count twice.
// Once the PC has answered, the next tap is a new action with a new id.
const READ_ONLY = new Set(["get-state", "get-report", "list-accounts", "get-alerts", "set-alerts"]);
const KEEP_MS = 10 * 60 * 1000;

const randomId = () => {
  const b = crypto.getRandomValues(new Uint8Array(12));
  return Array.from(b, (x) => x.toString(16).padStart(2, "0")).join("");
};

// What makes two taps "the same action": the command without its transport fields.
const actionKey = (msg) => {
  const { reqId, ts, id, cmdId, ...rest } = msg;
  return JSON.stringify(Object.keys(rest).sort().map((k) => [k, rest[k]]));
};

export function commandIds(newId = randomId) {
  let open = null; // { key, cmdId, at }: an action the PC has not answered yet
  return {
    // The id to send with this command, or null for commands that only read.
    idFor(msg, now = Date.now()) {
      if (READ_ONLY.has(msg.type)) return null;
      const key = actionKey(msg);
      if (open && open.key === key && now - open.at < KEEP_MS) return open.cmdId;
      open = { key, cmdId: newId(), at: now };
      return open.cmdId;
    },
    // The PC answered (done or refused): that action is finished.
    answered(cmdId) {
      if (cmdId != null && open?.cmdId === cmdId) open = null;
    },
  };
}
