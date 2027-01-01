# Performance topics

Read the rows that match the hotspot you measured, not the whole file. Each row says how to see the problem, what usually helps, and where the detailed rules are ("guide" = skill tech-guides). A remedy from this file is a hypothesis: it goes through the change loop of the skill like any other.

## 1. Finding the bottleneck
| Topic | How to see it | What usually helps | Rules |
|---|---|---|---|
| CPU | one core or all cores full during the slow step; the profile shows where | a better algorithm, work done once instead of in the loop | guide performance |
| Memory | the heap grows over repeated equal work, or collections take much of the time | release references, stream instead of loading all, a bound on every cache | skill, step 5; section 2 below |
| Disk and file I/O | low CPU, the profile waits in read or write calls | fewer and larger reads, buffering, no flush per line | guide performance |
| Network | low CPU, many or slow outside calls in the trace | fewer round trips, calls side by side, reused connections, smaller answers | guides performance, concurrency |
| Database | the time is in the database call, not in the code around it | section 3 below | guides of the database |
| Inefficient algorithm, repeated work | measure at 1, 2 and 4 times the data: time grows faster than the data | a map instead of a nested search, sort once, stop early | guide performance |
| Something became slower | a benchmark or load run against the older version | `references/load-and-regression.md`, "Find the commit" | that file |

## 2. Runtime and framework
The .NET names are examples; every runtime with a garbage collector has the same questions.

| Topic | How to see it | What usually helps | Rules |
|---|---|---|---|
| Garbage collection | `dotnet-counters monitor -p <pid>`: pause time and gen 2 collections rise with the load | allocate less first. Objects of 85,000 bytes and more are freed only by a full collection. Server or workstation mode is a trade of memory for throughput: measure both | [large object heap][loh], [collector modes][gc-modes] |
| Allocations | allocation profile, or the memory columns of the benchmark | no temporary lists or strings in the hot loop, streams or spans for large data, a start size for a list of known length | guides C# and .NET, Unity |
| Concurrency | CPU is low, threads wait for the same lock | a shorter lock, separate data per worker, I/O without blocking | guide concurrency |
| Thread pool | thread count rises slowly while the CPU stays far below full | remove blocking waits on asynchronous work; a higher minimum only hides it | [starvation][starvation], guide concurrency |
| Collections | the profile shows search or copy calls inside a loop | the type that fits the access: map for lookup, set for "is it there", array for walking through; a frozen map when it is built once and read often | [frozen collections][frozen] |
| Object pooling | many short-lived objects that are costly to create | pool only those; for cheap objects a pool is usually slower. Reset on return, never use after return | [object pool][object-pool] |
| Dependency injection overhead | the profile shows constructors or the container itself in the hot path | keep I/O and heavy work out of constructors; resolve once outside the loop; check the lifetimes before making anything a singleton | guide ASP.NET Core; skill maintainable-code, `references/principles.md` |

## 3. Database
| Topic | How to see it | What usually helps | Rules |
|---|---|---|---|
| Slow query | the database's own list of slow statements, or the logged duration | fewer rows and columns, a condition the index can use | guide SQL |
| Query plan and cost | the actual plan on production-sized data: scans, sorts, estimated against actual rows | current statistics, an index, a rewritten query | guides SQL, PostgreSQL, SQL Server, SQLite |
| N+1 queries | log the statements of one request: the same one repeats per row | load the related rows in one query or project what is needed; a test that counts the queries | guides EF Core, performance |
| Indexes | the plan shows a scan on a selective condition; the database's usage view shows indexes nobody reads | add the one the query needs, remove unused ones: each slows every write. Creating one on a live database is asked first | guides SQL, PostgreSQL |
| Entity Framework Core | the logged SQL and its count | no tracking for reads, projection, the right way to load related data. Pooled contexts and compiled queries only when the profile shows EF Core's own cost | guide EF Core; [advanced topics][ef-advanced] |
| Connection pool | errors about no free connection, or waiting before the query starts | close connections on every path, one identical connection string, short transactions. Raise the limit last: it multiplies by the number of instances | [connection pool][sql-pool], guide PostgreSQL |

## 4. Architecture
A change of architecture for speed is a decision of its own: a decision record (skill system-design) and the owner's yes.

| Topic | How to see it | What usually helps | Rules |
|---|---|---|---|
| Unnecessary layers | the profile shows mapping and forwarding calls with a real share of the time | remove the layer that adds nothing; never one that only looks slow | skill maintainable-code |
| Service boundaries | one user action causes a chain of calls between services | one call for what is needed together, or move the boundary so that they live together | skill system-design |
| Caching | the same costly read repeats, and old data is acceptable for a stated time | section "Load and distance" of system-design's `references/decisions.md`: key, lifetime, what clears it | guide performance |
| Background work | the user waits for something they do not need now | answer first and do it in a job that may run twice without harm | skill system-design; guide concurrency |
| Throughput and scaling | the load run: where the rate stops rising while the response time grows | fix the part that is full first; more instances only help when the program holds no state | `references/load-and-regression.md` |

## 5. Proof and safety
| Topic | Where |
|---|---|
| Benchmark tools, profilers | the plan script (step 1); skills measure and lighthouse |
| Baseline, before and after | steps 4 and 6, `scripts/compare.mjs` |
| Load and stress tests, regression tests | `references/load-and-regression.md` |
| No change without evidence, no premature optimisation, no gain means undo | steps 4 to 7 |
| Correctness before speed, tests after every change | steps 3 and 6 |
| Simple and maintainable code stays | step 6; skill maintainable-code |
| Rank by impact, expected gain, highest first | steps 5 and 6 |
| Improvements, trade-offs, what remains | step 9 |

[loh]: https://learn.microsoft.com/dotnet/standard/garbage-collection/large-object-heap
[gc-modes]: https://learn.microsoft.com/dotnet/standard/garbage-collection/workstation-server-gc
[starvation]: https://learn.microsoft.com/dotnet/core/diagnostics/debug-threadpool-starvation
[frozen]: https://learn.microsoft.com/dotnet/api/system.collections.frozen
[object-pool]: https://learn.microsoft.com/aspnet/core/performance/objectpool
[ef-advanced]: https://learn.microsoft.com/ef/core/performance/advanced-performance-topics
[sql-pool]: https://learn.microsoft.com/sql/connect/ado-net/sql-server-connection-pooling
