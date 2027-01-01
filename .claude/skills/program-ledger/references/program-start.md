# Program start

## Reconciliation map
Before the first batch, map **every** open unit of work (board/plan tasks, follow-ups, the previous program's remainder, audit seeds, prose-only "known gap/TODO/deferred" notes) to exactly one of: a package/phase, merged into another ID, dropped (D-row), owner-only (with reason). "Nothing missing" is the acceptance test. Prose-only work has no ID, so every count skips it: grep prose for `known gap|still open|not done|deferred|TODO`.

## Setup message
Your setup message to the user states the operating rules in plain words: ledger entries newest first, each ending in a RESUME line; resume = read the RESUME line, verify with git, take a usage reading, then continue; hand-off = a self-contained block printed in chat.

## Traceability
Per package keep a **traceability checklist**: every requirement line of its spec -> item(s) + test(s); the package is done only when every line is ticked with evidence (SHA, test name, result).

Finish with the set-up check in `SKILL.md`, "Files".
