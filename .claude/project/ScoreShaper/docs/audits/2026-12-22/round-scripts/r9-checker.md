# Rules for a checker of round 9 (ScoreShaper full audit, reading only)

1. Folder A = .claude\project\ScoreShaper\docs\audits\2026-12-22. Read A\VERIFY.md first and follow it exactly (it points to BRIEF.md and RUBRIC.md; the section "Never" of BRIEF.md holds for you too).
2. This round counts only what is really new: compare each finding with the text in kept.json (not only the title; the field `also` holds joined ones, links.json `notes` the added words) and with the other findings and verdicts of round 9 (findings/r9, verdicts/r9). Mark it a duplicate when the root cause and fix of the other one cover it.
3. Try to disprove every finding in the current code (sources of alphaTab and MeltySynth: path in BRIEF.md). Work each case through with your own real values, not with the auditor's script. Recount the biggest number of each with your own small script on the real songs.
4. Weigh the severities by the rubric, also upwards. Where the behaviour may be on purpose, look for the owner's decision (HANDOFF.md, SPEC.md, DECISIONS.md, task files, git log).
5. Judge each fix: the simplest that removes the cause, breaks no neighbour, and can be built as written. Name in `why` other findings that share the fix or must come first.
6. When the fix of a kept finding must change because of a new one, give the exact words for its task in `why`: ADD TO <task id> (<known finding id>): '<text without single quotes inside>'. task-map.json gives the task of a finding.
7. Second job: the places the auditors left open (`not_checked`), as far as reading can settle them, and what the prompt names. What is wrong and new against titles.tsv becomes an `extra` finding (same form as an auditor's, ids R9-V<ID>-001).
8. Output: one file per auditor file, A\verdicts\r9\<ID>.json. Run `node check-audit.mjs --file verdicts/r9/<ID>.json` in A for each.
9. Read only; no dotnet, no .NET calls through PowerShell, no app, no sound or model runs, no helpers of your own. Give rg always a path, and never a path with ../ in it. Scratch files: C:\Users\GS\AppData\Local\Temp\claude, names that start with v and the first id in small letters and a dash.
10. Final reply: at most 12 lines (counts per verdict, every Critical, High and Medium with its verdict, extra findings, corrections for kept findings).
