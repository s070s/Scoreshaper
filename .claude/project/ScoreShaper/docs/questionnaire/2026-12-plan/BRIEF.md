# Question brief (SS-PLAN-Q, 2026-12-15)

The owner will build these ScoreShaper items next and wants every what, how and when settled so nobody guesses:
the Editor stages 2, 3 and 4, Audio input stage 2, the four performance tasks, the detection-accuracy pass (SS-3), upkeep (monthly and yearly), and release 2.6.0.
The translations (SS-2) are dropped: no question may assume translations, a string table or other languages.
The owner accepts the recommended answer of every question, so the recommended answer must be the one to build.

## Your job

Write questions for the one item your prompt names, with the count it names (within 5%), into the JSON file it names. Read only; change no file except your output file.

1. Read your item's task files in `.claude\project\ScoreShaper\tasks\` and the documents they point to (`docs/research/*.md`, `docs/perf/*.md`, `docs/prompts/*.md`).
2. Check today's app before you ask: app repo `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper` (main dce91509; Core in `src/GuitarProWizard.Core`, WPF in `src/GuitarProWizard.App`, guide `docs/manual/guide.md`). Use `rg`. Many planned features already exist (the piano roll, about 150 score tools, MIDI keyboard input); a feature that exists gets no "build it?" question. Ask instead what is missing or must change. Never invent a fact: if you could not check something, say so in `source`.
3. Cover every feature or requirement of your item. For each, ask what is still open:
   - **what**: exact scope, limits, what is in and out, names shown in the app.
   - **how**: where in the app, keys, mouse, defaults, saving, files, errors, tests, the measure of done.
   - **when**: order, what waits for what, which release it ships in.
4. No filler. Each question must change what gets built or how it is checked. No two questions may ask the same thing. No yes/no question whose answer is obvious.

## Each question

```json
{
  "id": "<PREFIX>-0001",
  "item": "<item name from your prompt>",
  "topic": "<feature or requirement id and short name, e.g. EF-112 Let ring>",
  "kind": "what | how | when",
  "question": "One plain sentence, ending with ?",
  "options": ["2 to 4 short, real choices"],
  "recommended": 0,
  "why": "One short sentence: why this answer.",
  "source": "Where the facts came from: task id, doc section, file and symbol"
}
```

Write each option as a short phrase someone could act on, never one bare word such as "Kept" or "Ask". Put the recommended option at a varied position, not always first.

`recommended` is the index of the chosen option. Pick the simplest correct choice, following these owner rules:
- A lean app that looks hand-made: a new look or behaviour is one named choice, with no extra sliders or switches unless the task asks for them. Reuse what exists (tool dialog, menus, key list, guide) before adding anything new.
- No underlined letters or access keys; underline only real links. Sentence case for names; one "…" sign on lines that open a window; note lengths as fractions (1/8); British spelling.
- Save in Guitar Pro (.gp) whatever alphaTab's writer can store. Report a feature it cannot store to the owner before building it.
- Every feature gets tests in the existing xUnit project (`tests/GuitarProWizard.Tests`, Core only). The App and XAML are checked with a build and a live look.
- Store: itch.io only, uploaded with butler (Full and Demo); no price lines in store texts; Gumroad, MSIX, sales and launch work stay out.
- Packages need the owner's OK, so prefer no new package. Licences must allow selling.
- The owner does no hands-on steps. Live checks run on a hidden desktop by the agent.
- The checks: scoped tests per task, the full suite once at the end of a stage, a live look at release.

## Output

Write a JSON array to your output file with `node` (`fs.writeFileSync`, UTF-8, no BOM). Then check it with node: the count, unique ids, every field present, `recommended` within the options. In your final message reply only with: the count, the topics covered, and any feature you skipped, with why.
