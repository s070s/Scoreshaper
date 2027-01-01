# Principles: when, when not, and the check

Read only the rows your change touches. A row never overrides the project's own conventions: a wrong pattern in the project is reported, not silently replaced. "Need" means something you can name: a requirement, a second real use, a measured problem.

## SOLID
| Principle | Use when | Not when | Check |
|---|---|---|---|
| Single responsibility | two kinds of change (a price rule, a file format) keep hitting the same unit | the parts always change together; splitting only spreads one idea over files | say who asks for a change to this unit: more than one answer → split |
| Open/closed | new variants keep arriving and each one edits the same `switch` | there are two or three stable variants; a plain `if` or `switch` reads better | add an imaginary variant: count the files it edits |
| Liskov substitution | a subtype or a second implementation stands in for the first | there is no subtype | run the same tests against every implementation; look for "not implemented" errors and type checks on the subtype |
| Interface segregation | callers are forced to depend on members they never use | all callers use the whole interface | per caller, list the members it uses |
| Dependency inversion | a decision must be testable or reusable without a database, network, clock or file | the dependency is stable, fast and has no side effect (a string or date helper) | the test of the decision runs without the outside system |

## Structure
| Principle | Use when | Not when | Check |
|---|---|---|---|
| DRY | the same business rule is written twice, so one change must hit both places | the texts look alike but change for different reasons | change the rule in one place on paper: does another place become wrong? |
| KISS | always, to decide between two designs that both meet the need | it would drop a stated requirement, an error path or input validation | remove one layer, option or type: if every requirement still holds, leave it out |
| Separation of concerns | business rules sit inside UI, SQL, HTTP or file code | the whole program is one step that reads, converts and writes | search the business code for UI, database, HTTP and file imports |
| Clean Architecture (dependencies point inwards) | the business rules are large, live long, and have more than one way in or out | a script, a CRUD form, a prototype, one input and one output | the core module builds and its tests run with no reference to a framework, UI or database package |
| Dependency injection | an object needs something with side effects or settings: pass it in through the constructor or a parameter | the value never varies: call it directly. A handful of objects needs no container: build them in the entry point | search for hidden dependencies: `new` of a service, static state or a service locator inside the logic |
| Lifetimes (with a container) | one per application only for objects that hold no per-request state and are safe to share between threads; one per request for a unit of work | the object is cheap and has no state: create it when needed | no longer-lived object holds a shorter-lived one; turn on the container's own validation (skill tech-guides, ASP.NET Core) |
| Maintainability | always: a reader finds the rule by its name and can test it alone | never given up for cleverness; for measured speed only as skill performance-engineering allows | a person new to the file can say what it does from the names; the rule has a test |

## Domain and patterns
| Principle | Use when | Not when | Check |
|---|---|---|---|
| Domain-driven design, light (shared words, value objects) | experts use words with an exact meaning, and rules span several fields | the data is only stored and shown | the code uses the words of the experts; an invalid value cannot be built |
| Domain-driven design, full (aggregates, bounded contexts, domain events) | many rules must hold together, or the same word means different things to different teams | one small team, few rules, mostly CRUD | each aggregate names the rule it protects in one transaction; without such a rule it is only a class |
| CQRS (separate read and write models) | reads and writes need different shapes or carry different load, shown by a number or a requirement | one model serves both, as in most applications | name the query the write model cannot serve well |
| Design pattern | the problem the pattern solves is in the code now | the reason is "later" or "cleaner" | write the problem in one sentence without the pattern's name; then compare with a function, a parameter or a table |

## Technical debt
| Kind | Report when | Leave alone when | Check |
|---|---|---|---|
| Unnecessary complexity | it made this change slower or riskier | it is old, stable and nobody touches it | `git log --oneline -- <file>`: how often does it change? |
| Architecture violation | a dependency points the wrong way, or a module reaches into another's internals | the project decided it and wrote down why | the import list, and `ARCHITECTURE.md` |
| Maintainability risk | no test, one person's knowledge, an unsupported dependency | the part will be removed soon, with a date | run the tests that cover the file: which one would fail for a wrong change? |

Fix debt inside the task only where the task touches it; the rest goes into the report's last list.
