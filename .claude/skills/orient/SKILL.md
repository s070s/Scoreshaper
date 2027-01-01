---
name: orient
description: "Only on request: orient in the project (wip, git state, task list), or map a repo: what is where, what each part does."
---

# Orient

Two jobs. Take the one the user asked for:
- **Orient**: get ready for a task in this project.
- **Map**: show a person where everything is and what each part does, in the chat or as a document.

## Orient

Do what the rules file's Workflow step 1 says, once per project per session (a later task reuses it):

1. Read `wip.md` in this project's memory folder if it exists, then only the memory files the task needs.
2. Use the git status, log, resume task and task list the session-start note already gave; run `git status -sb` again only where Git requires it.
3. Read only the files the task needs (skill find-and-search: `rg`, ast-grep), not whole folders.
4. Summarize in at most 5 lines what you found and what is unclear, then go on with Workflow step 2 (Clarify).

## Map
Read `references/map.md` and follow it: chat or document, the `map.mjs` skeleton, reading, the map file (for example `.agents/project/MAP.md`, linked from `ARCHITECTURE.md`), updating, checks.

## Not for
- How code is written here, layers and boundaries: skill project-conventions.
- Finding one file or symbol: skill find-and-search.
- A pack of the code for an agent: skill repomix.
