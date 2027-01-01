# Briefs, registry and fix items

## Auditor brief (fill the brackets)

```
You are a READ-ONLY auditor for <project>, areas: <ids and names from areas.md>. Scope: <files, folders or the changed files>;
read beyond it only what you need to judge it (callers, tests, config).
Baseline evidence (already measured, do not re-derive): <test, lint, type-check, scanner and live-check results>.
Seed hypotheses (verify each: confirmed / narrowed / stale / wrong, with evidence): <list or none>.
Find defects in your areas. Use the area's tools first (areas.md "Checked by"); judge what they cannot.
Common kinds across areas: correctness; crashes, hangs, softlocks; data loss or corruption; flow blockers; exploits and
abuse (repeatable rewards, actions that publish, bill or mail repeatedly); wired on one end (producers nobody consumes,
keys written never read, unreachable code or content); lifetime and leaks; timing and determinism; performance;
UI/UX; accessibility; localization; data integrity; build and release; test health (false-green, flaky, missing tests
for risky code); security; docs vs code drift; licensing.
Areas whose evidence is "running app": check them live if you can, else mark each "not checked live: <why>".
Areas whose evidence is "owner data": use only the supplied files <list or none>; else report "needs input: <what>".
Verify every finding against the CURRENT code. Evidence is a code quote under 15 words, command output or an
observed step; for a secret or personal data it is path:line and its kind (API key, password, e-mail list), never the value.
The fix for a secret always includes rotating it. Return ONLY this object, compact, no file dumps:
{findings: [{id, title, area, severity, reason, location: ["path:line" or "screen/flow"], evidence, root_cause, fix, fix_skill, verified_live: true|false}],
 seeds: [{seed, result: confirmed|narrowed|stale|wrong, evidence}], not_checked: [{area, why: "not checked live: ..." or "needs input: ..."}]}
Every seed gets an entry; a confirmed or narrowed one is a finding too.
Search ignored folders with `rg -uu` when the scope includes them (the Grep tool and plain `rg` skip them).
```

## Verifier brief

```
You are an ADVERSARIAL VERIFIER for auditor <areas>. For each finding below, try to REFUTE it against the current code:
is it stale (already fixed: git log -S), wrong (the code does not do that), already guarded by a test, outside the scope,
or severity-inflated (references/severity.md)? Read the cited lines and their callers. Verdict per finding:
confirmed | severity_changed (new severity + why) | refuted (evidence) | unverified (could not check: why).
Read-only. Compact output only. For a secret or personal data give path:line and its kind, never the value.
Findings: <json>
```

## Registry row

`| AUD-nnn | high | 1.3 Security | Order form trusts client price [2 merged] | src/api/order.ts:88 "total = req.body.total" | trusts the client total | compute server-side | security-audit | now | F07 |`

Columns: id, severity, area, title [merged count], location + evidence, root cause, fix, fixing skill, route, fix item. Route: `now`, or `<later owner>` with a "must also" line under "Routed to later owners": `- AUD-056 (high) -> <owner item> -> must also: <exact extra requirement>`.

## Fix item block

```
#### F07 <title>
Severity high, size M, agent <type>. Covers AUD-031, AUD-077.
Defects: <id: title, path:line>.
Fix at the root: <approach>.
Red test (real producer -> real consumer): <test>.
Files: <list> (hot: <file>).
Conflicts/waits: after F03 merges (both edit <file>).
Acceptance: <lines>.
```

`batch_plan.py` reads the same items as a JSON list with these field names (`sev` is `C`, `H`, `M` or `L`; `waits` = ids that must merge first; `last` = true for an item that touches everything; `waits` and `last` may be left out):

```json
[{"id": "F03", "sev": "C", "files": ["src/api/order.ts"]},
 {"id": "F07", "sev": "H", "files": ["src/api/order.ts", "src/api/cart.ts"], "waits": ["F03"], "last": false}]
```

## Tallies to keep (registry summary)

raw findings -> confirmed / severity changed / refuted / unverified -> rows after dedupe (by severity) -> shown / filtered out by the severity filter -> routed now / later -> fix items -> batches. Areas not checked live and areas that need input, each with the reason. Seeds not filed, with reasons.
