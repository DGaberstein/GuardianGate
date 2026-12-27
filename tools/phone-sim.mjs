// Pretends to be the phone. Pairs with the link from the PC's QR code, then sends one command and prints the reply.
//   node tools/phone-sim.mjs pair "<pairing link>" [name]      -> saves phone.json (holds this test phone's keys)
//   node tools/phone-sim.mjs send type=get-state
//   node tools/phone-sim.mjs send type=update-child childId=ab12 limitMinutes=90
//   node tools/phone-sim.mjs send type=extra-time childId=ab12 minutes=30 cmdId=try1   (the same cmdId again = "Try again")
//   node tools/phone-sim.mjs send type=extra-time childId=ab12 minutes=-15             (less time today: the child keeps the
//                                                  time used and the time to finish up; error "less-floor" or "no-limit" when nothing can go)
// GG_PHONE_FILE=<path> keeps the keys somewhere else than tools/phone.json (several test phones, tests).
// The link is shown on the PC: GuardianGate settings, Phones, Pair a phone, Copy link (or "gg relay-invite").
// Messages are end-to-end encrypted exactly like the phone app (app/src/relay.js).
import fs from "node:fs";
import { webcrypto as crypto } from "node:crypto";

const [, , mode, ...rest] = process.argv;
const file = process.env.GG_PHONE_FILE || new URL("./phone.json", import.meta.url);
const aad = (family, dir) => new TextEncoder().encode(`gg1|${family}|${dir}`);
const importKey = (b64url) => crypto.subtle.importKey("raw", Buffer.from(b64url, "base64url"), "AES-GCM", false, ["encrypt", "decrypt"]);

async function seal(key, family, text) {
  const iv = crypto.getRandomValues(new Uint8Array(12));
  const ct = await crypto.subtle.encrypt({ name: "AES-GCM", iv, additionalData: aad(family, "to-pc") }, key, new TextEncoder().encode(text));
  return Buffer.concat([Buffer.from(iv), Buffer.from(ct)]).toString("base64");
}

async function open(key, family, sealed) {
  const b = Buffer.from(sealed, "base64");
  try {
    const plain = await crypto.subtle.decrypt({ name: "AES-GCM", iv: b.subarray(0, 12), additionalData: aad(family, "to-phone") }, key, b.subarray(12));
    return new TextDecoder().decode(plain);
  } catch { return null; }
}

if (mode === "pair") {
  const [link, name = "Phone simulator"] = rest;
  const m = String(link ?? "").match(/^(https?:\/\/[^#]+?)\/app\/?#pair=([A-Za-z0-9-]{8,9})\.([A-Za-z0-9_-]{43})$/);
  if (!m) { console.error("Give the whole pairing link, like https://.../app/#pair=K7QF3MZP.<key>"); process.exit(1); }
  const [, relay, code, key] = m;
  const res = await fetch(`${relay}/pair`, {
    method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify({ pairCode: code, name }),
  });
  const body = await res.json();
  if (!res.ok) { console.error("Pairing failed:", body.error); process.exit(1); }
  fs.writeFileSync(file, JSON.stringify({ relay, family: body.family, phoneToken: body.phoneToken, key }));
  console.log(`Paired as ${body.phoneId}. Saved phone.json`);
} else if (mode === "send") {
  const cfg = JSON.parse(fs.readFileSync(file, "utf8"));
  if (!cfg.key) { console.error("phone.json is from before encryption: pair again."); process.exit(1); }
  const key = await importKey(cfg.key);
  // Either one JSON argument, or key=value pairs (easier in PowerShell): send type=update-child childId=ab12 locked=true
  const msg = rest[0]?.trim().startsWith("{") ? JSON.parse(rest[0]) : Object.fromEntries(rest.map((kv) => {
    const i = kv.indexOf("="); const k = kv.slice(0, i); const v = kv.slice(i + 1);
    if (k === "cmdId" || k === "id") return [k, v]; // ids stay text, also when they look like numbers
    return [k, v === "true" ? true : v === "false" ? false : v !== "" && !isNaN(v) ? Number(v) : v];
  }));
  msg.reqId = Date.now();
  msg.ts = Date.now();
  msg.id ??= crypto.randomUUID(); // a given id= sends a recorded message again (the PC must refuse it)
  const ws = new WebSocket(cfg.relay.replace("http", "ws") + `/family/${cfg.family}/phone`, {
    headers: { Authorization: "Bearer " + cfg.phoneToken },
  });
  const timer = setTimeout(() => { console.error("No reply in 15 s. Is GuardianGate running on the PC and connected?"); process.exit(2); }, 15000);
  ws.onopen = async () => ws.send(JSON.stringify({ e: await seal(key, cfg.family, JSON.stringify(msg)) }));
  ws.onerror = (e) => { console.error("Connection error", e.message ?? ""); process.exit(1); };
  ws.onmessage = async (ev) => {
    let data = JSON.parse(ev.data);
    if (data.type === "relay") {
      if (data.pcOnline === false) { console.error("The PC is offline right now."); process.exit(2); }
      return;
    }
    if (typeof data.e !== "string") return;
    const plain = await open(key, cfg.family, data.e);
    if (plain == null) return;
    data = JSON.parse(plain);
    if (data.reqId !== msg.reqId) return; // ignore the periodic state push
    clearTimeout(timer);
    console.log(JSON.stringify(data, null, 2));
    ws.close(); process.exit(0);
  };
} else {
  console.log('Usage: pair "<pairing link>" [name] | send \'<json>\' | send key=value ...');
  console.log("  send type=get-state");
  console.log("  send type=extra-time childId=<id> minutes=30     more time today");
  console.log("  send type=extra-time childId=<id> minutes=-15    less time today (the child keeps the time used and the time to finish up)");
}
