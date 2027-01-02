# Decision guides

One row per decision. Take the default. Move to the last column only when a fact in the third column is true for this system, and name the requirement or number that shows it. Two reasons never count: "we may need it later" and "large companies do it".

## Structure
| Decision | Simple default | Facts that speak against it | Then |
|---|---|---|---|
| Microservices or modular monolith | Modular monolith: one program, one deployment, modules that talk through small interfaces and own their tables | several teams wait for each other's releases; one part needs a very different load, runtime or security zone, with a number | Cut out that one part along its module line. It owns its data. The rest stays |
| Clean Architecture | Business rules in plain functions or modules; UI, files and database call them | the rules are large and long-lived, or have several ways in and out (web, jobs, import) | A core module with no reference to framework, UI or database; the outer parts depend on it |
| Domain-driven design | The words of the business as names in the code; plain data types | many rules must hold together; one word means different things to different groups | One model per area of the business (bounded context), with a translation where they meet |
| SOLID and design patterns | None planned in the design | a named variation or outside dependency exists today | Name the variation point in the design; the code follows skill maintainable-code |

## Data
| Decision | Simple default | Facts that speak against it | Then |
|---|---|---|---|
| Kind of store | One relational database; a single-file one when one program on one machine writes | access is only by key at a load the database was measured not to carry; the content is files or media; full-text search needs ranking the database lacks | Add the one store that need asks for; the relational one stays the source of truth |
| Database design | Normal form: each fact in one place, with keys and constraints in the database | a measured read is too slow after its query and index were fixed | A copy made for that read, with the rule that refreshes it |
| Database optimisation | Indexes for the known queries, paging, no query inside a loop | the plan of a real query on real data sizes shows a scan or sort that breaks the time budget | Fix in this order: query, index, copy for reading, read replica, partition. Rules: skill tech-guides, databases |
| Several writers of one record | Version check on save, the second writer gets a conflict | conflicts are frequent and costly, shown by a count | A lock, or one queue per record |

## Load and distance
| Decision | Simple default | Facts that speak against it | Then |
|---|---|---|---|
| Caching | None beyond HTTP cache headers for static files | a measured read is too slow or too frequent, and old data is acceptable for a stated time | A cache in the process first; a shared cache only with several instances that must agree. Write down key, lifetime and what clears it |
| Background work and queues | Do it in the request | it takes longer than the user may wait, must survive a restart, or arrives in bursts above the capacity | A jobs table in the existing database and one worker; a message broker when the measured rate or several consumers need it |
| Event-driven architecture | Direct calls between modules | several independent consumers must react to one fact, and the sender must not know them | Events for those facts only. Each has an owner, a schema with a version, and consumers that accept the same event twice |
| Distributed systems | One database transaction | the data must live in two systems that cannot share one | Store the change and the outgoing message in one transaction (outbox), retry with a key that makes repeats harmless, and undo by a counter-step (saga). State which data may be old, and for how long |
| Scalability | One instance on a larger machine | the peak of the capacity estimate is above the measured limit of one instance, or updates may not interrupt service | Several instances behind a load balancer; session and files move out of the process first |

## Safety
| Decision | Simple default | Facts that speak against it | Then |
|---|---|---|---|
| Reliability and fault tolerance | One instance that restarts by itself, a health check, a daily backup with a tested restore | the allowed downtime or data loss is smaller than a restart or a day | A second instance; continuous backup or a replica. Write both limits as numbers and test the failover |
| Outside service fails | Time limit, a clear message, the user tries again | the flow must finish without the user | Queue the call and repeat it; stop calling after repeated failures (circuit breaker) and show the reduced state |
| Sign-in and permissions | The framework's own sign-in, roles checked on the server for each action | the organisation has an identity provider; permissions differ per record or customer | Connect that provider by its standard protocol; check the owner of the record in every query |
| Security architecture | Encrypted transport, secrets outside the code, least rights for each account, input checked at the boundary, security events logged | personal, payment or health data; several customers in one system; code or files from users | Threat list per boundary, separate storage or keys per customer, isolation for foreign code. Name the law or standard as a requirement |
| Observability | Structured logs with a request ID, an error report, one health page | a flow crosses several programs, or the downtime limit needs an alarm | Traces across the programs, and an alarm on what the user feels: errors and response time |

Before you leave a default, write down its price: who operates the new part at night, what it costs per month, and which new failure it brings.
