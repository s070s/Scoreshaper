# Rounds, stop conditions, personas

Read this when an audit runs more than once, runs by itself (`audit_rounds`), or uses personas.

## 1. Agree before round 1

Send one message with these points. Wait for the answer only when the OK for fixing or a cost question is open; everything else runs with the default you named.

| Point | Default |
|---|---|
| Number of rounds | the request's number; none → 1. An audit that starts by itself: the setting's number |
| Upper limit (only `until-clean`) | 5 rounds; the user may change it |
| Severity that counts as "not clean" (only `until-clean`) | medium and above; low and above when the request says "no issues left" |
| Other stop conditions | none (section 3) |
| May the findings be fixed? | no answer or no → the rounds only search |
| Personas | none, unless the request names them (section 4) |

- The OK for fixing is asked once, before round 1, and holds for all rounds. The setting `audit_rounds` is no OK.
- Say what it costs: rounds × agents per round. SKILL.md section 3 says when that needs a yes of its own.
- Nobody can answer (`clarify=off`, an unattended run): take the defaults, so nothing is fixed, and say so in the report.

## 2. One round

1. **Fresh auditors.** New agents, or a new session, that have seen neither the registry nor an earlier round. From round 2 on give the areas in another order, and one auditor the lens "what did the fixes break".
2. **Verify** every finding (verifier brief). Not reproduced or not confirmed → it does not count.
3. **One registry.** Merge by root cause. Same cause as a known row → no new row, only a note "seen again in round n". A fixed fault that is back → open the row again and count it as new.
4. **Fix**, only with the OK: SKILL.md section 5.
5. **Check again.** Repeat the steps that showed each fixed fault, and run the related tests. Still there → the row stays open.
6. **Write the round** into the state file and run
   `node "$HOME/.claude/tailor-agents/skills/audit/scripts/rounds.mjs" "<state file>"`.
   Last line `next: ...` → start that round. `stop: ...` → end, and copy the reason into the report.

A round is **full** when every chosen area and persona was covered and every auditor and verifier gave a result. A dead agent is run again. If that fails, set `"full": false` with the reason. Such a round never counts as clean.

### State file
It lies beside the registry, as `audit-<date>-rounds.json`:

```json
{
  "rounds": "until-clean",
  "limit": 5,
  "severity": "medium",
  "fixing": true,
  "stop": { "quiet_rounds": 2, "until": "2030-01-31T18:00" },
  "done": [
    { "full": true, "tested": "areas 1 and 3, 2 personas", "found": 9, "confirmed": 4,
      "new": { "high": 1, "medium": 1, "low": 2 }, "fixed": 3, "open": { "low": 1 } }
  ]
}
```

- `rounds`: a number, or `until-clean` with `limit` and `severity`.
- `found`: raw findings of the round. `confirmed`: after the verifiers. `new`: confirmed and not known before, by severity.
- `fixed`: fixed and checked again. `open`: every confirmed finding that is still open now, by severity, earlier rounds included.

## 3. What ends the run

The first condition that is met ends it. The script decides; do not decide by feeling.

| Condition | In the state file |
|---|---|
| The number of rounds is done, also when a round found nothing | `rounds: 3` |
| Clean: the last full round found nothing new at or above the severity; with fixing allowed, nothing such is open either | `rounds: "until-clean"` |
| The upper limit of `until-clean` | `limit` |
| Nothing open at or above a severity | `stop.no_open_from: "high"` |
| So many full rounds in a row without a new confirmed finding | `stop.quiet_rounds: 2` |
| A time | `stop.until` |
| A usage limit: read the usage before each round (skill usage-pacing-and-stable-stop) | `stop.usage_reached: true` once it is reached |

- `until-clean` ended clean: write "the last full round found nothing new at or above <severity>". Never write that the app has no faults.
- A fault that cannot be fixed stays in `open` with its reason. Nothing else is left to fix and the last round found nothing new → say so and offer to end before the limit.
- Ended at the limit: say "not clean", and list what is open and why it could not be fixed.

## 4. Personas

A persona is a point of view, not proof. What it reports counts only after the step was repeated and the fault was seen again.

1. **Get them.** Profiles that exist are used again. Else skill persona-users makes end users, and skill persona-roles makes reviewers. Those skills own the profile, its safety lines and the number of personas at once.
2. **Testing profile.** Before round 1 check that each end user's profile answers these five. Fill a gap there, not here:

   | Needed | Part of the profile |
   |---|---|
   | Goals | Goals |
   | Tasks | Missions |
   | Device | Device |
   | Skill level | Who (experience), Skills |
   | What counts as a failure | the "Success" of each mission not reached, or a reason to quit met |

   A reviewer's profile brings its areas and questions. A failure there is a broken rule or standard that the profile names.
3. **Run them.** End users use the running app: skill playwright-e2e for web, skill terminator-desktop for a Windows app. Reviewers review their part. Users first, then reviewers.
4. **Each round again.** Same profiles, fresh agents, all missions: those that failed before come first.
5. **Live sites** are only looked at: no form, no order, no message, no login. Everything else runs on a local or test build.

No way to run the app: say "not tested live: <why>". That round is not full for the personas.

## 5. Audits that start by themselves

`audit_rounds` (skill workflow) is `off` unless the user set it. Then no audit ever starts by itself.

Set to a number or `until-clean`:
- **When**: a task that changed files is finished, tested, reviewed and committed as the `workflow:` line says; before its report.
- **What**: the changes of that task (SKILL.md section 1, "current changes"), areas `auto`, all severities.
- **How often**: as the setting says. The rounds together are one run. Their fixes are part of the task and start no new audits.
- **Not**: after a question, a plan or a report without file changes; in a helper agent; twice for the same task.
- **OK for fixing**: ask for it with the task's first questions, so nothing waits at the end.

A request by hand is never bound to the setting: "audit this" runs one audit also with `audit_rounds=off` or `audit_rounds=3`.

## 6. Report

First the table the script prints: per round what was tested, found, confirmed, new, fixed and open. Then the stop reason in its words. Then the report of SKILL.md section 4 for what is still open.
