// Checks that app/package-lock.json and relay/package-lock.json belong to their package.json, so `npm ci` in the
// build installs exactly the locked versions (npm ci stops when they do not match).
//   node tools/check-locks.mjs
// Exits with 1 and lists every difference. Entries without an integrity hash are listed but do not fail.
import { readFileSync } from "node:fs";
import { fileURLToPath, pathToFileURL } from "node:url";
import { dirname, join } from "node:path";

const KINDS = ["dependencies", "devDependencies", "optionalDependencies", "peerDependencies"];

const parts = (v) => {
  const m = /^(\d+)\.(\d+)\.(\d+)(-[\w.-]+)?$/.exec(String(v).trim());
  return m ? { n: [Number(m[1]), Number(m[2]), Number(m[3])], pre: m[4] ?? "" } : null;
};
const cmp = (a, b) => a.n[0] - b.n[0] || a.n[1] - b.n[1] || a.n[2] - b.n[2];

// Enough of npm's ranges for these files: exact "1.2.3", "^1.2.3", "~1.2.3". Anything else is not judged (true).
export function satisfies(version, range) {
  const v = parts(version);
  const r = String(range).trim();
  const op = r[0] === "^" || r[0] === "~" ? r[0] : "";
  const base = parts(op ? r.slice(1) : r);
  if (!v || !base) return true;
  if (!op) return cmp(v, base) === 0 && v.pre === base.pre;
  if (cmp(v, base) < 0) return false;
  if (op === "~") return v.n[0] === base.n[0] && v.n[1] === base.n[1];
  if (base.n[0] > 0) return v.n[0] === base.n[0];
  if (base.n[1] > 0) return v.n[0] === 0 && v.n[1] === base.n[1];
  return v.n[0] === 0 && v.n[1] === 0 && v.n[2] === base.n[2];
}

const same = (a = {}, b = {}) => {
  const ka = Object.keys(a).sort(), kb = Object.keys(b).sort();
  return ka.length === kb.length && ka.every((k, i) => k === kb[i] && a[k] === b[k]);
};

export function check(pkgText, lockText) {
  const problems = [];
  let pkg, lock;
  try { pkg = JSON.parse(pkgText); } catch { return { problems: ["package.json cannot be read"], noIntegrity: [] }; }
  try { lock = JSON.parse(lockText); } catch { return { problems: ["package-lock.json cannot be read"], noIntegrity: [] }; }
  const root = lock?.packages?.[""];
  if (!(lock.lockfileVersion >= 2) || !root) return { problems: ["package-lock.json is too old (lockfileVersion 2 or 3 needed)"], noIntegrity: [] };
  if (lock.name !== pkg.name || root.name !== pkg.name) problems.push(`name: lock says ${lock.name}, package.json says ${pkg.name}`);
  if (lock.version !== pkg.version || root.version !== pkg.version) problems.push(`version: lock says ${lock.version}, package.json says ${pkg.version}`);
  for (const kind of KINDS) {
    if (!same(pkg[kind], root[kind])) problems.push(`${kind} in package.json and package-lock.json differ`);
    for (const [name, range] of Object.entries(pkg[kind] ?? {})) {
      const entry = lock.packages[`node_modules/${name}`];
      if (!entry) { if (kind !== "peerDependencies" && kind !== "optionalDependencies") problems.push(`${name} is not in package-lock.json`); continue; }
      if (!satisfies(entry.version, range)) problems.push(`${name}: locked ${entry.version} is outside ${range}`);
    }
  }
  const noIntegrity = Object.entries(lock.packages).filter(([k, v]) => k && !v.link && !v.integrity).map(([k]) => k);
  return { problems, noIntegrity };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const root = join(dirname(fileURLToPath(import.meta.url)), "..");
  const read = (p) => { try { return readFileSync(join(root, p), "utf8"); } catch { return ""; } };
  let failed = false;
  for (const dir of ["app", "relay"]) {
    const { problems, noIntegrity } = check(read(`${dir}/package.json`), read(`${dir}/package-lock.json`));
    for (const p of problems) console.error(`${dir}: ${p}`);
    if (noIntegrity.length) console.log(`${dir}: ${noIntegrity.length} locked packages have no integrity hash yet (run npm install once with internet to add them)`);
    failed ||= problems.length > 0;
  }
  if (!failed) console.log("Lock files match.");
  process.exit(failed ? 1 : 0);
}
