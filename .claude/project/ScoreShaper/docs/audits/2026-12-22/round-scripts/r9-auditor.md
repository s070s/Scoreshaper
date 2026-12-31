# Rules for an auditor of round 9 (ScoreShaper full audit, reading only)

1. Folder A = .claude\project\ScoreShaper\docs\audits\2026-12-22. Read A\BRIEF.md first and follow it exactly, above all its sections "Round 2 and later" and "Never".
2. Your title and journey stand in A\lanes.json: `workings` for K01-K20, `users[].ninth` for U01-U10. Make the full list (or the full walk, step by step: what you see, click, type and read, the exact words on screen, what the code does with these very songs, what you get) first and work it off to the end.
3. Whatever is wrong and new against titles.tsv is a finding, of any severity. Open titles.tsv only after your own list or walk is complete. About 1,400 findings are known, so an empty list is a good result; never lower the proof rules to have something.
4. A rule rebuilt in a script can be rebuilt wrongly: each broken law is followed through the real C# with its values before it is written down.
5. Output: A\findings\r9\<ID>.json, ids R9-<ID>-001 and so on. In `not_checked` name honestly what you left open. Run `node check-audit.mjs --file findings/r9/<ID>.json` in A at the end.
6. Read only; no dotnet, no .NET calls through PowerShell, no app, no sound or model runs, no helpers of your own. Give rg always a path, and never a path with ../ in it.
7. Scratch files: C:\Users\GS\AppData\Local\Temp\claude, names that start with your id in small letters and a dash; other helpers work in the same folder.
8. Final reply: at most 12 lines (counts per severity, titles of Critical, High and Medium, what you could not check).
