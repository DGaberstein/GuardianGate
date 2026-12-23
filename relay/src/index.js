import { statusPage, pickLanguage, STATUS_PAGE_HEADERS } from "./status-page.js";

const PAIR_TTL_MS = 10 * 60 * 1000;
const MAX_PAIR_ATTEMPTS = 5;
const OLDER_PC_KEY = "agent"; // key used before version 2
const FAMILY_ID = /^\/family\/([A-Za-z0-9_-]{8,64})\/(create|invite|join|phones|revoke|pc|phone)$/;

function randomHex(bytes) {
  const a = new Uint8Array(bytes);
  crypto.getRandomValues(a);
  return [...a].map((b) => b.toString(16).padStart(2, "0")).join("");
}

function randomPairCode() {
  const a = new Uint32Array(1);
  crypto.getRandomValues(a);
  return String(a[0] % 1000000).padStart(6, "0");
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

export class FamilyRoom {
  constructor(state, env) {
    this.state = state;
    this.env = env;
  }

  async fetch(request) {
    const url = new URL(request.url);
    const step = url.pathname.split("/").pop();
    if (step === "create") return this.create(request);
    if (step === "invite") return this.invite(request);
    if (step === "join") return this.join(request);
    if (step === "phones") return this.phones(request);
    if (step === "revoke") return this.revoke(request);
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
    const pairCode = await this.newPairing();
    return json({ pcToken, pairCode, expiresInSeconds: PAIR_TTL_MS / 1000 });
  }

  // The authorized PC asks for a new pairing code, for example to add a second parent's phone.
  async invite(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    const tokens = await this.loadTokens();
    if (!(await this.isPc(request, tokens))) return json({ error: "unauthorized" }, 401);
    const pairCode = await this.newPairing();
    return json({ pairCode, expiresInSeconds: PAIR_TTL_MS / 1000 });
  }

  // A phone enters the pairing code and receives its own phone token.
  async join(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    const body = await request.json().catch(() => null);
    const code = body && typeof body.pairCode === "string" ? body.pairCode.trim() : "";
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
    for (const ws of this.state.getWebSockets(phoneId)) ws.close(4001, "removed");
    return json({ removed: phoneId });
  }

  async newPairing() {
    const pairCode = randomPairCode();
    await this.state.storage.put("pairing", {
      codeHash: await sha256Hex(pairCode),
      expiresAt: Date.now() + PAIR_TTL_MS,
      attempts: 0,
    });
    return pairCode;
  }

  async connect(request, role) {
    if (request.headers.get("Upgrade") !== "websocket") return json({ error: "expected websocket" }, 426);
    const tokens = await this.loadTokens();
    if (!tokens) return json({ error: "unauthorized" }, 401);
    const hash = await sha256Hex(bearer(request));
    const phone = role === "phone" ? tokens.phones.find((p) => p.hash === hash) : null;
    const allowed = role === "pc" ? hash === tokens.pc : !!phone;
    if (!allowed) return json({ error: "unauthorized" }, 401);
    if (role === "pc") {
      // Only one PC connection at a time: a new one replaces the old one.
      for (const old of this.state.getWebSockets("pc")) old.close(4000, "replaced");
    }
    const [client, server] = Object.values(new WebSocketPair());
    this.state.acceptWebSocket(server, role === "pc" ? ["pc"] : ["phone", phone.id]);
    return new Response(null, { status: 101, webSocket: client });
  }

  // Relay opaque messages: PC to phones, phones to PC. The Worker never reads the content.
  // Phone messages are wrapped as {"from":"<phone id>","msg":"<original text>"} so the PC can log who sent what.
  async webSocketMessage(ws, message) {
    const [role, phoneId] = this.state.getTags(ws);
    if (role === "pc") {
      for (const peer of this.state.getWebSockets("phone")) peer.send(message);
      return;
    }
    if (typeof message !== "string") return; // the protocol is JSON text only
    const wrapped = JSON.stringify({ from: phoneId, msg: message });
    for (const peer of this.state.getWebSockets("pc")) peer.send(wrapped);
  }

  async webSocketClose(ws, code, reason) {
    ws.close(code, reason);
  }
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
    const match = path.match(FAMILY_ID);
    if (!match) return json({ error: "not found" }, 404);
    const stub = env.FAMILY.get(env.FAMILY.idFromName(match[1]));
    return stub.fetch(request);
  },
};
