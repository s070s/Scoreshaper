// Rules for the texts of the fix tasks (review J09 of round 8), used by make-tasks.mjs for new tasks and by repair-tasks.mjs for tasks that exist.
import fs from "node:fs";
import path from "node:path";
import { APP } from "./audit-lib.mjs";

const TESTS = "tests/GuitarProWizard.Tests";
const LINKED_APP_FILES = new Set(["SampledSynth", "AudioRender", "WavFile", "AudioExportJob", "BackingAudioFile"]); // the only App files the test project can see
const COMING_CLASSES = ["AudioReviewTests"]; // empty today; SS-QB-FIRST-12 writes it again
const TEST_MARK = /^\s*\[(?:Fact|Theory|BudgetFact|ModelFact|LibraryFact)\b/;
const MOST_FROM_PROOF = 3;
export const FILL_IN_CLASS = "NAME_OF_THE_CLASS_OF_YOUR_NEW_TEST";
export const FINDING_ID = /\bR\d+-V?[A-Z]+\d\d-\d{3}\b/g;

export const TEST_PURPOSE = "Tests of the changed code. Look first which test class names the class you change; when it is not in the filter, add it. Put the class of your own new test into the filter too. A run that says 'No test matches' is no proof; it must show at least one passed test that was red before the fix. Only where the words of this task say that the work is there already, or that only words, notes or tests change, may the tests be green at once.";
export const APP_ONLY_LINE = "The test project does not reference the App or the Cli project and must not. Put the rule, the choice or the sentence into a small class in Core and test it there, or test the text of the .xaml or .cs file as tests/GuitarProWizard.Tests/Help/DrawnControlPeerTests.cs and tests/GuitarProWizard.Tests/Editing/Stage2/Stage2WindowRulesTests.cs do. When neither is possible, build without a test, say so in the commit, and add the finding to SS-QB-LIVE.";
export const CODE_ONLY = "was judged from the code only (the audit did not run the app). Show it first with a red test in Core where that is possible. Where only the running app can show it, do not start the app: read the named code again, build the fix as written, and leave the look to SS-QB-LIVE. Close it without a fix only when the code itself shows that it cannot happen, and name the lines that show it.";
export const RUN_RULES = "Owner run rules: red test first, code and tests for this change only, scoped dotnet test --filter, format, commit; no unfiltered dotnet test and no live look per task (both come once in the closing tasks). Where the words of this task ask for a look or a check in the running app, that look belongs to SS-QB-LIVE.";
export const samePlace = (id) => `The same fault, seen at another place (${id}); the fix in the requirement cures it too. Use from here only the places and the extra test cases. Where its plan or its words differ from the requirement, the requirement counts, and a note that goes before the plan counts before both:`;
export const OLDER_PLAN = "Its older plan:";
export const LIVE_FIRST_LINE = "A finding whose commit names a Core test that was red before the fix and showed the fault itself needs no look in the app; look at all others. What to press and what must be seen stands in the task named at the end of each line (a finished task lies in ScoreShaper/tasks/done): after How to see it, and in every sentence of that task that asks for a look or a check in the running app. When a task asks for such a look in its own words, look, also when a Core test was red before the fix.";

// ---------- test commands ----------

function csFiles(folder) {
  return fs.readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const full = path.join(folder, entry.name);
    if (entry.isDirectory()) return ["bin", "obj"].includes(entry.name) ? [] : csFiles(full);
    return entry.name.endsWith(".cs") ? [full] : [];
  });
}

let testFiles; // [{ folder, text, classes: Map(name -> number of tests) }]
let testClasses; // Map(name -> number of tests)
function readTests() {
  if (testFiles) return;
  testClasses = new Map(COMING_CLASSES.map((name) => [name, 1]));
  testFiles = csFiles(path.join(APP, TESTS)).map((file) => {
    const text = fs.readFileSync(file, "utf8");
    const classes = new Map();
    let current = ""; // the class at the left edge; helper classes inside it do not count
    for (const line of text.split("\n")) {
      current = line.match(/^(?:(?:public|internal|private|sealed|static|abstract|partial)\s+)*class\s+(\w+)/)?.[1] ?? current;
      if (current && TEST_MARK.test(line)) classes.set(current, (classes.get(current) ?? 0) + 1);
    }
    for (const [name, count] of classes) testClasses.set(name, (testClasses.get(name) ?? 0) + count);
    return { folder: path.basename(path.dirname(file)), text, classes };
  }).filter((entry) => entry.classes.size > 0);
}

const FILE = /((?:src|tests)\/[\w./ +-]+?\.\w+)(?=[:\s),;]|$)/g;
const namedFiles = (text) => [...new Set([...String(text).matchAll(FILE)].map((match) => match[1]))];
const isAppOrCli = (file) => /^src\/GuitarProWizard\.(?:App|Cli)\//.test(file);
const isLinked = (file) => LINKED_APP_FILES.has(path.basename(file).split(".")[0]);
const isTestable = (file) => /^src\/GuitarProWizard\.(?:Core|AudioAddon)\/.+\.cs$/.test(file) || (isAppOrCli(file) && isLinked(file));
const stem = (name) => name.replace(/^Stage\d+/, "").replace(/Tests$/, "").replace(/(?:Commands?|Tools?)$/, "").replace(/s$/, "").toLowerCase();
const most = (entries) => entries.sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0]))[0]?.[0];
const mentions = (text, words) => (words.length === 0 ? 0 : (text.match(new RegExp(`\\b(?:${words.join("|")})\\b`, "g")) ?? []).length);

function classForSource(file) {
  readTests();
  const wanted = stem(path.basename(file).split(".")[0]);
  const sameName = most([...testClasses].filter(([name]) => stem(name) === wanted));
  if (sameName) return sameName;
  const full = path.join(APP, file);
  if (!fs.existsSync(full)) return undefined;
  const types = [...new Set([...fs.readFileSync(full, "utf8").matchAll(/\b(?:class|record(?: struct)?|struct|enum|interface)\s+([A-Z]\w+)/g)].map((match) => match[1]))];
  const folder = path.basename(path.dirname(file));
  for (const list of [testFiles.filter((entry) => entry.folder === folder), testFiles]) {
    const best = most(list.map((entry) => [most([...entry.classes]), mentions(entry.text, types)]).filter(([, count]) => count > 0));
    if (best) return best;
  }
  return undefined;
}

/** The full name of a test class: "RollOperationsTests" is PianoRollOperationsTests; undefined when there is none. */
export function testClass(name) {
  readTests();
  return testClasses.has(name) ? name : [...testClasses.keys()].filter((full) => full.endsWith(name)).sort((a, b) => a.length - b.length)[0];
}
const classesIn = (text) => [...new Set([...String(text).matchAll(/\b(\w+Tests)\b/g)].map((match) => testClass(match[1])).filter(Boolean))];
export const namesInFix = (finding, note = "") => classesIn(`${finding.fix} ${note}`);

/** The names of the test classes that prove the fix of one finding; every name exists (or is made by an earlier task). */
export function testNames(finding, note = "") {
  const own = namesInFix(finding, note);
  if (own.length > 0) return own;
  const proof = classesIn(finding.proof).slice(0, MOST_FROM_PROOF);
  if (proof.length > 0) return proof;
  for (const file of namedFiles(`${finding.fix} ${finding.proof}`).filter(isTestable)) {
    const found = classForSource(file);
    if (found) return [found];
  }
  return [];
}

export const testCommandOf = (filter) => `dotnet test ${TESTS} -c Debug --filter "${filter}" -- RunConfiguration.TreatNoTestsAsError=true`;

/** One command for all classes; a run that finds no test ends with an error. */
export const testCommand = (names) => testCommandOf((names.length > 0 ? names : [FILL_IN_CLASS]).map((name) => `FullyQualifiedName~${name}`).join("|"));

/** True when the finding names files of the App or the Cli and no other source file. */
export function isAppOnly(finding) {
  const sources = namedFiles(`${finding.proof} ${finding.fix}`).filter((file) => file.startsWith("src/"));
  return sources.length > 0 && sources.every((file) => isAppOrCli(file) && !isLinked(file));
}

// ---------- words ----------

const FOR_OTHER_TASK = /\s*(?:ADD|GOES) TO [^:]{1,200}: '[\s\S]*?[.!?]'(?=\s|$)/g; // an instruction for the audit itself; its words stand in the other task
// The same instruction in the words of rounds 5 and 6 (R12-N20-002). Capital letters tell it from "words to add to the task", which means the own task.
const OLD_FOR_OTHER_TASK = /\s*(?:(?:Exact w|W)ords (?:to add to|for)|Add to the task of) [^:]{1,200}: '[\s\S]*?(?:[.!?]'(?=\s|$)(?: R3-D14-007: replace [\s\S]*?when the capo moves'\.)?|', because [^.]*\.)/g;
const ALSO_FOR_OTHER_TASK = /,? and add to (?:its|that) task: '[\s\S]*?'\.?(?=\s|$)/g;
const CORRECT_IN_OTHER_TASK = /\s*Correct in the task of [^:]{1,60}: in the root cause, [\s\S]*? and add at the end of the fix: '[\s\S]*?\.'(?=\s|$)/g;
const ORDER_LINE = /\s*ORDER R\d+-V?[A-Z]+\d\d-\d{3} (?:after|before) [A-Z0-9-]+\.(?=\s|$)/g; // an order for the audit; it stands in the depends_on of the task (R13-P23-006)
const HANDOFF_FILE = /(?<![\w/])docs\/(questionnaire\/2026-12-plan\/DECISIONS|research\/EDITOR-FEATURES|PIANO-ROLL-REQUIREMENTS)\.md/g;
// The four documents of the handoffs folder when only their name stands there (R13-P26-003).
const BARE_HANDOFF_FILE = /(?<![\w./\\-])(PIANO-ROLL-SPEC|PIANO-ROLL-REQUIREMENTS|DECISIONS|EDITOR-FEATURES)\.md/g;
const HANDOFF_FOLDER = { "PIANO-ROLL-SPEC": "", "PIANO-ROLL-REQUIREMENTS": "", DECISIONS: "questionnaire/2026-12-plan/", "EDITOR-FEATURES": "research/" };
// The finished guide page is built once, at release (R13-P26-004).
const GUIDE_PAGE_SENTENCE = / (?:Build|Make) (?:the (?:HTML )?guide|release\/ScoreShaper-Guide\.html) again(?: from the guide| with the project's own script)?\.(?=\s|$)/g;
const GUIDE_PAGE_CLAUSE = /,? (?:and|then) (?:build|make) (?:the (?:HTML )?guide|release\/ScoreShaper-Guide\.html) again(?! with release\/)/g;
const SOURCE_MARK = /\(R\d+-V?[A-Z]+\d\d-\d{3}(?:; goes before the plan where the two differ)?\)/g; // where an added sentence comes from

/** A text of a finding as the builder may read it. */
export const cleanText = (text) => String(text).replace(FOR_OTHER_TASK, "").replace(OLD_FOR_OTHER_TASK, "").replace(ALSO_FOR_OTHER_TASK, ".")
  .replace(CORRECT_IN_OTHER_TASK, "").replace(ORDER_LINE, "").replace(HANDOFF_FILE, "C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project/ScoreShaper/docs/$1.md")
  .replace(GUIDE_PAGE_SENTENCE, "").replace(GUIDE_PAGE_CLAUSE, "")
  .replace(BARE_HANDOFF_FILE, (_, name) => `C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper/.claude/project/ScoreShaper/docs/${HANDOFF_FOLDER[name]}${name}.md`);

/** The finding ids that a text names, without those that only mark where an added sentence comes from. */
export const namedFindings = (text) => new Set(String(text).replace(SOURCE_MARK, "").match(FINDING_ID) ?? []);
