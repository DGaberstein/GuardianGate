import { test } from "node:test";
import assert from "node:assert/strict";
import { check } from "../check-version.mjs";

const files = (v = {}) => ({
  csproj: `<Project>\n  <PropertyGroup>\n    <Version>${v.csproj ?? "0.6.0"}</Version>\n  </PropertyGroup>\n</Project>`,
  appPkg: JSON.stringify({ name: "app", version: v.app ?? "0.6.0" }),
  relayPkg: JSON.stringify({ name: "relay", version: v.relay ?? "0.6.0" }),
  versionJs: `export const APP_BUILD = "${v.js ?? "0.6.0"}";\n`,
  updateKey: `public static class UpdateKey\n{\n    public const string PublicKey = "${v.key ?? "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE"}";\n}\n`,
});

test("equal versions pass, with and without a matching tag", () => {
  assert.deepEqual(check(files()), []);
  assert.deepEqual(check(files(), "v0.6.0"), []);
});

test("a tag that differs from the project version fails", () => {
  const problems = check(files(), "v0.6.1");
  assert.equal(problems.length, 1);
  assert.match(problems[0], /v0\.6\.1/);
});

test("a package.json at another version fails", () => {
  const problems = check(files({ app: "0.1.0" }));
  assert.equal(problems.length, 1);
  assert.match(problems[0], /app\/package\.json/);
  assert.equal(check(files({ relay: "0.1.0" })).length, 1);
  assert.equal(check(files({ js: "0.6.1" })).length, 1);
});

test("a missing version is a problem", () => {
  assert.ok(check({ ...files(), csproj: "<Project />" }).length > 0);
  assert.ok(check(files(), "latest").length > 0);
});

test("a tag build without the release public key fails", () => {
  const problems = check(files({ key: "" }), "v0.6.0");
  assert.equal(problems.length, 1);
  assert.match(problems[0], /UpdateKey\.cs/);
  assert.equal(check({ ...files(), updateKey: "" }, "v0.6.0").length, 1);
});

test("a build without a tag does not need the key yet", () => {
  assert.deepEqual(check(files({ key: "" })), []);
});