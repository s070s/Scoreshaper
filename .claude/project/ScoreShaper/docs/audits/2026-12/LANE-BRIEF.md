# Brief for one audit lane (task SS-QA-AUDIT)

You audit one part of ScoreShaper, a .NET 10 WPF desktop app for guitarists (Guitar Pro files: split songs into
practice parts, remove repeats, transpose/retune, PDF sheets, a notation Editor with 145 score tools, a piano roll, audio
input). Your lane id and title are in your prompt; `lanes.json` lists your lane's components and guide chapters.

Folder of this audit (all paths below are relative to it): `.claude\project\ScoreShaper\docs\audits\2026-12`.
App repo (read only): `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper` (code in `src`, tests in `tests`, guide in
`docs/manual/guide.md`).

## Read first

1. `RUBRIC.md`: severities, the 8 areas, what is not a finding, proof, questions. Follow it exactly.
2. Your rows: `node -e "const i=require('./inventory.json'),l=require('./lanes.json').lanes.find(x=>x.id==='<LANE>');console.log(JSON.stringify(i.rows.filter(r=>l.components.includes(r.component)&&(!l.kinds||l.kinds.includes(r.kind))),null,0))"`
   (for L08-editor-ui also leave out rows of kind `key`: those belong to L07). Cross lanes (X17-X19) own no rows and look across the whole app.
3. The code behind each row (the `source` path and `symbol`), the guide chapters of your lane, and the tests of that code
   when you need to know what is already proven.
4. Pictures of the real app (build of main 36f004a): `%TEMP%\claude\ss-media\frames\` (menus, editor, roll, roll-walk,
   tools, shots) and the guide pictures `release\images\guide-2.5.0-*.png` and `screenshot-*.png` in the app repo. Open
   the ones of your lane with the Read tool.
5. Owner decisions you must not report as findings: `.claude\project\ScoreShaper\HANDOFF.md` (State,
   Owner rules) and the guide's own statements of intent.

## What to do

For every row of your lane, check all 8 areas. Also look for rows the inventory misses in your part (mouse gestures,
drags, right-click and "..." menus built in code, messages and error texts, states such as empty song, no selection,
Demo) and add them as `added_rows`. Prefer depth over breadth on what users use most; but every row must be checked.

Write findings that a developer can act on without asking: what is wrong, the proof (file:line and symbol, or picture),
how to see it, and the fix. Check every Critical and High twice in the code before writing it; when only a picture or
reasoning suggests it, set `confidence` to `likely`. Do not invent problems to fill areas: "checked, nothing found" is a
good result for a row.

For a finding with more than one sensible fix, time or scope, add `question` with the options and the chosen answer:
the least convoluted, most intuitive, simple correct one, with one line why. A finding with one obvious fix gets no
question. Expect roughly one question for every two or three findings.

## Output: one file, `findings/<LANE>.json` (create the folder if needed)

```json
{
  "lane": "<LANE>",
  "checked_rows": ["<every inventory row id of your lane, after you checked it in all 8 areas>"],
  "added_rows": [
    { "id": "gesture:roll-drag-note-edge", "kind": "mouse-gesture", "component": "roll-basics", "name": "Drag a note's right edge", "where": "Piano roll", "source": "src/GuitarProWizard.Core/Editing/PianoRoll/RollGestures.cs:120" }
  ],
  "findings": [
    {
      "id": "QA-<LANE number, e.g. L09>-001",
      "rows": ["tool:transpose"],
      "area": "functional",
      "severity": "high",
      "confidence": "confirmed",
      "title": "Transpose Selection ignores tied notes after the selection",
      "problem": "Plain words: what a user sees and why it is wrong.",
      "proof": "src/GuitarProWizard.Core/Editing/TransposeTool.cs:88 (TransposeTool.Run): ...",
      "how_to_see": "Steps in the app.",
      "fix": "What to change, where.",
      "open_task": null,
      "question": { "text": "Should the tie partner outside the selection move too?", "options": ["Yes, move it", "No, break the tie", "Refuse with a message"], "chosen": "Yes, move it", "why": "A tie is one sounding note; moving half of it changes the music." }
    }
  ]
}
```

Ids: `QA-L09-001`, `QA-L09-002`, ... (cross lanes: `QA-X17-001`). `rows` may hold added row ids. `question` and
`open_task` may be left out.

Check the file before you finish: `node check-audit.mjs` prints problems for every lane; the ones about your own lane
must be gone (other lanes' missing files are expected).

## Rules

- Change nothing in the app repo or the .claude/project folder except your own findings file. No builds, no test runs, no app
  starts, no installs, no git commands that write.
- Plain English in every text you write; the owner is not technical.
- Your final reply: the counts per severity, the number of questions and added rows, and anything you could not check
  (one line each). No list of the findings: they are in the file.
