---
name: find-and-search
description: "Find files (fd, eza), search code (rg, ast-grep). Use at the start of a code task and before any file or content search in a shell."
---

The SessionStart hook already printed git status, git log and the task list: skip that shell call. Every search stays inside the project folder (the pre-bash hook blocks drive roots and home).
1. Orient (the global Workflow step 1 says what to read): unknown repo: `tokei -s lines` + `eza -T -L 2 --git-ignore -D` before reading any file. A map of the whole project for a person: skill orient.
  - Find files: `fd` (never `Get-ChildItem -Recurse`, `find`, `dir /s`): `fd -t f -e ts '<regex>' src`, `-E '<glob>'` exclude, `--max-results N`, `--changed-within 1d`; skips hidden/ignored → retry `-u` before concluding absent; bulk work over the results: a short script (the guards ask about or refuse `fd -x`/`-X`). List/tree: `eza -la --git`, `eza -T -L <depth> --git-ignore [-D]` (never `tree`, `ls -R`).
  - Search content: Grep/Glob tools first (ripgrep); in a shell `rg` (never Select-String, findstr, grep -r): `-F` literals, `-t <type>`, `-g '<glob>'`, `-l`/`-c`, `-m N` per file, `-M 200` (cuts minified lines), `-C 2` only when needed, `--json | jq` for machine use; skips gitignored/hidden → retry `-uu`.
  - Navigate code: Grep/Glob tools (ripgrep) and `rg -F` for references and impact, `ast-grep` for structure (symbol patterns, not whole files); read only the line ranges of what you edit (the file-read tool's range options, or `rg -n`); a file over ~500 lines, a log or a data file → `rg`/`jq`/`head`, never whole. Durable project facts (build/test commands, conventions) → the project CLAUDE.md; measured times and gotchas → Claude's project memory; read both before re-deriving.
  - Human-only, never invoke: `fzf` (except `… | fzf -f '<query>'` as non-interactive filter), `bat` (except `bat -A -pp <file>` to show line endings/invisible chars), `delta` (git skips the pager for non-TTY output anyway).
