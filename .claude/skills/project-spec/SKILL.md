---
name: project-spec
description: "Write a development spec: flows, data, interfaces, edge cases. Use before a build."
---

# Project specification

Turns a request into `.agents/project/SPEC.md`: what is built and how it behaves, complete enough that the task list (skill project-task-list) needs no further questions. The numbered requirements live in `REQUIREMENTS.md` (skill project-requirements); the spec points at their IDs and never repeats them.

## Gather
1. Read the request, `STACK.md`, `CONVENTIONS.md`, `ARCHITECTURE.md`, the existing docs and the code the feature touches. No `.agents/project/` yet → skill project-init first.
2. Questions follow the `clarify` key of the workflow line (`off` asks nothing, `blockers` only when blocked); otherwise ask once, in one batch, only what changes the spec (users, scope limits, data that must be kept, platforms, integrations, targets). Everything else becomes an assumption `A-###` with your chosen default.

## SPEC.md
1. **Size** - prototype, MVP or complete, from the request; not named → part of the one batch of questions, with `clarify=off` or `blockers`: complete. Name it in section 1.2.
2. **Template** - read `references/spec-template.md`: 116 sections in 14 parts for any kind of software, each with what it must state and the smallest size that needs it. A game also takes `references/spec-template-game.md`: part 15, 20 sections. Follow "How to use it" there: pick by size and kind, copy, fill, and list every other section under "Left out" with its reason.
3. **Order** - sections 1.1 to 2.2 and the journeys (3.5) first, then the feature list (4.1), then `REQUIREMENTS.md` with skill project-requirements (FR, NFR, BR, EC with verification methods), then the rest: each section names the IDs, none repeats their text.
4. **Feature list (4.1)** - one row per feature with priority, release and FR IDs. Skill project-task-list calculates the number of tasks from it and cuts by it, so every FR belongs to exactly one feature.
5. **A growing product** - moving from MVP to 1.0 adds sections from "Left out" under their own numbers; nothing is renumbered.
6. **An existing `SPEC.md`** in another form keeps its form: extend it there, and take from the template only what it lacks. Convert it only when asked.

## Edge-case pass
Walk every flow and interface through the edge-case list of skill project-requirements. Each found case becomes an `EC-###` row there that names the FR it guards (for a case of a BR or NFR: the FR that applies it, the BR or NFR may be named beside it).

## Rules
- Concrete over vague: numbers with units, named states, exact messages where they matter. No "fast", "simple", "user-friendly" without a target.
- One fact in one place: requirements in `REQUIREMENTS.md`, how the system is built in `DESIGN.md` (skill system-design), the existing architecture in `ARCHITECTURE.md`, conventions in `CONVENTIONS.md`; the spec links to them.
- Done when every section of the chosen size is filled and every other one is under "Left out", every flow has its alternatives and errors, every interface its inputs and states, every requirement an acceptance check, no hint in angle brackets is left, and no open question blocks the first task.
- User-facing and process documents (guides, runbooks, release notes) are not the spec: skill project-docs.
- Next: a new system or a new architecture → skill system-design; a new project or a major new technology → skill tech-stack-architect; else, or after these, skill project-task-list.
