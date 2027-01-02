# DESIGN.md

Write the file to `.agents/project/DESIGN.md`. Copy one form, fill each section, and delete the hints in angle brackets.

## Short form

```markdown
# Design: <system>

Goal and scope: see SPEC.md. Status: <draft | agreed, date>

1. **Shape** - <one program, its modules and what each owns>
2. **Numbers** - <peak load, data after one year, allowed downtime; each with its ID>
3. **Data** - <the tables or files, their keys, the backup>
4. **Interfaces** - <the calls, commands or files that others use>
5. **Failure and security** - <what the user sees when a part is down; who may do what>
6. **Decisions** - <each choice with its reason; "default" where nothing spoke against it>
7. **Left out on purpose** - <for example no queue, no cache, no second server, and the number that would change that>

<the system diagram>
```

## Full form

```markdown
# Design: <system>

Status: <draft | agreed, date>. What it does: SPEC.md. Requirements: REQUIREMENTS.md.

## 1. Drivers
<The five to ten requirements and numbers that shape the design, with IDs. Assumptions as A-###.>

## 2. Overview
<System diagram and parts diagram. One line per part: what it owns, what it needs.>

## 3. Capacity
<The lines of capacity.mjs, the source of each input, the limit of one instance.>

## 4. Data
<Data diagram; owner module per table; transactions; growth, retention, deletion; backup and restore.>

## 5. Interfaces
<API: resources, methods, errors, paging, versions, permissions. Events and files with their format.>

## 6. Flows across boundaries
<One sequence diagram per flow, with the failure path.>

## 7. Caching, queues and distribution
<What is used and why, or "not needed" with the number that shows it.>

## 8. Reliability
<Per outside system and store: failure, what the user sees, recovery, allowed downtime and data loss.>

## 9. Security
<Trust boundaries, sign-in, permissions, secrets, personal data, logging.>

## 10. Performance
<Time budget per important flow, split over its steps, and how it will be measured.>

## 11. Operation
<Environments, deployment and way back, logs, alarms, monthly cost.>

## 12. Decisions
<Links to docs/decisions/, one line each.>

## 13. Risks and open questions
<Risk, effect, what reduces it. Q-### with who answers.>
```

## Diagram examples
Quote a label that holds anything but letters, digits and spaces. Keep a diagram under about 15 boxes; split it otherwise.

System with its neighbours:

```mermaid
flowchart LR
  guest([Guest]) -->|"books a table"| app["Booking app"]
  staff([Staff]) -->|"manages tables"| app
  app -->|"sends confirmations"| mail["Mail service"]
  app -->|"reads and writes"| db[("Database")]
```

Parts inside one program:

```mermaid
flowchart TB
  subgraph app["Booking app (one deployment)"]
    web["Web layer"] --> booking["Booking module"]
    web --> tables["Tables module"]
    booking -->|"asks for free tables"| tables
    worker["Mail worker"] --> booking
  end
  booking --> db[("Database")]
  tables --> db
```

Data:

```mermaid
erDiagram
  RESTAURANT ||--o{ DINING_TABLE : has
  DINING_TABLE ||--o{ BOOKING : "is booked by"
  BOOKING {
    uuid id PK
    uuid table_id FK
    datetime starts_at_utc
    int guests
    string status
  }
```

A flow with its failure path:

```mermaid
sequenceDiagram
  actor Guest
  participant App as Booking app
  participant Db as Database
  participant Mail as Mail service
  Guest->>App: Book table for 4 at 19:00
  App->>Db: Save booking and mail job in one transaction
  alt table still free
    Db-->>App: Saved
    App-->>Guest: Booking confirmed
    App->>Mail: Send confirmation (worker, repeated on failure)
  else already taken
    Db-->>App: Conflict
    App-->>Guest: Offer other times
  end
```
