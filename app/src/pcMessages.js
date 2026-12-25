// Checks on a message from the PC after it opened with this phone's key: a message seen before (same id)
// or older than an hour is not believed, so a recorded state or alert cannot be shown again later.
// PCs from before 0.6.0 send no id; their messages are only checked for age.
export const MAX_AGE_MS = 60 * 60 * 1000;

// seen: a Map id -> ts kept by the connection. Returns true when the message may be used.
export function accept(msg, seen, now = Date.now()) {
  if (typeof msg?.ts !== "number" || Math.abs(now - msg.ts) > MAX_AGE_MS) return false;
  for (const [id, ts] of seen) if (Math.abs(now - ts) > MAX_AGE_MS) seen.delete(id);
  if (msg.id == null) return true;
  if (typeof msg.id !== "string" || seen.has(msg.id)) return false;
  seen.set(msg.id, msg.ts);
  return true;
}
