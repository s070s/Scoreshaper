# CI failed outside a gate run

The user reports "CI failed after my push with <error>". This runs even with `ci=off`, because the user asked.

1. Open the failed log (`gh run view <id> --log-failed`) and confirm the profile's flaky pattern is really in it.
2. Check the run's attempt number.
3. Run `ci-check.mjs` as SKILL.md step 6 says; it retries at most once.
