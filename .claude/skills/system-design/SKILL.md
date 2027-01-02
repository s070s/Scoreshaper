---
name: system-design
description: "Write DESIGN.md and ADRs: monolith or services, scaling, capacity, diagrams. Not for what it does (project-spec)."
---

# System design

Goes from the requirements to `.agents/project/DESIGN.md`: how the system is built and why, before any code. The simple default wins until a requirement or a number speaks against it, and the record names that requirement.

Not here:
- What the system does (flows, screens, rules) → skill project-spec. `DESIGN.md` links to `SPEC.md` and repeats nothing from it.
- Which language, framework, database or host → skill tech-stack-architect. This skill says what is needed ("a relational store"), that one picks the product.
- A change inside an existing system that keeps its architecture → skill maintainable-code.
- Describing the architecture a repo already has → skill project-conventions (`ARCHITECTURE.md`). Read that file first when the system exists.

## 1. Requirements
1. Read `REQUIREMENTS.md` and `SPEC.md` in `.agents/project/`. No requirements → skill project-requirements first, functional and non-functional.
2. A design needs these numbers: users, requests or jobs per day, peak against average, data size and growth, allowed response time, allowed downtime, allowed data loss, number of teams, budget.
3. A missing number that can change the design is a question, asked as the `clarify` key of the workflow line allows; until it is answered give at most a draft, marked as one. Every other one becomes an assumption `A-###` with your default.

Check: each number names its requirement ID or its `A-###`.

## 2. Short or full form
- **Short**: one team, one program to deploy, and one server with one database carries the peak of step 3. One page.
- **Full**: anything else, or payment, health or other sensitive data, or a downtime limit one server cannot keep. Names and contact data alone stay short: say who sees them and when they are deleted.

Both forms are in `references/design-template.md`. A one-file script needs neither: say so and stop.

## 3. Capacity
Run the estimate instead of calculating by hand; give only the numbers you have:

`node "$HOME/.claude/tailor-agents/skills/system-design/scripts/capacity.mjs" --requests-per-day 200000 --peak-factor 5 --response-ms 120 --response-kb 30 --writes-per-day 20000 --record-kb 2 --retention-days 365`

It prints the average and peak load, the requests in progress at the peak, the bandwidth and the stored data, each with its formula. Copy the lines into the design. They are estimates: a load test (skill performance-engineering) proves them later.

Check: compare the peak with a measured or documented figure for one server. No such figure → write "to be measured", never a guess.

## 4. Decisions
1. Read `references/decisions.md`. Go through its tables from top to bottom and take the default of each row that applies.
2. Leave the default only when a fact of the row's third column is true here. Name the requirement or number that makes it true.
3. Every step away from a default, and every choice that is hard to undo, gets a decision record from `references/adr-template.md`.

Check: each decision has a requirement ID, a number or "default" beside it. "Best practice", "scales better" and "for later" are not reasons.

## 5. Data and interfaces
What `SPEC.md` already lists is linked; write here only what it leaves open.
- Data: entities, keys, relations, the owner module of each table, what must change together in one transaction, growth, retention, deletion, backup. Rules per database: skill tech-guides, databases.
- API: resources, methods, errors, paging, versioning, who may call what. Rules: skill tech-guides, architecture and APIs.
- Check each flow of `SPEC.md` once: which call starts it, which data it reads and writes, what happens when a step fails half-way.

## 6. Diagrams
Mermaid blocks in `DESIGN.md`, from the examples in `references/design-template.md`: the system with its neighbours, the parts inside, the data, and one sequence for each flow that crosses a boundary. The short form needs the first only.

Check: every box is named in the text, every arrow says what flows, and the block renders in the project's Markdown viewer.

## 7. Failure, security, performance
- Failure: for each outside system and each store, what the user sees when it is down, how long that may last, and how the data comes back. Rules for timeouts and retries: skill tech-guides, reliability and observability.
- Security: draw where trusted and untrusted parts meet. For each such line: who is calling, what they may do, what is checked, what is logged. Rules: skill tech-guides, security. Deeper review: skill security-audit.
- Performance: give each slow-prone flow a time budget and split it over its steps. Tuning waits for a measurement (skill performance-engineering).

## 8. Write and agree
1. Write `DESIGN.md` and the records. Fill every section or write "not needed: <reason>". A `DESIGN.md` that exists is extended, and what the owner wrote stays.
2. Read it once as an opponent: what fails first at ten times the load, which part could be left out today, which decision has no requirement?
3. Show the owner the decisions that are hard to undo or cost money, with your recommendation, and wait for the yes. The `plan` and `clarify` keys of the workflow line say how. Paid services, new dependencies and installs are always asked.
4. No implementation before `DESIGN.md` is written. Next: skill tech-stack-architect when the technologies are open, else skill project-task-list.
5. When the build changes a decision, write a new record that replaces the old one and update `DESIGN.md` in the same commit.

## Gotchas
- Services for a single team: every call can now fail, and a transaction became a protocol. A module boundary gives the same order without that.
- A cache added to a slow query nobody has read the plan of: the query stays slow and the data gets old.
- A queue without a rule for the message that arrives twice, too late, or never succeeds.
- A capacity figure without its source looks like a fact a week later.
