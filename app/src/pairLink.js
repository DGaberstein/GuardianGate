// The pairing link carries the family key after "#pair=". The key must not stay in the address bar or the
// browser history, whether or not the phone pairs with it.

// The hash without its pair=... part ("" when nothing else is left).
export function stripPairHash(hash) {
  const text = String(hash ?? "");
  if (!text.startsWith("#")) return text;
  const parts = text.slice(1).split("&");
  const kept = parts.filter((p) => !p.startsWith("pair="));
  if (kept.length === parts.length) return text;
  return kept.length ? "#" + kept.join("&") : "";
}
