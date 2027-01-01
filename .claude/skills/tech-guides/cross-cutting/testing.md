# Testing

Applies to: tech-neutral; rules name the tech where specific (Python 3.12+ with `unittest.mock` and pytest, Jest, xUnit.net, .NET 8+ `TimeProvider`, Playwright). Related: [performance](performance.md), [concurrency](concurrency.md), [reliability and observability](reliability-observability.md), [security](security.md), [Python](../software/python.md), [C# and .NET](../software/csharp-dotnet.md), [TypeScript and JavaScript](../software/typescript-javascript.md)

## Correctness
- Give every test its own state (browser tests: own storage, cookies and data); a test must pass alone, in any order and in parallel, so it cannot depend on another test's data. [Playwright best practices][playwright-best-practices]
- xUnit.net creates a new test-class instance per test: put per-test setup in the constructor and cleanup in `Dispose`; share expensive state only through class or collection fixtures. [xUnit shared context][xunit-shared-context]
- A shared fixture is shared mutable state across tests; treat it as read-only or reset it, or tests influence each other. [xUnit shared context][xunit-shared-context]
- Use a unique temporary directory per test (`tmp_path` in pytest) and never write to fixed paths; parallel runs and reruns collide otherwise. [pytest tmp_path][pytest-tmp-path]
- Do not point `--basetemp` at a folder you need; pytest clears it before each run. [pytest tmp_path][pytest-tmp-path]
- Inject the clock instead of reading the system clock: .NET `TimeProvider` (`FakeTimeProvider` for tests), or an injected function in other stacks. [.NET TimeProvider][net-timeprovider]
- Keep unit tests free of real sleeps, network and disk where a fake does the job. For timer-driven code use fake timers, which advance instantly (Jest `useFakeTimers`, `advanceTimersByTime`); restore with `useRealTimers()` afterwards. [Jest timer mocks][jest-timer-mocks]
- `runAllTimers()` throws after 100,000 timers with recursive timers; use `runOnlyPendingTimers()` or `advanceTimersByTime()` for those. [Jest timer mocks][jest-timer-mocks]
- Seed random generators for reproducibility and log the seed on failure; the same seed reproduces `random()` across Python versions, but other methods (`randrange`, `shuffle`, `gauss`) may change between versions; not reliable with threads. [Python random][python-random]
- Use your own `random.Random(seed)` instance per test, not the module-level functions, which share one hidden generator. [Python random][python-random]
- Do not use a seeded generator to produce secrets in code under test; `random` is not for security. [Python random][python-random]
- Patch a name where the code under test looks it up (`b.SomeClass` when `b` does `from a import SomeClass`), not where it is defined; otherwise the real object is used. [unittest.mock][unittest-mock]
- Create test doubles with `create_autospec` or `autospec=True`: a call with the wrong arguments raises `TypeError` and a missing attribute `AttributeError`, so a double cannot drift from the real API; `spec` alone checks only attribute names, not call arguments. [unittest.mock][unittest-mock]
- Test only what you control: serve canned responses (Playwright `route`/network API) instead of calling third-party sites or services; a test that depends on one fails when that service does. [Playwright best practices][playwright-best-practices]
- Wait on conditions, never on fixed sleeps: use auto-waiting locators and web-first assertions that retry until the condition holds. [Playwright best practices][playwright-best-practices]
- Do not assert on a one-time snapshot of an async state (`expect(await locator.isVisible())`); it checks once and does not wait. [Playwright best practices][playwright-best-practices]
- Locate UI elements by user-facing attributes (role, text, label), which test what users perceive, not CSS or XPath structure that breaks on DOM changes. [Playwright best practices][playwright-best-practices]
- Await every coroutine in async tests; an un-awaited coroutine never runs and the test passes without testing anything. [asyncio development][asyncio-development]
- Use `patch.object(SomeClass, "attr")` instead of a dotted string when you hold the class; it accepts the same `autospec`/`spec` arguments as `patch()`. [unittest.mock][unittest-mock]
- Make deadlines injectable (a timeout parameter or a fake clock or loop time) so tests do not wait for real deadlines. [asyncio tasks][asyncio-tasks]
- Use `FakeTimeProvider` to test timeouts and timers without waiting: pass it to `CancellationTokenSource(TimeSpan, TimeProvider)`, `Task.Delay(TimeSpan, TimeProvider)` and `WaitAsync`, then advance it. [.NET TimeProvider][net-timeprovider]

## Performance
- Share expensive setup through fixtures with a defined scope (class or collection) rather than rebuilding it in every test. [xUnit shared context][xunit-shared-context]
- Run independent tests in parallel only when each has its own state and temp directory; with pytest-xdist each worker gets its own `basetemp`. [pytest tmp_path][pytest-tmp-path]
- Time-based assertions (`elapsed < 100 ms`) are flaky under load; assert counts of calls, queries or allocations instead, and benchmark separately, see [performance](performance.md).
- Use `timeit.repeat` and take the minimum when a test must compare timings. [timeit](https://docs.python.org/3/library/timeit.html)

## Security
- Tests use temporary or mock secrets only; real keys, tokens or personal data in fixtures or snapshots end up in logs and history (CWE-532). [CWE-532][cwe-532]
- Test authorization failure paths, not only the allowed path: another user's data, expired token, missing permission. See [security](security.md).
- Check that logs from a failing test contain no secrets or personal data (CWE-532). [CWE-532][cwe-532]
- Do not disable TLS or certificate validation in code just to make tests pass; use a test certificate or fake the client. See [security](security.md).
- Keep test-only switches (fake clock, seeded random) out of production configuration paths. See [security](security.md).

## Errors and causes
| Error or symptom | Severity | Cause | Fix |
|---|---|---|---|
| Test passes alone, fails in the full run (or reverse) | High | Shared mutable state, order dependence, leaked fixture | Per-test state, reset or isolate fixtures |
| Fails only in CI | High | Time zone, locale, path, CPU load, parallelism differ | Pin the time zone (`TZ=UTC`, not for .NET on Windows, see Verify) and locale, no fixed paths, fake time |
| Fails only around midnight, month end or twice a year | High | Reads the real clock; DST or UTC/local day boundary | Injected clock, cases for DST and boundaries |
| Intermittent failure, retry makes it pass | High | Race, fixed sleep, unordered results, shared resource | Wait on a condition, remove the race, see [concurrency](concurrency.md) |
| `RuntimeWarning: coroutine ... was never awaited` in a test | High | Missing `await`; test asserts nothing | Await it; treat warnings as errors |
| Patch has no effect, real service called | High | Patched where defined, not where used | Patch the importing module's name |
| Mock accepts a wrong call, production fails | High | Mock without `autospec` (`spec` alone does not check arguments) | `autospec=True` |
| `Aborting after running 100000 timers, assuming an infinite loop!` | Medium | `runAllTimers()` with recursive timers | `advanceTimersByTime` / `runOnlyPendingTimers` |
| Test leaves files behind, parallel runs collide | Medium | Fixed temp path | `tmp_path` / unique directory per test |
| Tests pass yet defects ship | High | Assertions too weak, branches untested | Mutation testing, failure-path cases |
| Different random failures each run | Medium | Unseeded randomness | Seed per test, print the seed |
| Test passes but covers nothing | Medium | Assertion inside an unreached branch, no assertion at all | Assert unconditionally, check a failing mutation |

## Bad practices
| Instead of | Do | Why |
|---|---|---|
| `sleep(2)` before asserting | Wait for the condition / fake timers | Slow and still flaky |
| Calling the real clock, random, network | Inject and fake them | Deterministic, fast |
| Tests that depend on run order | Independent tests with own state | Parallel and random order safe |
| Shared global fixture mutated by tests | Fresh state or read-only shared fixture | Cross-test leaks |
| `Mock()` or `Mock(spec=...)` | `create_autospec` / `autospec=True` | Catches API drift |
| Rerun-until-green or retries to hide flakes | Find and fix the cause | Hides real races |
| Asserting only the happy path | Add error, boundary and empty cases | Failure paths break in production |
| Skipping or deleting a failing test | Fix the cause or the expectation | Silences the regression check |
| Hardcoded dates like `2025-01-01` as "now" | Fixed clock value set by the test | Tests rot as real time moves |
| Asserting on the order of unordered data | Sort or compare as sets | Unspecified order changes |
| Running on developer time zone | A pinned zone (see Verify) plus an explicit second zone case | Same result everywhere |

## Edge cases
- Functional: test DST start (a skipped hour) and end (a repeated hour), leap day, year and month end, and midnight in both UTC and local days. [Python zoneinfo][python-zoneinfo]
- Functional: aware versus naive datetimes behave differently in comparison; test code with both inputs if it accepts either. [Python datetime](https://docs.python.org/3/library/datetime.html)
- Functional: run time-zone-sensitive tests in at least UTC and one zone with DST; Windows needs the `tzdata` package for `ZoneInfo`. [Python zoneinfo][python-zoneinfo]
- Functional: test money with exact decimals (`Decimal('0.1') * 3`), not floats, and assert exact equality. [Python decimal](https://docs.python.org/3/library/decimal.html)
- Functional: JavaScript integers above 2^53 - 1 lose precision; include one in id tests. [MDN Number](https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Global_Objects/Number)
- Functional: test idempotency by delivering the same message or request twice and asserting a single side effect. [Amazon SQS standard queues](https://docs.aws.amazon.com/AWSSimpleQueueService/latest/SQSDeveloperGuide/standard-queues.html)
- Functional: test cancellation and timeout paths: cancel mid-operation, assert cleanup ran and `TimeoutError`/`OperationCanceledException` is surfaced correctly. [asyncio tasks][asyncio-tasks]
- Non-functional: a surviving mutant (a code change no test catches) shows a missing or weak test; use mutation testing to check test strength rather than line coverage alone. [Stryker][stryker]
- Architecture: design for testability: pass the clock, random source, HTTP client and file system in as dependencies, so tests can replace them. [.NET TimeProvider][net-timeprovider]

## Verify
- Run the suite repeatedly, in random order and in parallel, to expose order dependence and races; a failure only then is a real defect in the test or code.
- Run the suite in UTC and in a zone with DST and compare results. `TZ` with an IANA name (`TZ=Europe/Berlin`) sets the zone on Linux and macOS; on Windows only Node takes it. [Node CLI][node-cli-tz]
- On Windows .NET ignores `TZ`, and the C runtime (Python local time) reads only `tzn[+|-]hh[dzn]` with US DST rules: `TZ=UTC` works there, an IANA name gives a wrong offset without an error. [_tzset][tzset]
- .NET on Windows: inject a `TimeProvider` whose `LocalTimeZone` is the test zone (`FakeTimeProvider.SetLocalTimeZone`); Python on Windows: pass a `ZoneInfo` explicitly. [.NET TimeProvider][net-timeprovider], [Python zoneinfo][python-zoneinfo]
- An injected zone does not reach code that reads `DateTime.Now`, `TimeZoneInfo.Local` or naive local time; run that code in a Linux container or WSL, or with another OS time zone (ask first, it changes the whole PC).
- Assert the zone inside the run (the local offset of a winter and a summer date); without that, two equal results prove nothing.
- Python: pytest `-W error` (it reports finalizer warnings as `PytestUnraisableExceptionWarning`) turns never-awaited coroutines and deprecated calls into failures; `asyncio.run(..., debug=True)` for async code. [asyncio development][asyncio-development]
- Mutation testing: Stryker (JavaScript/TypeScript, .NET) and the language's equivalent; investigate survivors. [Stryker][stryker]
- Coverage tools report which lines ran, not whether assertions are meaningful; pair with mutation testing.
- Search tests for `sleep(`, `Thread.Sleep`, `waitForTimeout`, skipped or focused tests (`.only`, `skip`) and fixed dates before merging.

[playwright-best-practices]: https://playwright.dev/docs/best-practices
[xunit-shared-context]: https://xunit.net/docs/shared-context
[pytest-tmp-path]: https://docs.pytest.org/en/stable/how-to/tmp_path.html
[net-timeprovider]: https://learn.microsoft.com/en-us/dotnet/standard/datetime/timeprovider-overview
[jest-timer-mocks]: https://jestjs.io/docs/timer-mocks
[python-random]: https://docs.python.org/3/library/random.html
[unittest-mock]: https://docs.python.org/3/library/unittest.mock.html
[asyncio-development]: https://docs.python.org/3/library/asyncio-dev.html
[asyncio-tasks]: https://docs.python.org/3/library/asyncio-task.html
[cwe-532]: https://cwe.mitre.org/data/definitions/532.html
[python-zoneinfo]: https://docs.python.org/3/library/zoneinfo.html
[stryker]: https://stryker-mutator.io/docs/
[node-cli-tz]: https://nodejs.org/docs/latest-v24.x/api/cli.html#tz
[tzset]: https://learn.microsoft.com/en-us/cpp/c-runtime-library/reference/tzset
