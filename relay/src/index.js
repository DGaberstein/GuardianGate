const PAIR_TTL_MS = 10 * 60 * 1000;
const MAX_PAIR_ATTEMPTS = 5;
const FAMILY_ID = /^\/family\/([A-Za-z0-9_-]{8,64})\/(create|invite|join|agent|phone)$/;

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
    if (step === "agent" || step === "phone") return this.connect(request, step);
    return json({ error: "not found" }, 404);
  }

  // Agent calls this once, on first setup. Returns the agent token and a pairing code for the first phone.
  async create(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    if (await this.state.storage.get("tokens")) return json({ error: "family already exists" }, 409);
    const agentToken = randomHex(32);
    await this.state.storage.put("tokens", { agent: await sha256Hex(agentToken), phones: [] });
    const pairCode = await this.newPairing();
    return json({ agentToken, pairCode, expiresInSeconds: PAIR_TTL_MS / 1000 });
  }

  // An authorized agent asks for a new pairing code, for example to add a second parent's phone.
  async invite(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    const tokens = await this.state.storage.get("tokens");
    if (!tokens || (await sha256Hex(bearer(request))) !== tokens.agent) return json({ error: "unauthorized" }, 401);
    const pairCode = await this.newPairing();
    return json({ pairCode, expiresInSeconds: PAIR_TTL_MS / 1000 });
  }

  // A phone enters the pairing code and receives its own phone token.
  async join(request) {
    if (request.method !== "POST") return json({ error: "method not allowed" }, 405);
    const body = await request.json().catch(() => null);
    const code = body && typeof body.pairCode === "string" ? body.pairCode.trim() : "";
    const tokens = await this.state.storage.get("tokens");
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
    tokens.phones.push(await sha256Hex(phoneToken));
    await this.state.storage.put("tokens", tokens);
    await this.state.storage.delete("pairing");
    return json({ phoneToken });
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
    const tokens = await this.state.storage.get("tokens");
    if (!tokens) return json({ error: "unauthorized" }, 401);
    const hash = await sha256Hex(bearer(request));
    const allowed = role === "agent" ? hash === tokens.agent : tokens.phones.includes(hash);
    if (!allowed) return json({ error: "unauthorized" }, 401);
    if (role === "agent") {
      // Only one agent connection at a time: a new one replaces the old one.
      for (const old of this.state.getWebSockets("agent")) old.close(4000, "replaced");
    }
    const [client, server] = Object.values(new WebSocketPair());
    this.state.acceptWebSocket(server, [role]);
    return new Response(null, { status: 101, webSocket: client });
  }

  // Relay opaque messages: agent to phones, phones to agent. The Worker never reads the content.
  async webSocketMessage(ws, message) {
    const [role] = this.state.getTags(ws);
    const target = role === "agent" ? "phone" : "agent";
    for (const peer of this.state.getWebSockets(target)) peer.send(message);
  }

  async webSocketClose(ws, code, reason) {
    ws.close(code, reason);
  }
}

export default {
  async fetch(request, env) {
    const match = new URL(request.url).pathname.match(FAMILY_ID);
    if (!match) return json({ error: "not found" }, 404);
    const stub = env.FAMILY.get(env.FAMILY.idFromName(match[1]));
    return stub.fetch(request);
  },
};
