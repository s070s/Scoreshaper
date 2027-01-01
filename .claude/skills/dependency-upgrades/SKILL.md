---
name: dependency-upgrades
description: "Update, upgrade or bump outdated packages in small steps, build and tests after each."
---

Every build, test and tool run below is a heavy job: `node "$HOME/.claude/scripts/heavy.mjs" -- <cmd>`. Output goes to
`<temp>/dependency-upgrades/`, never into the repo.

1. Plan: `node "${CLAUDE_SKILL_DIR}/../performance-engineering/scripts/plan.mjs" <project folder> --roles outdated,security,tests`.
   The plan ends with what its "install now", "only after the user agrees" and "by hand" lines mean (skill fresh-pc-setup, `-DryRun` first).
   Upgrading packages is an install: ask first.
   A security tool it calls "missing" is optional: install it only after a yes.
2. Baseline: tests (and the build) must pass before the first upgrade. Run the outdated and security commands and write the list
   (package, current, wanted, latest, known holes with their severity) to `<temp>/dependency-upgrades/outdated.md`. A stack with `outdated n/a` was not
   checked: use its package manager's own list if it has one, else say so in the report; the same for holes no security
   command checked. A vulnerable indirect package is on the list too.
3. Order: security fixes first, then patch and minor versions, then majors. One package, or one tightly coupled group
   (a framework and its plugins), per change.
4. Major version: one major at a time, unless the migration notes support a direct jump; read its changelog and migration notes first; plan the code changes they require.
5. Upgrade with the package manager the lockfile names (`package-lock.json` → npm, `pnpm-lock.yaml` → pnpm,
   `yarn.lock` → yarn, `uv.lock` → uv, `Cargo.lock` → cargo, NuGet through `dotnet`). The manager regenerates the lockfile; never edit it by hand and never
   create a second one.
6. Build and run the tests (read the tech guides the plan prints before changing code). Green → commit that upgrade
   alone. Red → fix the code for the new version or revert the upgrade; never leave one half-done.
7. Rerun the outdated command. Report: upgraded (old to new), skipped or reverted with the reason, what remains
   outdated.

Rules: no unrelated changes in an upgrade commit; a deprecated or abandoned package is reported, not silently replaced.
Replacing a major technology by another one → skill tech-stack-architect.
