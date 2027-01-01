# Adapter: example web app (invented, shows the form)

A Next.js app tested with the Node test runner. A real project keeps its own values in its project profile.

- Commands: `npx tsc --noEmit`, `npm run lint`, `npm test`, `npm run build`. Judge each step with `verdict.sh`; `npm test` (node test runner) also needs `-p '^([^[:space:]]+[[:space:]])?fail 0$'` (a glob matching no file can still exit 0; the pattern fits both reporters, `# fail 0` and `ℹ fail 0`) and `-e '^(not ok|✖) |Error \[ERR_|UnhandledPromiseRejection'`; build errors: `Failed to compile|Type error`.
- e2e: `node scripts/e2e.mjs` before every push of `main`.
- Never run two builds in one checkout, nor a build where a dev server runs.
- CI: `<owner>/<repo>`. Find the run for the pushed SHA with one call (`gh api "repos/<owner>/<repo>/actions/runs?head_sha=<sha>"`), then watch it once: `gh run watch <id> --exit-status`. `CI_SUMMARY_RE='[[:space:]](pass|fail) [0-9]+'`. With `ci=off` report "CI: off by setting".
