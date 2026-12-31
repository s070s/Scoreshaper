# ScoreShaper full audit 2026-12-22: rules

Audited: app 2.10.0, main `d56aaf70`. Only read: nothing is fixed here, no build, no test run, no app start. Every kept
finding becomes a fix task in `ScoreShaper/tasks`.

## Severity (worst realistic outcome for a normal user, never how hard the fix is; unsure between two: the lower one)

| Severity | Meaning | Examples |
|---|---|---|
| critical | Lost or damaged data, a silently wrong result, a crash on a common path, a dead end with no way out, a security hole. | A save drops notes; a tool changes notes it was not given; the app cannot start with old settings. |
| high | A feature does not do what its name, tooltip or guide says, or a common task is blocked; an accessibility blocker; a test that passes while important behaviour is broken. | Undo undoes two steps; a saved setting is never used; a menu line does nothing. |
| medium | Friction or partly wrong behaviour in a less common case; unclear or wrong text a user acts on; missing tests for risky code; a duplicated rule that already differs. | An error that does not say what to do; a dialog that forgets a value; a crash that needs an unusual setup. |
| low | Polish or small debt, no wrong result. A user could notice it, or it makes the next change to this code riskier. | A label in the wrong case; dead code; a tooltip that names an old menu. |

## Areas

| Area | What counts |
|---|---|
| `functional` | Wrong result, unhandled edge case (empty selection, one note, last bar, tuplets, ties, grace notes, several voices, two staves, drums, 7 and 8 strings, capo, pickup bar, very long song), undo not one exact step, state not saved or restored, enabled when it cannot work, a setting with no effect, a feature wired on one end only. |
| `data-loss` | Anything that can lose or damage a user's song, settings, templates, presets, recordings or library: saves, backups, overwrites, deletes, interrupted writes, a newer or older settings file, two copies of the app. |
| `reliability` | Crashes, hangs, deadlocks, races, work on the wrong thread, exceptions swallowed or not handled, leaks of handles, timers, events or memory, wrong behaviour when closed or cancelled during work. |
| `security` | Files from strangers (.gp, .mid, .xml, .zip, audio): path escape, XML entities, zip bombs, endless loops; process starts, links, DLL loading, secrets, privacy (what logs and support texts reveal). |
| `sound` | Missing, wrong, hanging or clicking sound, wrong timing, velocity or instrument, a preview that plays something else than the result. Judged from the code; nobody listens. |
| `performance` | Work on the window's thread over 100 ms, work repeated per note or per redraw, growth without a limit. Big-song open time and batch memory already have tasks (`SS-PERF-*`). |
| `ui` | Layout, alignment, clipped or overlapping text, contrast, dark and high-contrast look, scaling, small windows, focus and disabled states, icons. |
| `ux` | Too many steps, missing feedback, surprising results, no cancel or way back, lost work on a slip, things that cannot be found. |
| `accessibility` | Keyboard reach, focus order, screen reader names and announcements, text scaling, motion, colour as the only signal. |
| `help` | Guide, tooltips, Shortcuts window, quick start and in-app hints: wrong, missing, out of date, other names than on screen. |
| `language` | Wording of visible texts: plain English for a guitarist, one term per thing, capitalisation (sentence case for menus, tools and dialogs), spelling, tone. |
| `ai-feel` | Signs the app was generated: two names or two ways for one thing, texts that over-explain, near-identical options, uneven sizes, bolted-on parts. |
| `test-health` | Tests that cannot fail, test the wrong thing, depend on time, order, culture or the PC, or are missing for risky code. |
| `maintainability` | Dead code, a rule written twice that differs, a class that does several jobs and causes real mistakes, misleading names or comments. No style opinions. |
| `dependencies` | Outdated in a harmful way, vulnerable, unused or unlicensed packages and assets; licence or notice texts missing or wrong. |
| `release-docs` | Release scripts, Demo/Full differences, installer texts, store texts, README, MAINTAINING, CHANGELOG: wrong, broken or out of date. |

## What is not a finding

- Owner decisions (`HANDOFF.md`, `SPEC.md` section 6, guide). In short: relative major and minor are one key (C/Am); an
  unplayable note fails the song; exact copies go to the Recycle Bin; Start has 3 steps; no sample songs; English only, no
  translation or string table; no licence check, no code signing; Demo never saves in the Editor and saves 10 songs per run;
  no underlined access-key letters; only itch.io; marks a Guitar Pro save loses are not built; a Guitar Pro save rounds
  MIDI-only values with one warning; keys follow Guitar Pro 8; letters A to G write notes only on tracks without strings;
  Basic Pitch and beat_this are accepted; score; support is by the address on the shop page and by itch.io comments (owner, 2026-12-10).
- Wishes for new features. A feature that the app, guide or store text promises and does not have is a finding.
- Work already in an open task (`known.tsv`, kind `open-task`): report only what is broken today, with `open_task` set.
- Old findings (`known.tsv`, kind `old-finding`): fixed; report only when the code shows the problem is back, and name the old id.
- Personal style, "could be cleaner", guesses without a line of code, and problems of alphaTab or Windows that the app cannot influence.

## Proof

Every finding quotes `path:line` with the symbol and says what the code does, step by step, from the user's action to the
wrong outcome. Read the callers: a guard one level up kills many findings. `confidence`: `confirmed` when the code shows it
completely, `likely` when a part depends on how WPF, alphaTab, Windows or a device behaves at run time. `needs_live` is true
when only the running app can settle it (look, sound, screen reader, timing).

## Questions

Add a `question` only when there is more than one sensible fix. Choose the simplest correct one that surprises users least,
and say why. When only the owner can decide (price, licence, public text, dropping a feature), set `owner_question` to true.
