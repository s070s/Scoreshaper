# Resume the ScoreShaper fixes here (stopped 2026-12-27 on the owner's word)

The owner's orders for the stop: clean boundary, everything merged on main and pushed, only the related tests (not the full run), context saved here, stale branches deleted, PC shut down.

## Where things stand
- App main and GitHub main: `f496f2d5`, pushed 2026-12-27 20:14. Everything the lanes had finished is in it; nothing unmerged is left.
- Fixes: 1,682 of 1,865 done, 183 open (3 of them medium). 2.10.0 is still the live version, 2.11.0 is not built.
- Tested on this head: the whole app builds, and the 220 test classes that belong to the changes since `b67ccea9` pass (4,580 tests). **The full joint test and the accuracy gate did not run on it.** They last passed together on `232b37d1` (1,516 fixes). A full run without the accuracy gate on `b67ccea9` (1,573 fixes) had two red rows, both repaired.
- Not tested at all since the fixes began: the running app. All looks are collected for SS-QB-LIVE.
- Weekly usage was 82 % at 19:52; the owner's line is right before 98 %, reset on 2027-01-02 12:00.
- Lane branches, `joined`, `perf-memory-budget` and all extra work folders are deleted.

## First steps on resume
1. Copy the tools back, because the temp folder may be empty: everything in `scripts/` and `next-groups/` goes to `%TEMP%\claude` (Git Bash `/tmp/claude`), the briefs too.
2. **Full joint test with the accuracy gate on main** before anything else is built on it: `HEAVY_POLL_MS=10000 node ~/.claude/scripts/heavy.mjs --gate -- bash /tmp/claude/ss-app-joint-accuracy.sh` (about 15 to 20 minutes, in the background; results in `/tmp/claude/ss-joined-out`). The last commit that passed all of it is `232b37d1`. Repair what is red first.
3. Make the work folders again, beside the app repo (`C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper`):
   - `git branch joined main` and `git worktree add ../ScoreShaper-check joined`
   - for each lane b to f: `git worktree add -b fix-lane-b ../ScoreShaper-fix-b main`
   - the group script makes `ScoreShaper-red-<letter>` itself.
4. Fill `@@HEAD@@` or the old head in the briefs with the new head, compare the "not yours" lists with the lanes that really run, and start the helpers.

## How a group goes
- Helper: agent `implementer`. Prompt: "Your complete brief stands in the file <path>; read it first and follow it exactly. `git log -1` must show <sha>. Commit nothing, push nothing, install nothing, delete nothing. Your last message is the report."
- `bash /tmp/claude/ss-times.sh b c d e f` shows the test times of the lanes. `bash /tmp/claude/ss-lane-state.sh <lane> <old diff> <new diff>` shows the lane's result and what changed since the diff was read.
- I read the whole diff, write `/tmp/claude/ss-g<lane><n>.json` (pattern: `scripts/ss-gb45.json`) and join: `sed -e 's/ss-gd37/ss-g<l><n>/' -e 's/fix-d/fix-<l>/g' /tmp/claude/ss-join-d37.sh > /tmp/claude/ss-join-<l><n>.sh`, then run it. After a clash: solve it in ScoreShaper-check (keep CRLF), `git add -A src tests docs README.md`, `git -c core.editor=true cherry-pick --continue`, then `ss-join.mjs <json> --picked`.
- Related tests of the joined state: `ss-related.sh <folder>` (builds everything, then three programs side by side; `ss-related.mjs` holds the two base commits, change them first).
- Main's code moves only with `bash /tmp/claude/ss-main-ff.sh <sha>`, after a green joint test. Since 2026-12-31 the task records live in this repo: `ss-join.mjs` commits them on main and pushes main, so never put untested code on main.
- Leave `ScoreShaper/media-pipeline/` and the tasks `SS-30-*` alone: they belong to other work.

## Next groups
| Lane | Brief | State |
|---|---|---|
| b (batch run, files, reading songs, command line) | `briefs/ss-brief-b46.txt` | not begun |
| c (notes, rhythm, piano roll) | `briefs/ss-brief-c44.txt` | not begun |
| d (sound, playing, opening) | `briefs/ss-brief-d51.txt` | begun: C12-C06, C12-C16, C09-C01, QB8-C09-C02 and QB10-C14-C05 are done, QB13-C13-C04 and QB16-C14-C04 half (see their notes); the other seven are not begun. Drafts, never built: `briefs/ss-d51-drafts-not-applied.js` |
| e (chords, views, tool windows, print, export) | `briefs/ss-brief-e46.txt` | done; rests of SS-QB-C14-C03, SS-QB14-C18-C01 and SS-QB9-C08-C07 are open again with a note. The next group starts from `next-groups/ss-next-e.md` |
| f (front page, settings, help) | `briefs/ss-brief-f5.txt` | not begun |

`next-groups/ss-next-<lane>.md` holds the plans for the groups after these, `next-groups/ss-ready2.txt` the open list from before the last groups (fresh list: `node ScoreShaper/docs/audits/2026-12-22/fix-scripts/ss-ready.mjs 30`). SS-QB9-C07-C01 and SS-QB9-C12-C01 need all other lanes idle.

Medium tasks that are left: SS-QB-C16-B01 (licence texts of dotnet/wpf), SS-QB7-C03-B07 (big; plan in `ss-next-e.md`), SS-QB8-C02-B01 (waits for the owner).

## Question for the owner (SS-QB8-C02-B01)
A note cannot be played in a track that is not saved anyway. Should the song still be made? Recommended: yes, only the tracks of the saved file can stop a song. The sentence then also changes in HANDOFF.md, SPEC.md, README.md, release/QUICK-START.txt, QUICK-START-Demo.txt and the guide. No = only the guide explains it.

## Known, accepted, or not proven
- A held line and a struck line that only touch because the bars between them were left out are both played as held.
- Rows made during a run are not reused. "Catalogue only" greys Paper and Note size too.
- No own test: a zip with a `.musicxml` song, undo and redo of Keep note, one Undo step for a time signature set in the box. Save as default ending is only checked in the source text.
- A three-string barre is listed twice when it is read back, but drawn once. `BendCurve.cs` and `ChangeDurationCommand.cs` still say "(960 = one beat)".
- Lane e group 46: Kit map, Song check and Tempo changes have a fixed start height (600, 490, 540) and no scrolling frame; never seen on a small screen. `WindowFrameTests` checks only windows that size themselves, so these three are no longer checked for the frame and its footer.
- Lane d group 51: no test pins the wiring of the part sentence, the Parts window, the loading line, the Tuner texts or the new catch for sound files.
- Lane c group 43: the tests for tunings, the Fretboard pane and some of the key names and rests were never seen failing on the old code.
- The LIVE, PICTURES and SUITE remarks of each group are in `wip-scoreshaper-audit.md` here (a copy of Claude's memory note); older ones in `../FIX-NOTES.md`.

## After the last fix
SS-QB-SUITE, SS-QB-LIVE, SS-QB-PICTURES, SS-QB-RELEASE. In RELEASE: README.md brought up to the current state (owner), 2.10.0 builds to the Recycle Bin once 2.11.0 is live and checked (owner), store upload and tag only after the owner's go.

## Deleted branches
The parked branch `perf-memory-budget` (725eddfc, never merged, 9 to 45 % slower) was deleted as decided in PF-0102. Its one commit is kept as `ScoreShaper/docs/perf/perf-memory-budget-725eddfc.patch` for SS-PERF-BATCH-LOWRAM, which still wants its memory scheduling.
