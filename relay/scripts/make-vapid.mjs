// Makes the relay's key pair for phone notifications (Web Push "VAPID"). Run once:
//   node scripts/make-vapid.mjs
// then store the printed private key as a Cloudflare secret (it never goes into the repository):
//   npx wrangler secret put VAPID_PRIVATE_JWK      (paste the line when asked)
const pair = await crypto.subtle.generateKey({ name: "ECDSA", namedCurve: "P-256" }, true, ["sign", "verify"]);
const jwk = await crypto.subtle.exportKey("jwk", pair.privateKey);
console.log("Private key (secret, keep it out of the repository):");
console.log(JSON.stringify({ kty: jwk.kty, crv: jwk.crv, x: jwk.x, y: jwk.y, d: jwk.d }));
console.log("\nNext: npx wrangler secret put VAPID_PRIVATE_JWK   and paste the line above.");