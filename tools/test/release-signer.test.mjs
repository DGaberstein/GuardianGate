import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";

const root = new URL("../../", import.meta.url);
const read = (p) => fs.readFileSync(new URL(p, root), "utf8");

// The owner makes the key and signs on their own PC. With only a newer .NET there (no .NET 8), the tool
// stopped with "You must install or update .NET" before it did anything.
test("the signing tool starts on a PC that has only a newer .NET", () => {
  assert.match(read("tools/ReleaseSigner/ReleaseSigner.csproj"), /<RollForward>Major<\/RollForward>/);
});

// Both scripts start the tool the same way, so the setting above covers the key script and the signing script.
test("the key and signing scripts run the signing tool", () => {
  for (const script of ["installer/new-signing-key.ps1", "installer/sign-release.ps1"]) {
    assert.match(read(script), /dotnet run --project \(Join-Path \$root 'tools\\ReleaseSigner'\)/, script);
  }
});
