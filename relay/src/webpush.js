// Web Push from the relay (RFC 8291 message encryption, RFC 8292 VAPID), with WebCrypto only.
// The payload is already end-to-end encrypted by the PC for that phone; this layer is what push services require.

const te = new TextEncoder();
export const b64url = (bytes) => btoa(String.fromCharCode(...new Uint8Array(bytes))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
export const unb64url = (s) => Uint8Array.from(atob(s.replace(/-/g, "+").replace(/_/g, "/") + "=".repeat((4 - (s.length % 4)) % 4)), (c) => c.charCodeAt(0));
const concat = (...parts) => {
  const out = new Uint8Array(parts.reduce((n, p) => n + p.length, 0));
  let i = 0;
  for (const p of parts) { out.set(p, i); i += p.length; }
  return out;
};

async function hkdf(salt, ikm, info, length) {
  const key = await crypto.subtle.importKey("raw", ikm, "HKDF", false, ["deriveBits"]);
  return new Uint8Array(await crypto.subtle.deriveBits({ name: "HKDF", hash: "SHA-256", salt, info }, key, length * 8));
}

// Encrypts for one subscription ({ keys: { p256dh, auth } }). Returns the aes128gcm body.
export async function encryptForSubscription(subscription, plaintext, { salt, serverKeys } = {}) {
  const uaPublic = unb64url(subscription.keys.p256dh);
  const authSecret = unb64url(subscription.keys.auth);
  const server = serverKeys ?? (await crypto.subtle.generateKey({ name: "ECDH", namedCurve: "P-256" }, true, ["deriveBits"]));
  const asPublic = new Uint8Array(await crypto.subtle.exportKey("raw", server.publicKey));
  const uaKey = await crypto.subtle.importKey("raw", uaPublic, { name: "ECDH", namedCurve: "P-256" }, false, []);
  const shared = new Uint8Array(await crypto.subtle.deriveBits({ name: "ECDH", public: uaKey }, server.privateKey, 256));

  const ikm = await hkdf(authSecret, shared, concat(te.encode("WebPush: info\0"), uaPublic, asPublic), 32);
  salt = salt ?? crypto.getRandomValues(new Uint8Array(16));
  const cek = await hkdf(salt, ikm, te.encode("Content-Encoding: aes128gcm\0"), 16);
  const nonce = await hkdf(salt, ikm, te.encode("Content-Encoding: nonce\0"), 12);
  const aes = await crypto.subtle.importKey("raw", cek, "AES-GCM", false, ["encrypt"]);
  const padded = concat(te.encode(plaintext), new Uint8Array([2])); // one record, last-record delimiter
  const ciphertext = new Uint8Array(await crypto.subtle.encrypt({ name: "AES-GCM", iv: nonce }, aes, padded));

  const header = new Uint8Array(16 + 4 + 1 + asPublic.length);
  header.set(salt, 0);
  new DataView(header.buffer).setUint32(16, 4096);
  header[20] = asPublic.length;
  header.set(asPublic, 21);
  return concat(header, ciphertext);
}

// VAPID: a short signed note saying which server sends the push. privateJwk is the relay's secret key.
export async function vapidHeader(endpoint, privateJwk, subject, nowSeconds = Math.floor(Date.now() / 1000)) {
  const jwk = typeof privateJwk === "string" ? JSON.parse(privateJwk) : privateJwk;
  const key = await crypto.subtle.importKey("jwk", jwk, { name: "ECDSA", namedCurve: "P-256" }, false, ["sign"]);
  const head = b64url(te.encode(JSON.stringify({ typ: "JWT", alg: "ES256" })));
  const body = b64url(te.encode(JSON.stringify({ aud: new URL(endpoint).origin, exp: nowSeconds + 12 * 3600, sub: subject })));
  const signature = await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, key, te.encode(`${head}.${body}`));
  const publicKey = b64url(concat(new Uint8Array([4]), unb64url(jwk.x), unb64url(jwk.y)));
  return `vapid t=${head}.${body}.${b64url(signature)}, k=${publicKey}`;
}

export function vapidPublicKey(privateJwk) {
  const jwk = typeof privateJwk === "string" ? JSON.parse(privateJwk) : privateJwk;
  return b64url(concat(new Uint8Array([4]), unb64url(jwk.x), unb64url(jwk.y)));
}

// Sends one push. Returns "sent", "gone" (the subscription no longer exists: forget it) or "failed".
export async function sendPush(subscription, payload, env) {
  if (!env.VAPID_PRIVATE_JWK) return "failed";
  const body = await encryptForSubscription(subscription, payload);
  const res = await fetch(subscription.endpoint, {
    method: "POST",
    headers: {
      authorization: await vapidHeader(subscription.endpoint, env.VAPID_PRIVATE_JWK, env.VAPID_SUBJECT || "mailto:admin@example.com"),
      "content-encoding": "aes128gcm",
      "content-type": "application/octet-stream",
      ttl: "3600",
      urgency: "high",
    },
    body,
  });
  if (res.status === 404 || res.status === 410) return "gone";
  return res.ok ? "sent" : "failed";
}
