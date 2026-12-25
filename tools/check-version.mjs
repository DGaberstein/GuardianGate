// Checks that the version is the same everywhere. The one source is <Version> in service/GuardianGate.Service.csproj;
// app/package.json, relay/package.json and app/src/version.js must match it, and so must the tag on a tag build.
//   node tools/check-version.mjs          compare the files
//   node tools/check-version.mjs v0.6.0   also compare the tag
// Exits with 1 and lists every difference.
import { readFileSync } from "node:fs";
import { fileURLToPath, pathToFileURL } from "node:url";
import { dirname, join } from "node:path";

const pkgVersion = (text) => {
  try { return JSON.parse(text).version ?? null; } catch { return null; }
};

export function check({ csproj, appPkg, relayPkg, versionJs }, tag) {
  const problems = [];
  const project = /<Version>\s*([^<\s]+)\s*<\/Version>/.exec(csproj ?? "")?.[1] ?? null;
  if (!project) return ["service/GuardianGate.Service.csproj has no <Version>"];
  const others = [
    ["app/package.json", pkgVersion(appPkg)],
    ["relay/package.json", pkgVersion(relayPkg)],
    ["app/src/version.js", /APP_BUILD\s*=\s*"([^"]*)"/.exec(versionJs ?? "")?.[1] ?? null],
  ];
  for (const [file, v] of others)
    if (v !== project) problems.push(`${file} says ${v ?? "nothing"}, the project says ${project}`);
  if (tag != null && tag !== "" && tag !== `v${project}`)
    problems.push(`tag ${tag} does not match the project version v${project}`);
  return problems;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const root = join(dirname(fileURLToPath(import.meta.url)), "..");
  const read = (p) => { try { return readFileSync(join(root, p), "utf8"); } catch { return ""; } };
  const problems = check({
    csproj: read("service/GuardianGate.Service.csproj"),
    appPkg: read("app/package.json"),
    relayPkg: read("relay/package.json"),
    versionJs: read("app/src/version.js"),
  }, process.argv[2]);
  for (const p of problems) console.error(p);
  if (problems.length === 0) console.log("Version check passed.");
  process.exit(problems.length === 0 ? 0 : 1);
}
