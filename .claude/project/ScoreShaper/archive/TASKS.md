# ScoreShaper – open tasks

The one list of work that is still open. Done work is in [release/CHANGELOG.txt](../release/CHANGELOG.txt) and the Git
history; how to do the upkeep is in [MAINTAINING.md](../MAINTAINING.md). Last updated: 2026-10-28.

## Now

| # | Task | Who | Notes |
|---|---|---|---|
| 0 | Follow the sales plan | Owner + Claude | [SALES-PLAN.md](SALES-PLAN.md) (2026-10-28): 3 weeks after launch both stores had about 0 outside visitors and 0 sales, and Gumroad still delivers 1.1.0. Fix the pages, free demo, video, promotion push, Microsoft Store. It replaces tasks 1 and 1e. |
| 1 | Promote the launch (both stores live since 2026-10-07: s070s.gumroad.com/l/scoreshaper and s070s.itch.io/scoreshaper; launch price USD 14 until 2026-10-21) | Owner | Upload `release/video/ScoreShaper-demo-16x9.mp4` to YouTube and put the link on the itch.io page ("Gameplay video or trailer"); post the 9x16 video on Shorts/TikTok; post both links in guitar and MIDI communities (read each group's rules). |
| 1a | Finish the store tests | Owner | Gumroad: buy with the 100 % code in a private window and start the app. itch.io: start the app from the download-key test, then delete that key (Distribute → Download keys). |
| 1b | Publish the Gumroad workflow "Review request after 3 days" | Owner | Gumroad allows it only after USD 100 earned and a first payout. Publish with "Also send to past customers" on. |
| 1c | Check that itch.io lists the page | Owner | By 2026-10-14 search itch.io for "ScoreShaper"; if it is still missing, ask itch.io support whether the page waits for review. Gumroad Discover follows after the first real sale. |
| 1d | Ask a Greek accountant | Owner | Whether to register a business activity (έναρξη δραστηριότητας) for the sales, and how to declare the income. US tax: W-8BEN on itch.io, 0 % withholding. |
| 1e | Upload version 1.2.0 to both stores | Owner | Zip from `release/out` (built by `pwsh release/make-release.ps1`), the 7 screenshots and covers from `release/images` (refreshed 2026-10-10), and `screenshot-7-sheet.png` plus `sample-sheet.pdf` (a free sample download). Add the SHA-256 from the `.sha256.txt` next to the zip to each page. Paste the updated store texts from `release/STORE-LISTING.md` (42 presets; new presets "Printable practice sheets per instrument" and "1-bar riffs, each once in all songs"). Price stays USD 19. |
| 2 | Translations: German, Spanish, French, Portuguese (Brazil), Italian, Greek | Claude (Opus 5.5, High effort) | Paste [prompts/translations.md](prompts/translations.md) into a new session. Native-speaker review before advertising a language. |
| 3 | Make every detection method more accurate | Claude (Opus 5.5, High effort) | Paste [prompts/detection-accuracy.md](prompts/detection-accuracy.md) into a new session. It measures first, improves, and proves no result got worse. |

## Regular upkeep

| When | Task | Notes |
|---|---|---|
| Monthly | Merge Dependabot pull requests whose build is green | Updates to AlphaTab or DryWetMidi also need the library check in MAINTAINING.md. |
| Yearly | Yearly check | MAINTAINING.md, "Yearly check" (about 30 minutes). |
| Nov 2027 – Nov 2028 | Move from .NET 10 to .NET 12 (long-term support) | .NET 10 updates end in November 2028; steps in MAINTAINING.md, "Upgrade .NET". |

## Ideas not chosen yet

From the feature research of 2026-10-04 (features 1–4 and 6–9 were built in 1.1.0; printable PDF sheets and the
watch folder in 1.2.0):

- **Microsoft Store version** (MSIX): no "Windows protected your PC" warning, but needs a developer account.
- **License keys** checked by the app (for example through Lemon Squeezy); not needed for now.

Decided against: downloading tabs from Ultimate Guitar or Songsterr (their terms forbid it), and code signing (too
costly for now; the quick start guide explains the Windows warning).
