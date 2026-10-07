# ScoreShaper – open tasks

The one list of work that is still open. Done work is in [release/CHANGELOG.txt](../release/CHANGELOG.txt) and the Git
history; how to do the upkeep is in [MAINTAINING.md](../MAINTAINING.md). Last updated: 2026-10-06.

## Now

| # | Task | Who | Notes |
|---|---|---|---|
| 1 | Upload version 1.1.0 to Gumroad and itch.io | Owner | Zip from `release/out` (or the green GitHub build), covers and the 6 screenshots from `release/images`; steps in [STORE-LISTING.md](../release/STORE-LISTING.md) sections 5–6. |
| 2 | Make every detection method more accurate | Claude (Opus 5.5, High effort) | Paste [prompts/detection-accuracy.md](prompts/detection-accuracy.md) into a new session. It measures first, improves, and proves no result got worse. |

## Regular upkeep

| When | Task | Notes |
|---|---|---|
| Monthly | Merge Dependabot pull requests whose build is green | Updates to AlphaTab or DryWetMidi also need the library check in MAINTAINING.md. |
| Yearly | Yearly check | MAINTAINING.md, "Yearly check" (about 30 minutes). |
| Nov 2027 – Nov 2028 | Move from .NET 10 to .NET 12 (long-term support) | .NET 10 updates end in November 2028; steps in MAINTAINING.md, "Upgrade .NET". |

## Ideas not chosen yet

From the feature research of 2026-10-04 (features 1–4 and 6–9 were built in 1.1.0):

- **Printable tab sheets (PDF/PNG)** for every part: alphaTab can draw tab and notes, but it probably needs one
  extra drawing package (ask before adding it).
- **Watch folder**: process new song files as soon as they land in a folder, such as Downloads.
- **Microsoft Store version** (MSIX): no "Windows protected your PC" warning, but needs a developer account.
- **License keys** checked by the app (for example through Lemon Squeezy); not needed for now.

Decided against: downloading tabs from Ultimate Guitar or Songsterr (their terms forbid it), and code signing (too
costly for now; the quick start guide explains the Windows warning).
