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

const joined = await post("join", { pairCode: c.pairCode, name: "Test phone" });
const j = await joined.json();
check("phone pairs with the code", joined.status === 200 && j.phoneToken && j.phoneId);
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

  const toAgent = new Promise((resolve) => agentWs.addEventListener("message", (e) => resolve(e.data)));
  phoneWs.send(JSON.stringify({ type: "get-state", reqId: 1 }));
  const env = JSON.parse(await Promise.race([toAgent, new Promise((r) => setTimeout(() => r("{}"), 3000))]));
  check("phone message reaches agent with sender id", env.from === j.phoneId && JSON.parse(env.msg).type === "get-state");

  const auth = { authorization: `Bearer ${c.agentToken}` };
  check("phone list needs agent token", (await fetch(`${base}/family/${family}/phones`, { headers: { authorization: `Bearer ${j.phoneToken}` } })).status === 401);
  const list = await (await fetch(`${base}/family/${family}/phones`, { headers: auth })).json();
  check("phone list shows name and online", list.phones.length === 1 && list.phones[0].name === "Test phone" && list.phones[0].online === true);

  const closed = new Promise((resolve) => phoneWs.addEventListener("close", (e) => resolve(e.code)));
  check("revoke unknown phone gives 404", (await post("revoke", { phoneId: "pnope" }, auth)).status === 404);
  check("agent revokes the phone", (await post("revoke", { phoneId: j.phoneId }, auth)).status === 200);
  check("revoked phone is disconnected", (await Promise.race([closed, new Promise((r) => setTimeout(() => r(0), 3000))])) === 4001);
} catch (err) {
  check("websocket connect", false);
  console.log(String(err));
}
agentWs.close();
phoneWs.close();
const revoked = new WebSocket(`${wsUrl}/phone`, { headers: { authorization: `Bearer ${j.phoneToken}` } });
revoked.addEventListener("error", () => check("revoked token refused", true));
revoked.addEventListener("open", () => { check("revoked token refused", false); revoked.close(); });
const stranger = new WebSocket(`${wsUrl}/phone`, { headers: { authorization: "Bearer nope" } });
stranger.addEventListener("error", () => check("unknown phone token refused", true));
stranger.addEventListener("open", () => { check("unknown phone token refused", false); stranger.close(); });
setTimeout(() => process.exit(0), 4000);
