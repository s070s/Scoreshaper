# ScoreShaper whole-app audit 2026-12: rules

Task SS-QA-AUDIT. Every row of `inventory.json` (built by `build-inventory.mjs`) is checked in all 8 areas below by the
lane that owns it (`lanes.json`). The app repo is only read; nothing is fixed in this audit.

## Severity

| Severity | Meaning | Examples |
|---|---|---|
| Critical | No result, a wrong result, lost or damaged data, a crash, or a dead end with no way out. | A tool silently changes notes it was not given; a save drops notes; a dialog that cannot be closed. |
| High | A feature does not do what its name, tooltip or guide says; a buyer would give up or ask for a refund; a common task is blocked. | "Undo" undoes two steps; a setting that is saved but never used; a menu line that does nothing. |
| Medium | Friction: extra steps, unclear wording, a missing hint, an inconsistency a user notices. | Two names for one thing; an error that does not say what to do; a slider without its value. |
| Low | Polish: small spacing, wording or order issues most users never notice. | A tooltip ending without a full stop where all others have one; a 1-px misalignment. |

Rate by the worst realistic outcome for a normal user, not by how hard the fix is. When unsure between two levels,
choose the lower one and say why in `problem`.

## The 8 areas

| Area (`area`) | What counts as an issue |
|---|---|
| `ai-feel` | Signs the app was generated rather than designed by a person: the same thing named two or three ways; texts that over-explain, repeat the label or sound like a chatbot ("Easily ...", "Seamlessly ...", "Note: ..."); options nobody needs or several near-identical options; two ways to do one thing that behave differently; uneven control sizes, spacing, icons or capitalisation between screens; stock-looking or placeholder parts; generic error texts ("An error occurred"); key and mouse behaviour that differs between similar places; features that look bolted on (a dialog with a style of its own). |
| `functional` | The operation does not meet its requirement: wrong result, edge cases not handled (empty selection, one note, last bar, tuplets, ties, drums, 7-string, capo, very long song), undo not one step, state not saved or restored, enabled when it cannot work, a setting with no effect. |
| `sound` | Playback and preview: wrong or missing sound, wrong instrument, notes cut off or hanging, wrong timing, velocity or pitch bend, clicks, a preview that plays something other than the result, sound not stopped on close, volume jumps. Judged from the code, the MIDI events sent and the logs; nobody listens: say so in `how_to_see`. |
| `ui` | Look: layout, alignment, sizes, clipped or overlapping text, contrast, dark theme, high contrast, DPI and small windows, focus visuals, disabled states that look enabled (and the reverse), icons. |
| `ux` | Flow: too many steps, missing feedback (nothing shows that it worked), surprising results, no way to cancel or go back, lost work on a mis-click, keyboard-only use, screen reader names, discoverability. |
| `help` | The guide, tooltips, Shortcuts window and in-app hints: missing, wrong, out of date, not matching the shown names, or a feature the guide never mentions. `INVENTORY.md` column Guide shows rows the guide never names. |
| `language` | Wording of every visible text: plain English a non-technical guitarist understands, one term per thing, consistent capitalisation (the app uses sentence case for menu lines and dialogs and Title Case for tool names: report deviations from the dominant rule), spelling, grammar, punctuation, tone; no underlined access-key letters (owner rule). |
| `performance` | Slow or blocking work: freezes over 100 ms on the window's thread, work repeated per note or per redraw that could be done once, memory that grows, start-up cost. Use the measured numbers in `.claude/project/ScoreShaper/docs/perf/RESULT-SS-PERF.md`; do not measure again. The big-song open decision already waits for the owner: do not report it again. |

## What is not a finding

- Owner decisions already taken (see `.claude/project/ScoreShaper/HANDOFF.md` and the guide): e.g. the Editor stores exact MIDI values that a Guitar Pro save rounds with one warning; the Demo never saves; no access-key underlines.
- Wishes for new features outside what an existing row promises (note them only when their absence makes an existing row fail).
- Tasks the owner dropped: launch/sales, MSIX, test-key, accountant, hands-on checks, translation review.
- Work already planned in an open task (`SS-ED-STAGE2/3/4`, `SS-AU-STAGE2`, `SS-2`, `SS-3`, `SS-PERF-*`): report it only when the current app is broken, and set `open_task`.

## Proof

Every finding names its proof: `src/<path>:<line>` (with the symbol), a test, or a picture path. Critical and High need
code proof that the main session can confirm by reading. `confidence` is `confirmed` when the code shows it, `likely`
when only reasoning or a picture suggests it.

## Questions (real choices only)

A finding gets a `question` only when it has more than one sensible fix, time or scope. The chosen answer is the
least convoluted, most intuitive, simple correct one; it is preselected and not asked of the owner. A finding with one
obvious fix gets no question.
