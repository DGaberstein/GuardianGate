import { statusPage, pickLanguage, STATUS_PAGE_HEADERS } from "./status-page.js";
import { sendPush, vapidPublicKey } from "./webpush.js";

const PAIR_TTL_MS = 10 * 60 * 1000;
const MAX_PAIR_ATTEMPTS = 5;
const OLDER_PC_KEY = "agent"; // key used before version 2
const FAMILY_ID = /^\/family\/([A-Za-z0-9_-]{8,64})\/(create|invite|join|phones|revoke|forget|subscribe|pc|phone)$/;
const PROTOCOL = "gg.v1";

function randomHex(bytes) {
  const a = new Uint8Array(bytes);
  crypto.getRandomValues(a);
  return [...a].map((b) => b.toString(16).padStart(2, "0")).join("");
}

// Pairing codes: 8 characters without look-alikes (no 0/O, 1/I/L), shown as "K7QF-3MZP".
// 31^8 is almost a trillion, so a code cannot be guessed even though a code is looked up across all families.
export const CODE_ALPHABET = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
const CODE_LENGTH = 8;
// Bytes from 248 (8 * 31) up are skipped, so every letter is equally likely (no modulo bias).
const CODE_BYTE_LIMIT = 256 - (256 % CODE_ALPHABET.length);

export function randomPairCode(fill = (a) => crypto.getRandomValues(a)) {
  let code = "";
  while (code.length < CODE_LENGTH) {
    for (const b of fill(new Uint8Array(CODE_LENGTH * 2))) {
      if (b < CODE_BYTE_LIMIT && code.length < CODE_LENGTH) code += CODE_ALPHABET[b % CODE_ALPHABET.length];
    }
  }
  return code;
}

// Limits per caller address (CF-Connecting-IP), kept in the pairing index.
const PAIR_FAIL_LIMIT = { max: 10, windowMs: 10 * 60 * 1000 }; // failed /pair tries
const CREATE_LIMIT = { max: 5, windowMs: 24 * 60 * 60 * 1000 }; // new families
// A family with no phones whose PC has not been seen for this long is removed.
export const FAMILY_IDLE_MS = 30 * 24 * 60 * 60 * 1000;

// Web Push subscriptions are accepted only for the browsers' own push services.
const PUSH_HOSTS = ["fcm.googleapis.com", "web.push.apple.com"];
const PUSH_HOST_SUFFIXES = [".push.services.mozilla.com", ".notify.windows.com"];

export function isPushEndpoint(endpoint) {
  let url;
  try { url = new URL(endpoint); } catch { return false; }
  if (url.protocol !== "https:" || url.port !== "" || url.username || url.password) return false;
  const host = url.hostname.toLowerCase();
  return PUSH_HOSTS.includes(host) || PUSH_HOST_SUFFIXES.some((s) => host.endsWith(s) && host.length > s.length);
}

function callerAddress(request) {
  return request.headers.get("CF-Connecting-IP") || "unknown";
}

// What the parent typed: any case, with or without the dash or spaces.
export function normalizeCode(text) {
  return String(text ?? "").toUpperCase().replace(/[^A-Z0-9]/g, "");
}

async function sha256Hex(text) {
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(text));
  return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

function json(body, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: { "content-type": "application/json" } });
}

function bearer(request) {
  const header = request.headers.get("Authorization") || "";
  return header.startsWith("Bearer ") ? header.slice(7) : "";
}

// Browsers cannot set headers on a WebSocket, so the phone app sends its key as a second WebSocket
// protocol: ["gg.v1", "auth.<token>"]. It stays out of the URL, so it does not end up in logs.
export function credential(request) {
  const fromHeader = bearer(request);
  if (fromHeader) return { token: fromHeader, viaProtocol: false };
  const offered = (request.headers.get("Sec-WebSocket-Protocol") || "").split(",").map((p) => p.trim());
  const auth = offered.find((p) => p.startsWith("auth."));
  return { token: auth ? auth.slice(5) : "", viaProtocol: !!auth && offered.includes(PROTOCOL) };
}

// The pairing step is called from the phone app's own web address.
const CORS = {
  "access-control-allow-origin": "*",
  "access-control-allow-methods": "POST, OPTIONS",
  "access-control-allow-headers": "content-type",
  "access-control-max-age": "86400",
};

export class FamilyRoom {
  constructor(state, env) {
    this.state = state;
    this.env = env;
    this.now = () => Date.now(); // tests set the clock
  }

  async fetch(request) {
    const url = new URL(request.url);
    const step = url.pathname.split("/").pop();
    if (step === "create") return this.create(request);
    if (step === "invite") return this.invite(request);
    if (step === "join") return this.join(request);
    if (step === "phones") return this.phones(request);
    if (step === "revoke") return this.revoke(request);
    if (step === "forget") return this.forget(request);
    if (step === "subscribe") return this.subscribe(request);
    if (step === "pc" || step === "phone") return this.connect(request, step);
    return json({ error: "not found" }, 404);
  }

  // Phones are stored as { id, hash, name, addedAt }. Families created before phone ids existed stored bare
  // hashes; those are given an id the first time they are read.
  async loadTokens() {
    const tokens = await this.state.storage.get("tokens");
    if (!tokens) return null;
    // Families created before the rename stored the PC token under an older key. Move it once.
    if (!tokens.pc && tokens[OLDER_PC_KEY]) {
      tokens.pc = tokens[OLDER_PC_KEY];
      delete tokens[OLDER_PC_KEY];
      await this.state.storage.put("tokens", tokens);
    }
    if (tokens.phones.some((p) => typeof p === "string")) {
      tokens.phones = tokens.phones.map((p) => (typeof p === "string" ? { id: "p" + randomHex(4), hash: p, name: "Phone", addedAt: null } : p));
      await this.state.storage.put("tokens", tokens);
    }
    return tokens;
  }

  async isPc(request, tokens) {
    return !!tokens && (await sha256Hex(bearer(request))) === tokens.pc;
  }

  // The PC calls this once, on first setup. Returns the PC token and a pairing code for the first phone.
  async create(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    if (await this.state.storage.get("tokens")) return json({ error: "family already exists" }, 409);
    const pcToken = randomHex(32);
    await this.state.storage.put("tokens", { pc: await sha256Hex(pcToken), phones: [] });
    await this.state.storage.put("created", this.now());
    await this.state.storage.setAlarm(this.now() + FAMILY_IDLE_MS);
    const pairCode = await this.newPairing(request);
    return json({ pcToken, pairCode, expiresInSeconds: PAIR_TTL_MS / 1000 });
  }

  // The authorized PC asks for a new pairing code, for example to add a second parent's phone.
  async invite(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    const tokens = await this.loadTokens();
    if (!(await this.isPc(request, tokens))) return json({ error: "unauthorized" }, 401);
    const pairCode = await this.newPairing(request);
    return json({ pairCode, expiresInSeconds: PAIR_TTL_MS / 1000 });
  }

  // A phone enters the pairing code and receives its own phone token.
  async join(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    const body = await request.json().catch(() => null);
    const code = normalizeCode(body?.pairCode);
    const name = body && typeof body.name === "string" && body.name.trim() ? body.name.trim().slice(0, 40) : "Phone";
    const tokens = await this.loadTokens();
    const pairing = await this.state.storage.get("pairing");
    if (!tokens || !pairing) return json({ error: "no pairing code is waiting" }, 404);
    if (pairing.attempts >= MAX_PAIR_ATTEMPTS) return json({ error: "too many attempts, ask for a new code" }, 429);
    if (Date.now() > pairing.expiresAt) return json({ error: "code expired, ask for a new code" }, 410);
    if ((await sha256Hex(code)) !== pairing.codeHash) {
      pairing.attempts += 1;
      await this.state.storage.put("pairing", pairing);
      return json({ error: "wrong code" }, 403);
    }
    const phoneToken = randomHex(32);
    const phoneId = "p" + randomHex(4);
    tokens.phones.push({ id: phoneId, hash: await sha256Hex(phoneToken), name, addedAt: Date.now() });
    await this.state.storage.put("tokens", tokens);
    await this.state.storage.delete("pairing");
    await this.index("remove", { codeHash: pairing.codeHash });
    return json({ phoneToken, phoneId });
  }

  // PC only: the paired phones, without their tokens.
  async phones(request) {
    if (request.method !== "GET") return json({ error: "method not allowed" }, 405);
    const tokens = await this.loadTokens();
    if (!(await this.isPc(request, tokens))) return json({ error: "unauthorized" }, 401);
    return json({
      phones: tokens.phones.map((p) => ({ id: p.id, name: p.name, addedAt: p.addedAt, online: this.state.getWebSockets(p.id).length > 0 })),
    });
  }

  // PC only: unpair a phone. Its token stops working and any open connection is closed at once.
  async revoke(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    const tokens = await this.loadTokens();
    if (!(await this.isPc(request, tokens))) return json({ error: "unauthorized" }, 401);
    const body = await request.json().catch(() => null);
    const phoneId = body && typeof body.phoneId === "string" ? body.phoneId : "";
    if (!tokens.phones.some((p) => p.id === phoneId)) return json({ error: "no such phone" }, 404);
    tokens.phones = tokens.phones.filter((p) => p.id !== phoneId);
    await this.state.storage.put("tokens", tokens);
    const subs = (await this.state.storage.get("subs")) ?? {};
    if (subs[phoneId]) { delete subs[phoneId]; await this.state.storage.put("subs", subs); }
    for (const ws of this.state.getWebSockets(phoneId)) ws.close(4001, "removed");
    return json({ removed: phoneId });
  }

  // A new code replaces the previous one. It is also listed in the pairing index, so a phone needs only the code.
  async newPairing(request) {
    const family = request.headers.get("x-gg-family");
    const old = await this.state.storage.get("pairing");
    if (old) await this.index("remove", { codeHash: old.codeHash });
    const expiresAt = Date.now() + PAIR_TTL_MS;
    for (let attempt = 0; attempt < 5; attempt++) {
      const pairCode = randomPairCode();
      const codeHash = await sha256Hex(pairCode);
      const listed = await this.index("register", { codeHash, family, expiresAt });
      if (!listed.ok) continue; // the same code is waiting for another family: pick another
      await this.state.storage.put("pairing", { codeHash, expiresAt, attempts: 0 });
      return pairCode;
    }
    throw new Error("could not make a pairing code");
  }

  async index(step, body) {
    if (!this.env.INDEX) return { ok: true }; // tests without the index
    const stub = this.env.INDEX.get(this.env.INDEX.idFromName("pairing"));
    return stub.fetch(new Request("https://index/" + step, { method: "POST", body: JSON.stringify(body) }));
  }

  async connect(request, role) {
    if (request.headers.get("Upgrade") !== "websocket") return json({ error: "expected websocket" }, 426);
    const tokens = await this.loadTokens();
    if (!tokens) return json({ error: "unauthorized" }, 401);
    const cred = credential(request);
    const hash = await sha256Hex(cred.token);
    const phone = role === "phone" ? tokens.phones.find((p) => p.hash === hash) : null;
    const allowed = role === "pc" ? hash === tokens.pc : !!phone;
    if (!allowed) return json({ error: "unauthorized" }, 401);
    if (role === "pc") {
      // Only one PC connection at a time: a new one replaces the old one.
      for (const old of this.state.getWebSockets("pc")) old.close(4000, "replaced");
    }
    const [client, server] = Object.values(new WebSocketPair());
    this.state.acceptWebSocket(server, role === "pc" ? ["pc"] : ["phone", phone.id]);
    if (role === "pc") {
      await this.state.storage.put("pcSeen", Date.now());
      await this.state.storage.setAlarm(this.now() + FAMILY_IDLE_MS);
      await this.announce(true);
    } else {
      server.send(JSON.stringify(await this.presence()));
    }
    const headers = cred.viaProtocol ? { "Sec-WebSocket-Protocol": PROTOCOL } : undefined;
    return new Response(null, { status: 101, webSocket: client, headers });
  }

  // Whether the PC is connected, and when it was last seen. Sent to phones; never to the PC.
  async presence(excluding) {
    const online = this.state.getWebSockets("pc").some((ws) => ws !== excluding);
    return { type: "relay", pcOnline: online, pcLastSeen: (await this.state.storage.get("pcSeen")) ?? null };
  }

  async announce(online, excluding) {
    const msg = JSON.stringify({ ...(await this.presence(excluding)), pcOnline: online });
    for (const peer of this.state.getWebSockets("phone")) {
      try { peer.send(msg); } catch { /* closing */ }
    }
  }

  // Phone only: where to send its notifications (a Web Push subscription), or null to stop them.
  // The relay keeps only the push address; what is sent there is end-to-end encrypted by the PC.
  async subscribe(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    const tokens = await this.loadTokens();
    const hash = await sha256Hex(bearer(request));
    const phone = tokens?.phones.find((p) => p.hash === hash);
    if (!phone) return json({ error: "unauthorized" }, 401);
    const body = await request.json().catch(() => null);
    const sub = body?.subscription ?? null;
    const subs = (await this.state.storage.get("subs")) ?? {};
    if (sub === null) delete subs[phone.id];
    else {
      const valid = typeof sub.endpoint === "string" && isPushEndpoint(sub.endpoint) && sub.endpoint.length < 1000 &&
        typeof sub.keys?.p256dh === "string" && typeof sub.keys?.auth === "string";
      if (!valid) return json({ error: "bad subscription" }, 400);
      subs[phone.id] = { endpoint: sub.endpoint, keys: { p256dh: sub.keys.p256dh, auth: sub.keys.auth } };
    }
    await this.state.storage.put("subs", subs);
    return json({ ok: true });
  }

  // An alert from the PC for one phone: also sent as a push, so it arrives while the app is closed.
  async push(phoneId, payload) {
    const subs = (await this.state.storage.get("subs")) ?? {};
    const sub = subs[phoneId];
    if (!sub) return;
    try {
      if ((await sendPush(sub, payload, this.env)) === "gone") { delete subs[phoneId]; await this.state.storage.put("subs", subs); }
    } catch { /* the push service is unreachable; the phone still sees it in the app */ }
  }

  // PC only: delete the family (used when GuardianGate is uninstalled with its data). Every phone is unpaired.
  async forget(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    const tokens = await this.loadTokens();
    if (!(await this.isPc(request, tokens))) return json({ error: "unauthorized" }, 401);
    for (const ws of this.state.getWebSockets()) ws.close(4002, "family removed");
    await this.state.storage.deleteAll();
    return json({ removed: true });
  }

  // Set at create and on each PC connect. A family with no phones whose PC was not seen for 30 days (for
  // example a setup that was never finished) is removed; any other family is checked again in 30 days.
  async alarm() {
    const now = this.now();
    const tokens = await this.state.storage.get("tokens");
    if (!tokens) { await this.state.storage.deleteAll(); return; }
    const pcOnline = this.state.getWebSockets("pc").length > 0;
    const lastSeen = (await this.state.storage.get("pcSeen")) ?? (await this.state.storage.get("created")) ?? now;
    const noPhones = !tokens.phones || tokens.phones.length === 0;
    if (noPhones && !pcOnline && now - lastSeen >= FAMILY_IDLE_MS) {
      const pairing = await this.state.storage.get("pairing");
      if (pairing) await this.index("remove", { codeHash: pairing.codeHash });
      for (const ws of this.state.getWebSockets()) ws.close(4002, "family removed");
      await this.state.storage.deleteAll();
      return;
    }
    await this.state.storage.setAlarm(Math.max(now, lastSeen) + FAMILY_IDLE_MS);
  }

  // Relay opaque messages: PC to phones, phones to PC. The Worker never reads the content.
  // Phone messages are wrapped as {"from":"<phone id>","msg":"<original text>"} so the PC can log who sent what.
  async webSocketMessage(ws, message) {
    const [role, phoneId] = this.state.getTags(ws);
    if (role === "pc") {
      // {"to": phone id, "e": ...} goes to that phone only. Each phone has its own key, so it could not read
      // another phone's message anyway; this also keeps traffic down.
      let parsed = null;
      try { parsed = typeof message === "string" ? JSON.parse(message) : null; } catch { /* not JSON */ }
      const to = typeof parsed?.to === "string" ? parsed.to : null;
      const targets = to ? this.state.getWebSockets(to) : this.state.getWebSockets("phone");
      for (const peer of targets) peer.send(message);
      if (to && parsed.notify === true && typeof parsed.e === "string") await this.push(to, JSON.stringify({ e: parsed.e }));
      return;
    }
    if (typeof message !== "string") return; // the protocol is JSON text only
    const pcs = this.state.getWebSockets("pc");
    if (pcs.length === 0) { ws.send(JSON.stringify(await this.presence())); return; } // tell the phone the PC is away
    const wrapped = JSON.stringify({ from: phoneId, msg: message });
    for (const peer of pcs) peer.send(wrapped);
  }

  async webSocketClose(ws, code, reason) {
    try { ws.close(code, reason); } catch { /* already closed */ }
    await this.closed(ws);
  }

  async webSocketError(ws) {
    await this.closed(ws);
  }

  async closed(ws) {
    const [role] = this.state.getTags(ws);
    if (role !== "pc") return;
    if (this.state.getWebSockets("pc").some((other) => other !== ws)) return; // replaced by a new connection
    if (!(await this.state.storage.get("tokens"))) return; // family was just removed
    await this.state.storage.put("pcSeen", Date.now());
    await this.announce(false, ws);
  }
}

// One small list for all families: which family a waiting pairing code belongs to. Codes are stored as
// hashes and vanish after 10 minutes or once used. Only the Worker itself talks to it.
export class PairIndex {
  constructor(state) {
    this.state = state;
    this.now = () => Date.now(); // tests set the clock
  }

  async fetch(request) {
    const step = new URL(request.url).pathname.slice(1);
    const body = await request.json().catch(() => ({}));
    if (step === "limit") {
      // {key, max, windowMs, add}: 429 when the key already reached max in its window; add counts one more.
      const now = this.now();
      const lkey = "l:" + String(body.key || "");
      let entry = await this.state.storage.get(lkey);
      if (!entry || now - entry.start >= body.windowMs) entry = { start: now, count: 0, windowMs: body.windowMs };
      if (entry.count >= body.max) return new Response("too many", { status: 429 });
      if (body.add) {
        entry.count += 1;
        await this.state.storage.put(lkey, entry);
      }
      if (Math.random() < 0.05) {
        const all = await this.state.storage.list({ prefix: "l:", limit: 500 });
        const gone = [...all].filter(([, v]) => now - v.start >= (v.windowMs ?? 0)).map(([k]) => k);
        if (gone.length) await this.state.storage.delete(gone);
      }
      return new Response("ok");
    }
    const key = "c:" + String(body.codeHash || "");
    if (step === "register") {
      const now = Date.now();
      const existing = await this.state.storage.get(key);
      if (existing && existing.expiresAt > now && existing.family !== body.family) return new Response("taken", { status: 409 });
      await this.state.storage.put(key, { family: body.family, expiresAt: body.expiresAt });
      // Drop expired codes now and then, so the list stays small.
      if (Math.random() < 0.2) {
        const all = await this.state.storage.list({ prefix: "c:", limit: 500 });
        const gone = [...all].filter(([, v]) => v.expiresAt <= now).map(([k]) => k);
        if (gone.length) await this.state.storage.delete(gone);
      }
      return new Response("ok");
    }
    if (step === "lookup") {
      const entry = await this.state.storage.get(key);
      if (!entry || entry.expiresAt <= Date.now()) return new Response("unknown", { status: 404 });
      return Response.json({ family: entry.family });
    }
    if (step === "remove") {
      await this.state.storage.delete(key);
      return new Response("ok");
    }
    return new Response("not found", { status: 404 });
  }
}

function withCors(response) {
  const r = new Response(response.body, response);
  for (const [k, v] of Object.entries(CORS)) r.headers.set(k, v);
  return r;
}

// Asks the pairing index whether this caller may go on (add: count this one).
async function underLimit(env, key, limit, add) {
  const res = await env.INDEX.get(env.INDEX.idFromName("pairing")).fetch(
    new Request("https://index/limit", { method: "POST", body: JSON.stringify({ key, ...limit, add }) }));
  return res.status !== 429;
}

const TOO_MANY = () => json({ error: "too many tries, wait a few minutes" }, 429);

// A phone pairs with only the code: the index says which family it is for.
// Failed tries are counted per address: after 10 in 10 minutes that address gets 429 for the rest of the window.
async function pairWithCode(request, env) {
  if (request.method === "OPTIONS") return new Response(null, { status: 204, headers: CORS });
  if (request.method !== "POST") return withCors(json({ error: "method not allowed" }, 405));
  const limitKey = "pair:" + callerAddress(request);
  if (!(await underLimit(env, limitKey, PAIR_FAIL_LIMIT, false))) return withCors(TOO_MANY());
  const failed = async (response) => { await underLimit(env, limitKey, PAIR_FAIL_LIMIT, true); return withCors(response); };
  const body = await request.json().catch(() => null);
  const code = normalizeCode(body?.pairCode);
  if (code.length !== CODE_LENGTH) return failed(json({ error: "the code has 8 letters and numbers" }, 400));
  const codeHash = await sha256Hex(code);
  const found = await env.INDEX.get(env.INDEX.idFromName("pairing")).fetch(
    new Request("https://index/lookup", { method: "POST", body: JSON.stringify({ codeHash }) }));
  if (!found.ok) return failed(json({ error: "unknown or expired code" }, 404));
  const { family } = await found.json();
  const stub = env.FAMILY.get(env.FAMILY.idFromName(family));
  const joined = await stub.fetch(new Request(`https://relay/family/${family}/join`, {
    method: "POST", headers: { "content-type": "application/json", "x-gg-family": family },
    body: JSON.stringify({ pairCode: code, name: body?.name }),
  }));
  const result = await joined.json();
  if (!joined.ok) return failed(json(result, joined.status));
  return withCors(json({ ...result, family }, joined.status));
}

export default {
  async fetch(request, env) {
    const path = new URL(request.url).pathname;
    // Opening the relay address shows that it is up: a page for browsers, JSON for tools. No family data is shown here.
    if (path === "/" && request.method === "GET") {
      const wantsPage = (request.headers.get("Accept") || "").includes("text/html");
      if (!wantsPage) return json({ service: "GuardianGate relay", status: "running" });
      return new Response(statusPage(pickLanguage(request.headers.get("Accept-Language"))), { headers: STATUS_PAGE_HEADERS });
    }
    if (path === "/pair") return pairWithCode(request, env);
    if (path === "/vapid") {
      if (!env.VAPID_PRIVATE_JWK) return json({ error: "notifications are not set up on this relay" }, 404);
      return json({ publicKey: vapidPublicKey(env.VAPID_PRIVATE_JWK) });
    }
    const match = path.match(FAMILY_ID);
    if (!match) return json({ error: "not found" }, 404);
    if (match[2] === "join" && request.method === "OPTIONS") return new Response(null, { status: 204, headers: CORS });
    // The family room learns its own id from the Worker (a header a caller cannot choose: it is overwritten here).
    const forwarded = new Request(request);
    forwarded.headers.set("x-gg-family", match[1]);
    // New families: at most 5 a day per address (an existing family answers 409 and is not counted).
    const creating = match[2] === "create" && request.method === "POST";
    const createKey = "create:" + callerAddress(request);
    if (creating && !(await underLimit(env, createKey, CREATE_LIMIT, false))) return TOO_MANY();
    const stub = env.FAMILY.get(env.FAMILY.idFromName(match[1]));
    const response = await stub.fetch(forwarded);
    if (creating && response.ok) await underLimit(env, createKey, CREATE_LIMIT, true);
    return match[2] === "join" ? withCors(response) : response;
  },
};
