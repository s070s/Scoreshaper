# Test levels

Read this when you pick the level of a behaviour. Go down the table and stop at the first level that can show it.

| Level | Shows | Use it when | Do not use it for | How |
|---|---|---|---|---|
| unit | one function or class does its job | rules, sums, parsing, limits, error cases | whether parts fit together | the project's runner; no network, no real clock |
| integration | parts work together: code with its database, files, queue | queries, saving and loading, transactions, a handler with its services | every case of a rule (unit) | real part where it is cheap (temporary folder or database), a fake for services of others |
| contract | two sides agree on a format: API, file, message, command line | a client and a server, a public API, a saved file that an older version reads | what the server does inside | check fields, types, status codes and error form against the written schema or a saved example |
| smoke | the built program starts and its main path answers | there is a build, a package, a server or an installer | details | few and fast: start, one request or command, stop; run on the built result, not the sources |
| e2e | a whole user flow through the real interface | the 1 to 5 flows the product exists for | each error message | web: skill playwright-e2e; Windows app: skill terminator-desktop; command line: run the program as a user does |
| headless | the page's own logic in a real browser, no window | code that needs a browser (canvas, storage, layout) but no flow | what a unit test can show | skill playwright-e2e, its part on self-test pages; games: the engine's headless mode |
| live | the deployed system answers as expected | after a release, or for settings that only exist there | finding faults first | only read: open pages, health address, version; more only with the user's yes and agreed test data. Input speed: skill automation-pacing |
| uat | the user gets what was asked for | a person has to accept the work | technical detail | `assets/uat-template.md`, automated as e2e where possible |

`none` is the level of a behaviour that is not tested; its result says why.

## Owned by other skills
Plan a row only when a requirement asks for it. The skill named does the work and gives the result.

| Kind | Skill |
|---|---|
| Load, stress, speed | skill performance-engineering |
| Accessibility, contrast, headings of a website | skill web-quality-audit |
| Security: dependencies, secrets, insecure code | skill security-audit |
| Looks the same before and after a deploy | skill visual-safe-deploy |
| A person's view, with personas | skill audit |

## Which levels a project usually needs

| Project | Usual | Rare |
|---|---|---|
| Library | unit, contract (its public interface) | smoke of the package |
| Command-line tool | unit, integration (files), smoke, e2e as a process | live |
| Web app | unit, integration, contract, e2e, smoke | live after each release |
| Service or API | unit, integration, contract, smoke | live |
| Desktop app | unit, integration, smoke, a few e2e | - |
| Game | unit for rules, headless for scenes, smoke of the build | e2e |

This is a start, not a list to fill. A level without a behaviour that needs it stays out.
