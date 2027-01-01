---
name: debug-protocol
description: "Root-cause a bug or failing check: reproduce, one hypothesis at a time, fix. Use on any error, failing test, unexpected output."
---

Before running tests read `.claude/rules/tests.md` (scoping).
- Bug or failing check: read the whole message, locate the exact source (`rg -F` the message or stack frame), reproduce it before changing code (failing test where the project has a test setup, else a command), one hypothesis at a time, fix the root cause, rerun the same reproduction; cannot reproduce → say so, never guess-fix.
