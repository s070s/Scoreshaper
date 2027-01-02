# Stack evaluation

Copy the block to `.agents/project/STACK-EVALUATION.md`, fill every section and delete the hints in angle brackets. One major technology for an existing project: sections 1, 4 to 8 and 10; section 9 holds the steps to bring it in, sections 2 and 3 only what changes. Every statement about a product is marked fact (with link and date) or estimate (with its basis).

```markdown
# Stack evaluation: <project>

As of <YYYY-MM-DD>. Status: <proposed | agreed>.

## 1. Requirements
| ID | Requirement or limit | Effect on the stack |
|---|---|---|
| <NFR-004> | <only free open source> | <removes paid, closed and source-available options> |

## 2. Recommended stack
| Area | Choice and version | Licence (link) | Supported until (link) | Reason in one line |
|---|---|---|---|---|

Left out on purpose: <for example a cache, a broker, a second server; and the number that would change that>

## 3. Architecture
<Two or three sentences and the link to DESIGN.md.>

## 4. Comparison
One table per major decision.

### <decision, for example "Web framework">
| | <recommended> | <alternative> | <alternative> |
|---|---|---|---|
| Meets the hard limits | | | |
| Advantages | | | |
| Disadvantages | | | |
| Effort to develop | | | |
| Effort to run | | | |
| Performance for our numbers | | | |
| Upkeep over <lifespan> | | | |
| Lock-in, and the way out | | | |
| Known by the team | | | |

Recommended: <option>, because <requirement ID or number>.

## 5. Compatibility
| Part and version | Works with | Source |
|---|---|---|

## 6. Cost and complexity
| Item | Per month now | Per month at the expected peak | Hours to run | Fact or estimate |
|---|---|---|---|---|

New things the team has to learn: <list>

## 7. Risks and trade-offs
| Risk | Effect | What reduces it |
|---|---|---|

## 8. Rejected
| Option | Reason (requirement, limit or number) |
|---|---|

## 9. Roadmap
<Steps in order. First a thin slice through all chosen parts that proves they work together; then the riskiest part; then the rest. Each step with the check that ends it.>

## 10. Decision records
<Links to docs/decisions/, one line each.>
```
