---
name: tech-guides
description: "Rules per tech (databases, data science, .NET, Python, web, low level, shell, games). Use before writing or reviewing code."
---

Read only the guides for the techs the task touches. In a tech guide read Correctness, Errors and causes, Bad practices
and Edge cases, plus Performance for speed work and Security for input, auth, network or data handling; a guide's
"Related" links are optional: open a cross-cutting guide only for the topic the task touches (security for input or
auth, concurrency for shared state, and so on). The build, compiler and analyzer settings of an existing project are
never changed because a guide names them. Each rule is objective
(a spec, official documentation or a measurable effect, with its source); taste, trade-off choices and hardware limits
are left to the task. A rule that conflicts with the project's own conventions or pinned versions: the project wins,
say so in the report. Severity in the error tables: Critical = data loss, security breach or crash; High = wrong
results or outage; Medium = degraded performance, UX or maintainability; Low = cosmetic or noise.

## Cross-cutting
| Guide | Covers |
|---|---|
| [performance](cross-cutting/performance.md) | measuring, algorithmic cost, I/O, caching, memory |
| [concurrency](cross-cutting/concurrency.md) | races, deadlocks, async, cancellation, idempotency |
| [reliability and observability](cross-cutting/reliability-observability.md) | error handling, retries, timeouts, logging, time and time zones |
| [testing](cross-cutting/testing.md) | deterministic tests, isolation, flakiness, coverage of edge cases |
| [security](cross-cutting/security.md) | input handling, injection, secrets, authn/authz, dependencies |
| [architecture and APIs](cross-cutting/architecture-api.md) | contracts, versioning, HTTP semantics, data formats, encoding |
| [UX, UI and accessibility](cross-cutting/ux-ui-accessibility.md) | WCAG 2.2, forms, feedback, localization, responsive layout |

## Software development
| Guide | Covers |
|---|---|
| [C# and .NET](software/csharp-dotnet.md) | nullability, async, disposal, collections, globalization |
| [Git](software/git.md) | history safety, line endings, large files, hooks |

## Command line
| Guide | Covers |
|---|---|
| [Bash](command-line/bash.md) | quoting, error handling, pipelines, Git Bash on Windows |

