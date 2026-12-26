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
