import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";

// Every folder with node test files is run by the build, so a test added there also guards the pull requests.
const root = new URL("../../", import.meta.url);
const build = fs.readFileSync(new URL(".github/workflows/build.yml", root), "utf8");

test("the build runs the node tests of the app, the tools and the relay", () => {
  for (const dir of ["app/test", "tools/test", "relay/test"]) {
    const files = fs.readdirSync(new URL(dir + "/", root)).filter((f) => f.endsWith(".test.mjs"));
    assert.ok(files.length > 0, `${dir} has test files`);
    assert.match(build, new RegExp(`node --test [^\\n]*"${dir}/\\*\\.test\\.mjs"`), `${dir} is run by build.yml`);
  }
});

// service/DesignTokens.cs and relay/src/design.js are made from design/gg.css. The build stops before it compiles
// anything when one of them was not made again after the stylesheet changed.
test("the build checks that the look is in step, right after the lock files", () => {
  const locks = build.indexOf("run: node tools/check-locks.mjs");
  const look = build.indexOf("run: node tools/design-sync.mjs --check");
  const tests = build.indexOf("run: dotnet test service.Tests");
  assert.ok(locks > 0 && look > locks && tests > look, "lock check, then the look, then the tests");
  assert.equal(build.split("node tools/design-sync.mjs").length - 1, 1, "the look is checked once, and never written by the build");
});
