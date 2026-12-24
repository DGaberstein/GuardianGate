// Pretends to be the phone. Pairs with a code, then sends one command to the PC and prints the reply.
//   node tools/phone-sim.mjs pair <relayUrl> <code> [name]     -> saves phone.json
//   node tools/phone-sim.mjs send type=get-state
//   node tools/phone-sim.mjs send type=update-child childId=ab12 limitMinutes=90
// The code is shown on the PC: GuardianGate settings, Phones, Pair a phone (or "gg relay-invite").
import fs from "node:fs";

const [, , mode, ...rest] = process.argv;
const file = new URL("./phone.json", import.meta.url);

if (mode === "pair") {
  const [relayArg, code, name = "Phone simulator"] = rest;
  const relay = relayArg.replace(/\/$/, "");
  const res = await fetch(`${relay}/pair`, {
    method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify({ pairCode: code, name }),
  });
  const body = await res.json();
  if (!res.ok) { console.error("Pairing failed:", body.error); process.exit(1); }
  fs.writeFileSync(file, JSON.stringify({ relay, family: body.family, phoneToken: body.phoneToken }));
  console.log(`Paired as ${body.phoneId}. Saved phone.json`);
} else if (mode === "send") {
  const cfg = JSON.parse(fs.readFileSync(file, "utf8"));
  // Either one JSON argument, or key=value pairs (easier in PowerShell): send type=update-child childId=ab12 locked=true
  const msg = rest[0]?.trim().startsWith("{") ? JSON.parse(rest[0]) : Object.fromEntries(rest.map((kv) => {
    const i = kv.indexOf("="); const v = kv.slice(i + 1);
    return [kv.slice(0, i), v === "true" ? true : v === "false" ? false : v !== "" && !isNaN(v) ? Number(v) : v];
  }));
  msg.reqId = Date.now();
  const ws = new WebSocket(cfg.relay.replace("http", "ws") + `/family/${cfg.family}/phone`, {
    headers: { Authorization: "Bearer " + cfg.phoneToken },
  });
  const timer = setTimeout(() => { console.error("No reply in 15 s. Is GuardianGate running on the PC and connected?"); process.exit(2); }, 15000);
  ws.onopen = () => ws.send(JSON.stringify(msg));
  ws.onerror = (e) => { console.error("Connection error", e.message ?? ""); process.exit(1); };
  ws.onmessage = (ev) => {
    const data = JSON.parse(ev.data);
    if (data.type === "relay" && data.pcOnline === false) { console.error("The PC is offline right now."); process.exit(2); }
    if (data.reqId !== msg.reqId) return; // ignore the periodic state push
    clearTimeout(timer);
    console.log(JSON.stringify(data, null, 2));
    ws.close(); process.exit(0);
  };
} else {
  console.log("Usage: pair <relayUrl> <code> [name] | send '<json>'");
}