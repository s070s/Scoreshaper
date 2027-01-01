# New code
1. Easy to maintain, extend and evolve: name the module that owns the feature and fit the existing architecture; a likely next change should touch one place. Public interfaces stay as small as the callers need, and their behaviour is tested.
2. Little technical debt and complexity: the smallest design that meets the stated need; reuse what the repo, the standard library or an installed dependency already does before adding code or a dependency (ask-first).
3. Simplicity, modularity, separation of concerns: input and output (UI, files, network, database) apart from the decisions, so the logic is testable without them; one responsibility per module; dependencies point one way.
4. Scalability, performance, resources: note the stated load and data growth, then choose data structures and algorithms for it; no unbounded memory, query or retry; close what you open. A speed problem or target → skill performance-engineering.
5. No short-term fix with a long-term cost: fix the root cause, not the symptom (no copied block, hard-coded special case or swallowed error). A workaround that cannot be avoided gets a comment with its reason and when to remove it, and a line in the report.

Long term is not speculative: an abstraction still needs a second real use, and a scalability or performance step needs a stated or measured need.
