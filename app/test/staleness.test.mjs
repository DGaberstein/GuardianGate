import { test } from "node:test";
import assert from "node:assert/strict";
import { WAIT_MS, waitText, ageLabel, isStale } from "../src/staleness.js";
import { LIVE } from "../src/liveText.js";

test("the first 10 seconds just wait", () => {
  assert.equal(WAIT_MS, 10000);
  assert.equal(waitText(0, "connecting"), "waiting");
  assert.equal(waitText(9999, "pc-offline"), "waiting");
});

test("after 10 seconds the page says what is wrong", () => {
  assert.equal(waitText(10000, "pc-offline"), "wait_pcoff");
  assert.equal(waitText(15000, "connecting"), "wait_pcoff");
  assert.equal(waitText(15000, "online"), "wait_pcoff");
  assert.equal(waitText(15000, "offline"), "wait_off");
  assert.equal(waitText(15000, "offline", true), "wait_pc");
  assert.equal(waitText(15000, "connecting", true), "wait_pc");
});

test("only a reachable PC has fresh numbers", () => {
  assert.equal(isStale("online"), false);
  assert.equal(isStale("home"), false);
  for (const s of ["pc-offline", "offline", "connecting"]) assert.equal(isStale(s), true);
});

test("old numbers carry the time they are from", () => {
  const seen = new Date(2026, 4, 3, 14, 2).getTime();
  assert.equal(ageLabel(seen, seen + 5 * 60000, "de"), "14:02");
  assert.equal(ageLabel(new Date(2026, 4, 3, 9, 5).getTime(), seen, "en-GB"), "09:05");
  assert.equal(ageLabel(new Date(2026, 4, 1, 20, 30).getTime(), seen, "de"), "1.5. 20:30");
  assert.equal(ageLabel(new Date(2026, 4, 1, 20, 30).getTime(), seen, "en-US"), "5/1 20:30"); // the date as the language writes it
  assert.equal(ageLabel(new Date(2026, 4, 1, 20, 30).getTime(), seen, "en-GB"), "01/05 20:30");
  assert.equal(ageLabel(null, seen), null);
});

test("the texts exist in English and German", () => {
  for (const lang of ["en", "de"]) {
    for (const k of ["wait_pcoff", "wait_off", "wait_pc", "as_of", "retry"]) assert.ok(LIVE[lang][k], `${k} missing in ${lang}`);
    assert.ok(LIVE[lang].as_of.includes("{time}"));
  }
});
