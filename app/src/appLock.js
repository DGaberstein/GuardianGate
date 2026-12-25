// PINs on the phone.
// 1. The app lock: an optional code that has to be typed before the app shows anything, so a child who picks up
//    the parent's phone cannot change the rules. Only a salted PBKDF2-SHA256 hash is kept (localStorage).
//    5 wrong tries: 1 minute wait.
// 2. Which commands need the parent PIN of the PC (service/CommandHandler.cs NeedsPin): the PIN is asked for
//    each time and sent with that command only; it is never stored here.

const KEY = "gg.lock";
const TRIES = "gg.lock.tries";
export const LOCK_ITERATIONS = 150000;
export const MAX_TRIES = 5;
export const WAIT_MS = 60 * 1000;

const hex = (bytes) => Array.from(new Uint8Array(bytes), (b) => b.toString(16).padStart(2, "0")).join("");
const unhex = (s) => Uint8Array.from(s.match(/../g) ?? [], (h) => parseInt(h, 16));

export const validCode = (code) => /^\d{4,12}$/.test(String(code ?? ""));

async function derive(code, salt, iterations) {
  const key = await crypto.subtle.importKey("raw", new TextEncoder().encode(code), "PBKDF2", false, ["deriveBits"]);
  return hex(await crypto.subtle.deriveBits({ name: "PBKDF2", hash: "SHA-256", salt, iterations }, key, 256));
}

const read = (store, key) => { try { return JSON.parse(store.getItem(key) ?? "null"); } catch { return null; } };

export function lockIsSet(store = localStorage) {
  const l = read(store, KEY);
  return !!(l && l.salt && l.hash);
}

export async function setLock(code, store = localStorage) {
  if (!validCode(code)) throw new Error("code");
  const salt = crypto.getRandomValues(new Uint8Array(16));
  const hash = await derive(code, salt, LOCK_ITERATIONS);
  store.setItem(KEY, JSON.stringify({ salt: hex(salt), hash, iterations: LOCK_ITERATIONS }));
  store.removeItem(TRIES);
}

export function clearLock(store = localStorage) {
  store.removeItem(KEY);
  store.removeItem(TRIES);
}

// { ok: true } or { ok: false, waitMs } (waitMs > 0 while the wait after 5 wrong tries runs).
export async function tryUnlock(code, store = localStorage, now = Date.now()) {
  const lock = read(store, KEY);
  if (!lock) return { ok: true };
  const tries = read(store, TRIES) ?? { count: 0, until: 0 };
  if (tries.until > now) return { ok: false, waitMs: tries.until - now };
  const hash = await derive(String(code ?? ""), unhex(lock.salt), lock.iterations || LOCK_ITERATIONS);
  if (hash === lock.hash) { store.removeItem(TRIES); return { ok: true }; }
  const count = tries.count + 1;
  const next = count >= MAX_TRIES ? { count: 0, until: now + WAIT_MS } : { count, until: 0 };
  store.setItem(TRIES, JSON.stringify(next));
  return { ok: false, waitMs: Math.max(0, next.until - now) };
}

// Same rule as the PC: unlink, link, sign-out options and turning the PC filter off.
export function needsParentPin(msg) {
  return ["unlink", "link", "set-options"].includes(msg?.type) || (msg?.type === "set-dns" && msg.level === "off");
}
