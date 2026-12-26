# The website's stylesheet, as it was on one day

GuardianGate takes its look from its website, https://guardiangate.gaberstein.dev/. The files here are exact copies
of two files of the website. They are kept so that `design/gg.css` can be compared with them, and so that a later
change of the website shows up as a difference. They are never edited and the product never loads them.

| File | Copied from | Date | Bytes |
|---|---|---|---|
| `site-2026-12-26.css` | https://guardiangate.gaberstein.dev/assets/site.css | 2026-12-26 | 74311 |
| `dots-2026-12-26.js` | https://guardiangate.gaberstein.dev/assets/dots.js | 2026-12-26 | 7587 |

`site.css` is the whole look: the tokens in `:root`, the dot grid, the buttons, the panels, the phone and the PC
window. `dots.js` holds the 5 by 7 dot letters, the shield and the 9 by 9 dot signs.

The copies are stored byte for byte: line feeds only, UTF-8 without a byte-order mark. The `.gitattributes` file in
this folder keeps Git from changing their line ends. `tools/test/design.test.mjs` compares the sizes in the table
with the files.

## Before any change of style

Fetch https://guardiangate.gaberstein.dev/assets/site.css again. When its size and its first and last 500 characters
equal the copy here, the website has not changed. When they differ, renew the copies first:

1. Save the two files as `site-<yyyy-mm-dd>.css` and `dots-<yyyy-mm-dd>.js` with the date of the fetch, byte for
   byte, and delete the older copies (Git keeps them).
2. Put the new names, the date and the sizes into the table above.
3. Bring `design/gg.css` in line. Every token it shares with the website's `:root` takes the website's value, and
   every rule it copied is copied again. The differences that are kept on purpose are listed at the top of `gg.css`.
4. Run `node tools/design-sync.mjs`. It writes `service/DesignTokens.cs` and `relay/src/design.js`.
5. Run `node tools/test/design.test.mjs` and `node relay/test/status-page.test.mjs`, then the C# tests
   (`DesignTokensTests`).

The website's own folder is never changed from here.
