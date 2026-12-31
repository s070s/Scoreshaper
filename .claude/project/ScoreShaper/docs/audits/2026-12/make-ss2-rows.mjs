import fs from "node:fs"; import path from "node:path";
const APP = "C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/src";
const roots = ["GuitarProWizard.App", "GuitarProWizard.Core", "GuitarProWizard.AudioAddon"];
const files = [];
const walk = (d) => { for (const e of fs.readdirSync(d, { withFileTypes: true })) { const f = path.join(d, e.name);
  if (e.isDirectory()) { if (!["bin", "obj"].includes(e.name)) walk(f); } else if (/\.(cs|xaml)$/.test(e.name)) files.push(f); } };
roots.forEach((r) => walk(path.join(APP, r)));
const PER = 100, units = [];
for (const f of files.sort()) {
  const lines = fs.readFileSync(f, "utf8").split("\n");
  const hits = [];
  lines.forEach((l, i) => { const n = f.endsWith(".xaml") ? (l.match(/(Text|Content|Header|ToolTip|AutomationProperties\.Name)="[A-Za-z][^"{]*"/g) ?? []).length : (l.match(/\$?"[A-Z][a-z]+ [^"]{3,}"/g) ?? []).length; for (let k = 0; k < n; k++) hits.push(i + 1); });
  if (hits.length === 0) continue;
  const rel = path.relative(path.join(APP, ".."), f).replace(/\\/g, "/");
  for (let s = 0; s < hits.length; s += PER) { const part = hits.slice(s, s + PER); units.push({ file: rel, from: part[0], to: part.at(-1), count: part.length, whole: hits.length <= PER }); }
}
const chunks = []; let cur = [];
for (const u of units) { if (cur.length && cur.reduce((a, b) => a + b.count, 0) + u.count > PER) { chunks.push(cur); cur = []; } cur.push(u); }
if (cur.length) chunks.push(cur);
const total = units.reduce((a, b) => a + b.count, 0);
const rowsBase = { source_type: "specification", source_ref: "ScoreShaper/docs/prompts/translations.md", own_commands_only: true };
const build = { command: "dotnet build -c Debug", purpose: "warnings fail the build" };
const test = (f) => ({ command: `dotnet test tests/GuitarProWizard.Tests -c Debug --filter "FullyQualifiedName~${f}"`, purpose: "scoped tests" });
const rows = [
 { ...rowsBase, id: "SS-2-LOGIC", title: "Translations: stop using shown text as logic", objective: "Before any text moves: PartWriter.ExistsReason compared in SkipKinds.cs and SongProcessor.cs, TimeEstimator.EstimatingText, and every other comparison of a shown sentence (QA-X17 findings name them) become codes or flags; the shown text is only made from them.", ac: [{ description: "rg finds no comparison of a user-visible sentence; behaviour unchanged (tests).", verification_method: "automated_test" }], commands: [build, test("SkipKinds"), test("TimeEstimator")] },
 { ...rowsBase, id: "SS-2-SETUP", title: "Translations: string table, language choice and glossary", objective: "Strings.resx with a strongly typed public Strings class in Core (one string proven in XAML and C#), Windows display language with an override in %AppData%\\ScoreShaper\\app.json applied before the window opens, and docs/translations/glossary.md (terms, form of address, never-translate list, length limits).", depends_on: ["SS-2-LOGIC"], ac: [{ description: "One moved string shows from Strings in XAML and C#; app.json override works; glossary exists.", verification_method: "automated_test" }], commands: [build, test("Strings")] },
 { ...rowsBase, id: "SS-2-TESTS", title: "Translations: table tests and a pseudo-language", objective: "Tests: every key exists and is non-empty in every language; {0} placeholders match; labels within length limits; every Strings.X used in XAML exists; a pseudo-language (accented, 30% longer) build path shows every moved text.", depends_on: ["SS-2-SETUP"], ac: [{ description: "The tests run and pass with the English table only.", verification_method: "automated_test" }], commands: [build, test("Strings")] },
];
chunks.forEach((c, i) => { const id = `SS-2-X${String(i + 1).padStart(2, "0")}`; const n = c.reduce((a, b) => a + b.count, 0);
  rows.push({ ...rowsBase, id, title: `Translations: move ${n} texts to the string table (${c.map((u) => path.basename(u.file)).slice(0, 3).join(", ")}${c.length > 3 ? ", ..." : ""})`, objective: `Move the visible English texts of ${c.map((u) => u.whole ? u.file : `${u.file} lines ${u.from}-${u.to}`).join("; ")} into Strings.resx (about ${n}); English output unchanged.`, depends_on: ["SS-2-TESTS"], ac: [{ description: "No literal visible text left in these files (allow-list for names that stay English); English screens unchanged; table tests pass.", verification_method: "automated_test" }], commands: [build, test("Strings")] }); });
const xIds = rows.filter((r) => r.id.startsWith("SS-2-X")).map((r) => r.id);
const GROUP = 4;
for (const lang of ["de", "es", "fr", "pt", "it", "el"]) for (let g = 0; g < xIds.length; g += GROUP) { const part = xIds.slice(g, g + GROUP);
  rows.push({ ...rowsBase, id: `SS-2-T-${lang.toUpperCase()}-${String(g / GROUP + 1).padStart(2, "0")}`, title: `Translations: ${lang} for ${part[0]}..${part.at(-1)}`, objective: `Translate the keys moved by ${part.join(", ")} into Strings.${lang}.resx following the glossary (data only; about ${GROUP * PER} entries, larger than 300 lines but no code).`, depends_on: part, ac: [{ description: "Every key of these subtasks exists in the language; placeholders and length limits pass.", verification_method: "automated_test" }], commands: [build, test("Strings")] }); }
rows.push({ ...rowsBase, id: "SS-2-FINAL", title: "Translations: full suite and one look in each language", objective: "Run the full suite once, then one hidden-desktop walk per language (main window, Editor, piano roll, Audio, a tool dialog) to find cut-off or overlapping text; fix what it finds.", depends_on: rows.filter((r) => r.id.startsWith("SS-2-T-")).map((r) => r.id), ac: [{ description: "Full suite green; no cut-off text in the walk pictures.", verification_method: "automated_test" }], commands: [build] });
fs.writeFileSync("SS-2.json", JSON.stringify(rows, null, 1) + "\n");
console.log(`strings ${total}, units ${units.length}, extract chunks ${chunks.length}, rows ${rows.length}`);
