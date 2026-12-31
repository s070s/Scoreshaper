# Plan: make ScoreShaper maximally professional (price stays USD 19)

## Context
ScoreShaper is live on Gumroad and itch.io at USD 19 (launch USD 14 until 2026-10-21). The "€100" request was a
push for a professional product; the owner keeps the price and wants the app made as professional as possible:
**printable tab sheets (PDF)** that are accurate and look professionally engraved (settings that remove rests
that are only noise), a **watch folder**, **Help menu / About / user guide**, plus **translations** and the
**detection accuracy pass**. No license checks, no trial, no signing, no price/refund/EULA price changes.

Time box: start Wed 2026-10-07 ~23:20, stop at a clean boundary by **Thu ~04:30** (weekly usage resets 05:00;
27 % of the weekly budget left, which may end the work earlier). Everything is weeks of work at normal pace, so
the order below puts the most valuable, riskiest work first; unfinished items become ready prompts in
docs/TASKS.md. Each step ends with build + all tests green + commit + push.

## 1. Printable tab sheets (PDF) — first (~3 h)
Facts from testing alphaTab 1.8.4: the built-in "gdi" engine is broken (wrong font resource name) and "svg"
needs native AlphaSkia; but alphaTab accepts our own drawing surface (`Environment.RenderEngines`,
`RenderEngineFactory`, public `ICanvas`, ~30 members), and page layout delivers one piece per system.
- **Approach: vector PDF via our own `SheetCanvas : ICanvas`** recording each system into an `SKPicture`, pages
  composed with `SKDocument.CreatePdf`; Bravura from alphaTab's embedded resource via `SKTypeface.FromStream`;
  text measured and drawn with `SKFont`. **New package SkiaSharp 3.x (MIT; ~0.6 MB managed + ~11 MB native
  win-x64) — approved by the owner.** Fallback with the same canvas: 300-dpi raster pages, still SkiaSharp only.
- **If a sheet fails its accuracy check:** keep the part's .gp/.mid (already validated) and report the part as
  done with a warning "sheet not made: <reason>" (owner decision); no PDF is written for it.
- **Spike (30 min):** three songs (GP with bends/slides/triplets, drums, MIDI import): no missing Bravura glyphs,
  tab numbers centred, multi-bar rests drawn, same part twice → identical bytes, < 150 ms per 16-bar part.
- **Code in `src/GuitarProWizard.Core/Sheets/`:** `SheetFonts`, `SheetCanvas`, `SheetRenderer` (engine registered
  once + warm-up like `ScoreReader`), `PagePlanner` (pure: A4/Letter, 15/12 mm margins, never splits a system,
  spreads space on full pages, scales an over-tall system), `SheetPdfWriter` (no dates → reproducible bytes),
  `SheetWriter`.
- **Professional look:** `LayoutMode.Page`, `NotationMode.GuitarPro`, staves per setting (keyboards/vocals always
  notes, drums drum notation), bar numbers at line starts, black print colours (no grey staff lines/red numbers),
  alphaTab title/tuning pieces hidden and replaced by our header (title; "Part 2 of 5 · Chorus · bars 17–32";
  "Key G/Em · Tuning Drop D · ♩ = 84 (70 %)"; track names), "Page 1 of 2" footer, no "rendered by" line.
- **Rest clean-up on a sheet copy only** (`SheetCleaner`, `MeterGrid`; .gp/.mid never change): hide rest-only
  extra voices; tidy rests to the longest rests starting on multiples of their length by meter rules (no dotted
  rests in simple meters, dotted beats in 6/8–12/8, half rest only on beats 1/3 in 4/4, whole-bar rest for empty
  bars); never touch rests with tempo/text/chord/lyrics/fermata/dynamics, triplets/grace runs, pickup or
  irregular bars; optional "close small gaps" (Off / 1/32 / 1/16, off by default); multi-bar rests and hide empty
  staves for display. No coarser rhythm grid (would move note starts).
- **Accuracy:** `SheetVerifier` (pattern of `Pitch/PitchVerifier.cs`) checks every note's track, staff, bar,
  voice, start tick, string, fret, pitch/drum, tie; only gap-closing may lengthen a note (within the limit, never
  reaching the next note); same bars/tracks/staves/time signatures; every staff with notes visible; no missing
  symbols. Always on. `OutputValidator.CheckPdf` (%PDF-, %%EOF, page count) inside `WriteValidated`; a sheet
  failure removes only the PDF and adds the warning (not `PartWriter.Fail` for the whole part).
- **Settings** (new `SheetSettings Sheets` group, defaults load for old files, compat test, no FormatVersion
  bump): PDF sheets (off), Paper (A4), Staves (Notes and tab / Tab only / Notes only), Bars per line (auto),
  Note size (Normal / Large), Tidy rests (on), Hide empty voices (on), Multi-bar rests (on), Hide empty staves
  (on), Close small gaps (Off). UI: "PDF sheets" tick on the Output tab, "Printed sheets" section on the Notation
  tab. Preset "Printable practice sheets". CLI via presets/settings files.
- **Wiring:** `OutputFormats.ExtensionsFor(format, makeSheets)` (.gp, .mid, .pdf), one PDF per practice speed,
  none for the speed-up file; `SongProcessor` builds the heading; `PartWriter.WriteFiles` switch by extension,
  sheet copy from the same .gp bytes, inside `TempoScaler.WithSpeed` + `TimeLimit.Run`; `OutputCleaner` + .pdf;
  THIRD-PARTY-NOTICES: SkiaSharp (MIT), Skia (BSD-3), Bravura (SIL OFL 1.1).
- **Tests:** rest tidier/voice hider/gap closer cases, verifier failure cases (moved onset, changed fret, removed
  note, longer note), page planner, renderer (no tab rests with notes, multi-bar rest, no missing symbols, same
  bytes twice), CheckPdf, preset/settings-compat/cleaner/batch updates.
- **Live check:** preset on all 1,163 songs in input/ (failures vs 1.1.0 baseline), open ~20 PDFs covering file
  types, drums, two voices, triplets, bends; PNG renders before/after clean-up.

## 2. Help menu, About and user guide (~1 h)
- Header "Help" menu (`MainViewModel.Help.cs`): User guide (F1), Quick start, What's new, License, Support, About.
  `TextWindow` (embedded EULA/CHANGELOG/THIRD-PARTY-NOTICES/QUICK-START), `AboutWindow` (version, © 2026 s070s,
  trademark note, "Copy support details"), Support (store pages, optional `ProductInfo.SupportEmail`, open logs).
- Guide: Markdown in `docs/manual/en/` → `release/make-manual.ps1` (PowerShell 7 `ConvertFrom-Markdown`) → one
  self-contained `ScoreShaper-Guide.html` (light/dark/print, contents, screenshots); embedded in the exe, opened
  from %LocalAppData%\ScoreShaper\help; also in the zip and `.itch.toml`.

## 3. Watch folder (~1 h)
- `Core/Watching/`: `WatchedFiles` (pure rules: settled after 2 s, stable size/time, readable; rename/delete),
  `FolderWatcher` (FileSystemWatcher, rescan on overflow, retry if the folder vanishes), `FolderWatchRunner` (one
  batch at a time through `BatchProcessor.RunAsync(…, onlyFiles)`, Recycle Bin treated as Skip).
- Shared fixes: `SourceScanner.IsSongFile` used by scanner and watcher (no loops when output is inside input),
  `BatchRun` checks only listed files, unique report folder names.
- App: `MainViewModel.Watch.cs`, "Watch folder / Stop watching" button, settings locked while watching, capped
  rows/log, off at start. Tests with fake events/batches + one real-folder test.

## 4. Release 1.2.0 and texts (~30 min)
Version 1.2.0, CHANGELOG, README, QUICK-START, STORE-LISTING (features and texts only; **price stays USD 19**),
make-images points, new screenshots (Sheets settings, a PDF page, Help menu), `make-release.ps1` (guide in zip),
live run on 1,163 songs, start the built exe.

## 5. Next sessions (prompts written to docs/TASKS.md / docs/prompts/)
- Translations: de, es, fr, pt-BR (neutral `pt`), it, el via one strongly typed `Strings.resx` in Core,
  `x:Static` in XAML, language from Windows with an override in `%AppData%\ScoreShaper\app.json`; fix the three
  places that use shown text as logic first; LanguageTests + pseudo-language test; native review before
  advertising.
- Detection accuracy pass: docs/prompts/detection-accuracy.md (1,163 songs, baseline 1 failure).

## Verification
Build (warnings = errors) + all tests after every step; sheets: verifier on every part of the live run, visual
check of PDFs/PNGs; release: make-release, live run, start the exe, screenshots; `get_usage` at each boundary.
