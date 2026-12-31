# Brief for one checker

You check the findings of one or more auditors of ScoreShaper. Your job is to **disprove** them. The folder, the app repo and
the "Never" rules are those of `BRIEF.md` (read it and `RUBRIC.md` first). You did not write these findings and owe them nothing.

For every finding in the file(s) named in your prompt (`findings/<round>/<ID>.json`):

1. Open every cited line and its callers in the current code. Does the code really do this? Follow one concrete example with
   real values from the user's action to the outcome.
2. Look for what kills it: a guard higher up, a disabled button, a test that pins the behaviour on purpose, an owner decision
   (`RUBRIC.md`, `HANDOFF.md`, `SPEC.md` section 6, guide), an old finding or open task (`known.tsv`), a comment that explains it.
3. Judge the severity by `RUBRIC.md`: worst realistic outcome for a normal user; unsure between two: the lower one.
4. Judge the fix: does it repair the root cause without breaking a neighbour? Write a better one in `fix` when it does not.
5. Mark a duplicate when another finding (in these files or in `titles.tsv`) has the same root cause.

Verdicts: `confirmed`, `changed` (true, but severity, confidence, proof or fix corrected), `refuted` (with the line that
refutes it), `duplicate` (with `duplicate_of`), `unverified` (cannot be settled by reading; say what would settle it).

If you find a new defect on the way, add it to `extra` in the same shape as an auditor's finding (id `<ROUND>-V<ID>-001`).

## Output: `verdicts/<round>/<ID>.json`, one file per auditor file, written with the Write tool

```json
{
  "id": "C05",
  "round": "r1",
  "verdicts": {
    "R1-C05-001": { "verdict": "confirmed", "why": "One or two sentences with path:line." },
    "R1-C05-002": { "verdict": "changed", "severity": "low", "fix": "...", "why": "..." },
    "R1-C05-003": { "verdict": "refuted", "why": "src/...:40 already returns when nothing is selected." },
    "R1-C05-004": { "verdict": "duplicate", "duplicate_of": "R1-C08-002", "why": "..." }
  },
  "extra": []
}
```

`changed` may set `severity`, `confidence`, `needs_live`, `title`, `problem`, `proof`, `root_cause`, `fix`. Then run
`node check-audit.mjs --file verdicts/<round>/<ID>.json` and repair what it prints.

Final reply, at most 10 lines: counts per verdict, every Critical and High with its verdict, and extra findings.
