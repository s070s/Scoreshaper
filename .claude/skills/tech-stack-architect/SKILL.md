---
name: tech-stack-architect
description: "Choose the stack, framework or database before a new project or major technology. Not for coding (tech-guides)."
---

# Tech stack architect

Picks the simplest technologies that meet the requirements, fit together and stay affordable, and records why. It runs before a new project starts and before a major technology enters an existing one: a language, framework, database, message broker, host, sign-in provider, or anything that is hard to take out again.

Not here:
- How the system is divided and how it scales → skill system-design. This skill names the products for the parts that design needs.
- Rules for writing code in a technology → skill tech-guides.
- A newer version of what is already used → skill dependency-upgrades.
- Writing down the stack a repo already has → skill project-init (`STACK.md`).

## 1. Size of the work
| Situation | Do |
|---|---|
| A script, a small tool, a site of a few fixed pages, or a project whose stack is fixed | A few lines in the answer: what is used, that it is enough, its licence and support state. Stop there |
| One major technology for an existing project | Steps 2 to 6 for that decision only, one decision record |
| A new project with an open stack | All steps and the whole document |

## 2. Requirements
Read `REQUIREMENTS.md`, `SPEC.md`, `DESIGN.md` and `STACK.md` in `.agents/project/`; none for a new project → skill project-requirements first. These facts decide a stack:
- the business goal, and what the program must do and how well (functional and non-functional);
- users and load, expected growth, response time, allowed downtime;
- security, personal data, laws and standards;
- what the team knows today, and who runs the system later;
- budget per month, existing servers and contracts, licences that are allowed;
- how long the project is meant to live.

A missing fact that can change the choice is asked, in one batch, as the `clarify` key of the workflow line allows; the others become assumptions `A-###`.

## 3. Filter, then compare
1. Hard limits first. An option that breaks one is out and is listed under "rejected" with that reason; it is never recommended with a remark. "Only free open source" removes every paid, closed or source-available option, free tiers included.
2. Go through the areas in `references/areas.md`. Skip an area the project does not need, with one word why.
3. Per area: start with what the team or the project already uses, then what the platform or framework brings along, then one more well-supported option. Two or three candidates are enough.
4. Compare each major decision in the table of `references/evaluation-template.md`. A choice that is easy to change later gets one line, no table.

How the principles decide:

| Principle | In a stack choice |
|---|---|
| KISS | The option with the fewest new parts to learn, run and update wins a tie |
| YAGNI | A feature counts only when a requirement needs it |
| SOLID, separation, high cohesion, low coupling | Each part has one job, and the business rules stay free of the product: say where the boundary runs. Details: skill maintainable-code |
| DRY | No second tool for a job a chosen one does |
| Cost | Count the hours to run it, not only the price |
| Compatibility | The chosen versions are documented to work together |
| Scale | Sized for the numbers of step 2, not for hoped-for ones |
| Maintainability, testability | The team can read, test and upgrade it for the whole lifespan |
| Security by design | Supported versions, safe defaults, sign-in from a maintained component |

**Never recommend microservices, Kubernetes, a distributed cache, event-driven architecture or any extra infrastructure unless a requirement you can name asks for it.** Write the requirement ID or number beside it. No such requirement → list it under "left out on purpose".

## 4. Verify
Use skill source-verified-research, with official pages opened in this session. For each recommended option:
- the current supported version, its support end date and the date you looked;
- which versions of the other chosen parts it supports: take the pair from the documentation of one of them;
- maturity: first stable release, date of the last one, who maintains it; deprecated or in maintenance only: look at the release notes and the repository's own notice;
- the licence, read in the project's own licence file or page, with its link. The licence of the version you pick counts: some projects changed theirs;
- the price page, when anything costs money.

Mark each statement **fact** (with source) or **estimate** (with its basis). Not found → "unverified", and never a reason for the choice.

## 5. Write
- New project: fill `references/evaluation-template.md` into `.agents/project/STACK-EVALUATION.md`. The architecture section comes from `DESIGN.md`; no design yet → skill system-design, short form at least.
- Each major decision gets a decision record: `references/adr-template.md` of skill system-design, in the same folder as the design's records.
- `STACK.md` is written by skill project-init: it lists your choices as `not pinned` at first, and the versions from the manifests once these exist.

Check: every area is decided or skipped with a reason, every major decision has its table, every licence and version has a source.

## 6. Agree
Show the owner the recommendation, what it costs per month, what is hard to undo, and the best alternative. Wait for the yes before anything is installed, ordered or signed up for: dependencies, installs, accounts and paid services are always asked. Then: skill project-init, or the plan of the change.

## Gotchas
- The newest framework is chosen because it is talked about: ask which requirement the known one fails.
- A free tier is not free: it ends, and moving away costs. For "only free" it counts as paid.
- Two good products that do not support each other's versions: check the pair before recommending either.
- "Open source" from memory: licences change between versions.
- Lock-in hides in data formats and sign-in, more than in code: say how the data gets out.
