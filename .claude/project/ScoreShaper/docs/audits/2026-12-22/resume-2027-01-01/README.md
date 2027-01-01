# Resume the ScoreShaper fixes here (stopped 2027-01-01 at 96 % of the weekly usage)

Newer than `../resume-2026-12-27/README.md`. That file still holds "How a group goes", the known and accepted points and the owner's wishes for the release.

## Where things stand
- App main and GitHub main hold everything that is finished (code of `d165e3a9`). No lane has open work.
- Fixes: 1,824 of 1,865 done, 41 open. 2.10.0 is still the live version, 2.11.0 is not built.
- Tested on `d165e3a9`: the related tests since `99e31189` (5,960 passed, 0 failed, 3 skipped) and the accuracy gate. Not tested since the fixes began: the running app and the full suite.
- Weekly reset: 2027-01-02 12:00. The owner's line stays right before 98 %.

## First steps on resume
1. When the temp folder is empty, copy `scripts/`, `briefs/` and `next-groups/` to `%TEMP%\claude`.
2. Bring every lane to main: `git -C ../ScoreShaper-fix-<b|c|d|f> merge --ff-only joined`. The folders ScoreShaper-check (branch joined), -fix-b, -c, -d, -f and -test are still there and clean.
3. Fresh list of open fixes, from `.claude/project`: `node ScoreShaper/docs/audits/2026-12-22/fix-scripts/ss-ready.mjs 200`. Plans per lane: `next-groups/ss-next-<lane>.md`. New briefs follow the ones in `briefs/`.
4. Joint test of a joined state: move ScoreShaper-test to it, then `ss-test-joined.sh <folder>` through heavy.mjs (about 13 minutes at most). Main moves only after it is green.

## Order of what is left
- Alone or big: SS-QB14-C09-C05 (multi-bar rests), SS-QB7-C04-C02 (held notes into repeats), SS-QB7-C03-B07, SS-QB-C15-C14; SS-QB-C02-C16 is measured first.
- Small rests with a note in their record: SS-QB-C02-C11, SS-QB-C16-B01, SS-QB-C14-C06, SS-QB15-C09-C01, SS-QB10-C04-C09, SS-QB12-C01-C07.
- Last, with every lane idle: SS-QB9-C07-C01, the rest of SS-QB9-C08-C07, SS-QB9-C12-C01 (code that nothing uses).
- SS-QB8-C02-B01: the owner said yes on 2027-01-01 (only tracks that are saved can stop a song); free to build, the files whose sentence changes are in its record.
- Then SS-QB-SUITE, SS-QB-LIVE, SS-QB-PICTURES, README.md brought up to date, SS-QB-RELEASE. Store upload and tag only after the owner's go.
- First real run at the release: the edition check and the notice copies in `release/make-release.ps1`, and `set.sha256` in `make-addon.ps1`.
