# Task-rows brief (SS-PLAN-Q step 2, 2026-12-15)

The owner accepted every recommended answer in `questions.json` (this folder; one record per line, filter by `id` prefix). Turn your item's answers into build tasks. You write JSON files only; the main session runs the task tool.

## Inputs

- Your item's questions: the `id` prefix your prompt names, in `questions.json`. The chosen answer is `options[recommended]`.
- The order of everything is PG-0001: release 2.6.0 (audit fixes alone), Editor stage 2 (2.7.0), stage 3 (2.8.0), stage 4 (2.9.0), Audio input stage 2, the performance reader, detection accuracy. Each is its own release. Monthly merges come before each release, and the yearly check after 2.6.0. Where an answer of your item disagrees with PG-0001, PG-0001 wins: note it in the parent's guidance.
- The existing task files your prompt names in `.claude\project\ScoreShaper\tasks\` (read them for fields, sources and commands).
- The app repo `C:\Users\GS\Desktop\Dev\ScoreShaper\ScoreShaper` (main dce91509), for file names and test class names. Use `rg`.

## Output

Write with node (`fs.writeFileSync`, UTF-8, no BOM, `JSON.stringify(rows, null, 1)`) into `.claude\project\ScoreShaper\docs\questionnaire\2026-12-plan\rows\`:

1. `<PARENT>.parent.json`: an array holding one row, the parent rewritten. Keep its `id`. Set `"status": "todo"`, a new `objective` (what the item delivers per the answers), `fr` (the item-level rules: release, order, checks), `ac` (all subtasks done, full suite once at the end of the item, the release steps if the item is a release), and `guidance` lines for item-wide answers ("Settled E2-0398: … → …").
2. `<PARENT>.json`: the subtasks in build order, an array of rows.

A row has these fields (the same as the audit's rows):

```json
{
  "id": "SS-ED2-GTR-BEND",
  "title": "Short plain title",
  "objective": "One clear change, from the settled answers",
  "source_type": "specification",
  "source_ref": "ScoreShaper/docs/questionnaire/2026-12-plan/questions.json (E2-0101..E2-0114)",
  "fr": ["Each requirement as one sentence, from the chosen answers"],
  "ac": [{ "description": "Checkable result", "verification_method": "automated_test" }],
  "guidance": ["Settled E2-0101: <question> → <chosen answer>", "..."],
  "files": [{ "path": "src/GuitarProWizard.Core/...", "purpose": "why" }],
  "own_commands_only": true,
  "commands": [
   { "command": "dotnet build -c Debug", "purpose": "warnings fail the build" },
   { "command": "dotnet test tests/GuitarProWizard.Tests -c Debug --filter \"FullyQualifiedName~<TestClass>\"", "purpose": "scoped tests" }
  ]
}
```

`verification_method` is one of: automated_test, manual_test, source_inspection, build. Use `depends_on` (an array of ids) only for an order the answers require between subtasks. Ids: `<prefix your prompt names>-<SHORT-NAME>`, unique, capitals, digits and dashes only.

## Rules

- **Size:** each subtask is one clear change of at most about 300 changed lines, and can be tested on its own. Split bigger features.
- **No guessing:** every settled answer that matters to a subtask is copied into its `guidance` with its id, so a builder never has to read the question file.
  - Each answer belongs to exactly one row, or to the parent.
  - An answer of "not built" or "moved elsewhere" goes in the parent's guidance as "Out: …", not into a row.
- **Writer check first:** where the answers say to check first whether alphaTab's .gp writer stores something (with a probe song), that check is the first subtask. Rows that depend on it name it in `depends_on`. A feature the writer cannot store is reported to the owner, not built.
- **Packages:** a package the answers allow only with the owner's OK goes in a last subtask whose guidance says "ask the owner first".
- **Tests and checks:**
  - Each subtask runs scoped tests only. The full suite runs once, at the end of the item, in the parent.
  - App/XAML work is checked with a build. The live look happens at the item's release.
- **Release items:** the release steps of an item (changelog, guide HTML, live walk on the hidden desktop, butler push of Full and Demo) are the item's last subtasks, following the answers.

When done, check your files with node: unique ids, every field present, every `guidance` line starting with "Settled", "Out" or a plain rule. Reply only with the subtask count, the ids of the first and last rows, and any answer you could not place.
