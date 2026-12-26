import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { check, satisfies } from "../check-locks.mjs";

const pkg = (deps = { react: "^18.3.1" }, dev = { vite: "~5.4.0" }) =>
  JSON.stringify({ name: "app", version: "0.6.0", dependencies: deps, devDependencies: dev });
const lock = ({ deps = { react: "^18.3.1" }, dev = { vite: "~5.4.0" }, react = "18.3.1", vite = "5.4.21", version = "0.6.0" } = {}) => JSON.stringify({
  name: "app", version, lockfileVersion: 3,
  packages: {
    "": { name: "app", version, dependencies: deps, devDependencies: dev },
    "node_modules/react": { version: react, integrity: "sha512-x" },
    "node_modules/vite": { version: vite, dev: true, integrity: "sha512-y" },
  },
});

test("a lock file that matches its package.json passes", () => {
  assert.deepEqual(check(pkg(), lock()).problems, []);
});

test("a changed range or a new package fails", () => {
  assert.equal(check(pkg({ react: "^19.0.0" }), lock()).problems.length >= 1, true);
  assert.equal(check(pkg({ react: "^18.3.1", zod: "^3.0.0" }), lock()).problems.length >= 1, true);
  assert.equal(check(pkg({}, {}), lock()).problems.length >= 1, true);
});

test("a locked version outside its range fails", () => {
  assert.match(check(pkg(), lock({ react: "17.0.2" })).problems.join("\n"), /react/);
  assert.match(check(pkg(), lock({ vite: "5.5.0" })).problems.join("\n"), /vite/);
});

test("another version of the package itself fails", () => {
  assert.match(check(pkg(), lock({ version: "0.1.0" })).problems.join("\n"), /0\.1\.0/);
});

test("entries without an integrity hash are counted", () => {
  const l = JSON.parse(lock());
  delete l.packages["node_modules/react"].integrity;
  const r = check(pkg(), JSON.stringify(l));
  assert.deepEqual(r.problems, []);
  assert.deepEqual(r.noIntegrity, ["node_modules/react"]);
});

test("ranges", () => {
  assert.ok(satisfies("18.3.1", "^18.3.1"));
  assert.ok(satisfies("18.9.0", "^18.3.1"));
  assert.ok(!satisfies("19.0.0", "^18.3.1"));
  assert.ok(!satisfies("18.3.0", "^18.3.1"));
  assert.ok(satisfies("0.2.5", "^0.2.1") && !satisfies("0.3.0", "^0.2.1"));
  assert.ok(satisfies("5.4.21", "~5.4.0") && !satisfies("5.5.0", "~5.4.0"));
  assert.ok(satisfies("4.158.0", "4.158.0") && !satisfies("4.158.1", "4.158.0"));
});

test("the app and relay lock files in the repository match", () => {
  for (const d of ["app", "relay"]) {
    const read = (f) => readFileSync(new URL(`../../${d}/${f}`, import.meta.url), "utf8");
    assert.deepEqual(check(read("package.json"), read("package-lock.json")).problems, [], d);
  }
});
