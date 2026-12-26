// Writes the relay's start page (relay/src/status-page.js) to a file, so its picture can be taken without a
// running relay: GuardianGate.exe --preview-shots shows the file when GG_SHOT_RELAY_PAGE names it.
//   node tools/render-status-page.mjs <out.html> [en|de]
//   $env:GG_SHOT_RELAY_PAGE = '<out.html>'; GuardianGate.exe --preview-shots <folder> --only relay
import { writeFileSync } from "node:fs";
import { pathToFileURL } from "node:url";
import { statusPage } from "../relay/src/status-page.js";

export const LANGUAGES = ["en", "de"];

// The page as the relay sends it, in English unless German is asked for.
export function render(language = "en") {
  if (!LANGUAGES.includes(language)) throw new Error(`language must be one of ${LANGUAGES.join(", ")}`);
  return statusPage(language);
}

// The command: writes the page and returns the exit code (0 written, 1 refused, 2 no file named).
export function run(args, say = console) {
  const [out, language] = args;
  if (!out) {
    say.error("usage: node tools/render-status-page.mjs <out.html> [en|de]");
    return 2;
  }
  try {
    writeFileSync(out, render(language));
    say.log(`Start page written: ${out}`);
    return 0;
  } catch (e) {
    say.error(e.message);
    return 1;
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) process.exit(run(process.argv.slice(2)));