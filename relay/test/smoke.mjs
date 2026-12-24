const base = process.env.RELAY_URL || "http://127.0.0.1:8787";
const family = "testfamily" + Date.now();
const post = (path, body, headers = {}) =>
  fetch(`${base}/family/${family}/${path}`, {
    method: "POST",
    headers: { "content-type": "application/json", ...headers },
    body: body ? JSON.stringify(body) : undefined,
  });
let failed = 0;
const check = (name, ok) => { if (!ok) failed++; console.log(`${ok ? "PASS" : "FAIL"} ${name}`); };

const app = await fetch(`${base}/app/`);
check("parent app is served at /app/", app.status === 200 && (await app.text()).includes("GuardianGate"));

const created = await post("create");
const c = await created.json();
check("PC creates family", created.status === 200 && c.pcToken && c.pairCode);

check("second create is refused", (await post("create")).status === 409);
const wrong = c.pairCode === "000000" ? "111111" : "000000";
check("wrong pairing code refused", (await post("join", { pairCode: wrong })).status === 403);

const joined = await post("join", { pairCode: c.pairCode, name: "Test phone" });
const j = await joined.json();
check("phone pairs with the code", joined.status === 200 && j.phoneToken && j.phoneId);
check("code cannot be reused", (await post("join", { pairCode: c.pairCode })).status === 404);

const badInvite = await post("invite", null, { authorization: "Bearer nope" });
check("invite needs PC token", badInvite.status === 401);
const invite = await (await post("invite", null, { authorization: `Bearer ${c.pcToken}` })).json();
check("PC can invite a second phone", !!invite.pairCode);

const wsUrl = base.replace("http", "ws") + `/family/${family}`;
const pcWs = new WebSocket(`${wsUrl}/pc`, { headers: { authorization: `Bearer ${c.pcToken}` } });
const phoneWs = new WebSocket(`${wsUrl}/phone`, { headers: { authorization: `Bearer ${j.phoneToken}` } });
const presence = new Promise((resolve) => phoneWs.addEventListener("message", (e) => { if (JSON.parse(e.data).type === "relay") resolve(JSON.parse(e.data)); }));
const got = new Promise((resolve) => phoneWs.addEventListener("message", (e) => { if (JSON.parse(e.data).type !== "relay") resolve(e.data); }));
const opened = (ws) => new Promise((res, rej) => { ws.addEventListener("open", res); ws.addEventListener("error", rej); });
try {
  await Promise.all([opened(pcWs), opened(phoneWs)]);
  pcWs.send(JSON.stringify({ type: "status", locked: false }));
  const msg = await Promise.race([got, new Promise((r) => setTimeout(() => r("timeout"), 3000))]);
  check("PC message reaches phone", String(msg).includes("status"));
  check("phone hears whether the PC is online", typeof (await presence).pcOnline === "boolean");

  // A browser cannot set headers on a WebSocket: the key goes in as a second protocol.
  const browserWs = new WebSocket(`${wsUrl}/phone`, ["gg.v1", `auth.${j.phoneToken}`]);
  const browserHello = await new Promise((resolve) => {
    browserWs.addEventListener("message", (e) => resolve(JSON.parse(e.data)));
    browserWs.addEventListener("error", () => resolve(null));
    setTimeout(() => resolve(null), 3000);
  });
  check("browser-style sign-in works", browserHello?.type === "relay" && browserWs.protocol === "gg.v1");
  browserWs.close();

  const toPc = new Promise((resolve) => pcWs.addEventListener("message", (e) => resolve(e.data)));
  phoneWs.send(JSON.stringify({ type: "get-state", reqId: 1 }));
  const env = JSON.parse(await Promise.race([toPc, new Promise((r) => setTimeout(() => r("{}"), 3000))]));
  check("phone message reaches PC with sender id", env.from === j.phoneId && JSON.parse(env.msg).type === "get-state");

  const auth = { authorization: `Bearer ${c.pcToken}` };
  check("phone list needs PC token", (await fetch(`${base}/family/${family}/phones`, { headers: { authorization: `Bearer ${j.phoneToken}` } })).status === 401);
  const list = await (await fetch(`${base}/family/${family}/phones`, { headers: auth })).json();
  check("phone list shows name and online", list.phones.length === 1 && list.phones[0].name === "Test phone" && list.phones[0].online === true);

  const closed = new Promise((resolve) => phoneWs.addEventListener("close", (e) => resolve(e.code)));
  check("revoke unknown phone gives 404", (await post("revoke", { phoneId: "pnope" }, auth)).status === 404);
  check("PC revokes the phone", (await post("revoke", { phoneId: j.phoneId }, auth)).status === 200);
  check("revoked phone is disconnected", (await Promise.race([closed, new Promise((r) => setTimeout(() => r(0), 3000))])) === 4001);
} catch (err) {
  check("websocket connect", false);
  console.log(String(err));
}
pcWs.close();
phoneWs.close();
const revoked = new WebSocket(`${wsUrl}/phone`, { headers: { authorization: `Bearer ${j.phoneToken}` } });
revoked.addEventListener("error", () => check("revoked token refused", true));
revoked.addEventListener("open", () => { check("revoked token refused", false); revoked.close(); });
const stranger = new WebSocket(`${wsUrl}/phone`, { headers: { authorization: "Bearer nope" } });
stranger.addEventListener("error", () => check("unknown phone token refused", true));
stranger.addEventListener("open", () => { check("unknown phone token refused", false); stranger.close(); });
// The start page is a small HTML page saying the relay runs.
const root = await fetch(base + "/");
check("root shows the relay is running", root.status === 200 && (await root.text()).includes("GuardianGate"));
setTimeout(() => process.exit(failed ? 1 : 0), 4000);
