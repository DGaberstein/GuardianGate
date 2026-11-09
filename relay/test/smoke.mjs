const base = process.env.RELAY_URL || "http://127.0.0.1:8787";
const family = "testfamily" + Date.now();
const post = (path, body, headers = {}) =>
  fetch(`${base}/family/${family}/${path}`, {
    method: "POST",
    headers: { "content-type": "application/json", ...headers },
    body: body ? JSON.stringify(body) : undefined,
  });
const check = (name, ok) => console.log(`${ok ? "PASS" : "FAIL"} ${name}`);

const created = await post("create");
const c = await created.json();
check("agent creates family", created.status === 200 && c.agentToken && c.pairCode);

check("second create is refused", (await post("create")).status === 409);
const wrong = c.pairCode === "000000" ? "111111" : "000000";
check("wrong pairing code refused", (await post("join", { pairCode: wrong })).status === 403);

const joined = await post("join", { pairCode: c.pairCode });
const j = await joined.json();
check("phone pairs with the code", joined.status === 200 && j.phoneToken);
check("code cannot be reused", (await post("join", { pairCode: c.pairCode })).status === 404);

const badInvite = await post("invite", null, { authorization: "Bearer nope" });
check("invite needs agent token", badInvite.status === 401);
const invite = await (await post("invite", null, { authorization: `Bearer ${c.agentToken}` })).json();
check("agent can invite a second phone", !!invite.pairCode);

const wsUrl = base.replace("http", "ws") + `/family/${family}`;
const agentWs = new WebSocket(`${wsUrl}/agent`, { headers: { authorization: `Bearer ${c.agentToken}` } });
const phoneWs = new WebSocket(`${wsUrl}/phone`, { headers: { authorization: `Bearer ${j.phoneToken}` } });
const got = new Promise((resolve) => phoneWs.addEventListener("message", (e) => resolve(e.data)));
const opened = (ws) => new Promise((res, rej) => { ws.addEventListener("open", res); ws.addEventListener("error", rej); });
try {
  await Promise.all([opened(agentWs), opened(phoneWs)]);
  agentWs.send(JSON.stringify({ type: "status", locked: false }));
  const msg = await Promise.race([got, new Promise((r) => setTimeout(() => r("timeout"), 3000))]);
  check("agent message reaches phone", String(msg).includes("status"));
} catch (err) {
  check("websocket connect", false);
  console.log(String(err));
}
agentWs.close();
phoneWs.close();
const stranger = new WebSocket(`${wsUrl}/phone`, { headers: { authorization: "Bearer nope" } });
stranger.addEventListener("error", () => check("unknown phone token refused", true));
stranger.addEventListener("open", () => { check("unknown phone token refused", false); stranger.close(); });
setTimeout(() => process.exit(0), 4000);
