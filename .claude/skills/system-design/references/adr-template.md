# Decision record (ADR)

One file per decision, `docs/decisions/0001-<short-title>.md`, numbered in order. A project that already keeps its records elsewhere keeps its place and form. Used by skills system-design and tech-stack-architect; both write into the same folder.

A record is never rewritten after it was accepted. A new decision gets a new record, and the old one gets the status "replaced by 0007".

```markdown
# 0001: <the decision in one sentence>

- Status: proposed | accepted | replaced by <number>
- Date: <YYYY-MM-DD>
- Decided by: <role>
- Requirements: <FR-, NFR-, BR- or A- IDs>

## Situation
<The facts and numbers that force a decision, each with its source. Two to five sentences.>

## Decision
<What we do. Active voice, one paragraph.>

## Options
| Option | For | Against | Why not |
|---|---|---|---|
| <chosen> | | | chosen |
| <simple default> | | | |
| <other> | | | |

## Consequences
- Easier: <...>
- Harder: <..., and who carries it>
- Undo: <how, and what it costs>

## Look again when
<The number or event that makes this decision wrong, for example "peak above 300 requests per second">
```

Rules
- The simple default is always one of the options, so the reader sees why it was not enough.
- Facts carry a source; estimates carry the word "estimate" (skill source-verified-research).
- One page at most. No decision record for a choice that is cheap to change later.
