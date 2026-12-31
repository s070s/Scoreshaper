import fs from 'node:fs';
const spec = {
  day: '2026-12-24',
  handoff: [[' Owner 2026-12-24 11:33: round 18 is the last round whatever it finds, then write all tasks, push and begin the fixes at SS-QB-FIRST-01. Round 18 runs (plan in `docs/audits/2026-12-22/lanes.json`, `finals`).', '']],
  line: '- **2026-12-24 {time} Audit finished with round 18, the last one (owner 2026-12-24 11:33): 64 more confirmed issues (0 critical, 1 high, 16 medium, 47 low; one older low one is medium now), 2,274 in all (14 critical, 150 high, 798 medium, 1,312 low); no app code changed.** It did not reach a round with nothing new; the owner ended it. New tasks: 26 parents with 58 subtasks `SS-QB18-*`, in the same order bands before SS-QB-SUITE; 56 older tasks got words of round 18 or wait for a new one. The high one: a triplet is wrecked when the note before it is made longer or moved. Fix tasks now: 1,862 (SS-QB, SS-QB5 to SS-QB18). The closing tasks name their steps in full now: SS-QB-LIVE (every look in the running app), SS-QB-PICTURES (version 2.11.0, the 16 guide pictures), SS-QB-RELEASE (library check, suite on the packed commit, add-on, public texts). **Next: the fixes, from SS-QB-FIRST-01 on, in the order of the first open task whose depends_on are all done.** Rules for every fix: `docs/audits/2026-12-22/task-texts.mjs` (in each task); questions with the chosen answers: `docs/audits/2026-12-22/QUESTIONS.md`.',
  memory: {
    'scoreshaper-state.md': [
      ['2,210 confirmed issues in 1,804 fix tasks SS-QB*, resume SS-QB-FIRST-01; audit round 18 (the last one) runs', '2,274 confirmed issues in 1,862 fix tasks SS-QB*; audit finished 2026-12-24 (round 18 the last), the fixes run from SS-QB-FIRST-01'],
      ['17 rounds, 2,210 confirmed issues (14 critical, 149 high, 781 medium, 1,266 low), 1,804 fix tasks SS-QB, SS-QB5 to SS-QB17', '18 rounds, 2,274 confirmed issues (14 critical, 150 high, 798 medium, 1,312 low), 1,862 fix tasks SS-QB, SS-QB5 to SS-QB18'],
      ['87, 94, 91, 84, 50.', '87, 94, 91, 84, 50, 64.'],
      ['Owner 2026-12-24 11:33: round 18 is the last one, then write all tasks, push, begin the fixes; round 18 runs since 2026-12-24', 'Owner 2026-12-24 11:33: round 18 was the last one; the fixes began 2026-12-24'],
    ],
    'MEMORY.md': [['2,210 issues → 1,804 tasks SS-QB*', '2,274 issues → 1,862 tasks SS-QB*'], ['audit round 18, the last one, runs since 12-24, then the fixes begin', 'audit finished 12-24, the fixes run since then']],
  },
};
fs.writeFileSync(import.meta.dirname + '/ss-spec18.json', JSON.stringify(spec));
