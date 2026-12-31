#!/usr/bin/env node
// Builds the inventory of every operation and setting of ScoreShaper (task SS-QA-INV) from the app's source.
// Node 24, no dependencies. Reads the app repo named in ScoreShaper/project.json (repository_root); writes
// inventory.json and INVENTORY.md next to this file. Exits 1 when a source item has no row.
//
//   node ScoreShaper/docs/audits/2026-12/build-inventory.mjs

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const HERE = path.dirname(fileURLToPath(import.meta.url));
const PROJECT_FILE = path.join(HERE, "..", "..", "..", "project.json");
const APP = JSON.parse(fs.readFileSync(PROJECT_FILE, "utf8")).repository_root;
const SRC = path.join(APP, "src");
const GUIDE = path.join(APP, "docs", "manual", "guide.md");

const KEY_FILES = { editor: "GuitarProWizard.Core/Editing/EditorKeys.cs", app: "GuitarProWizard.Core/Help/AppKeys.cs" };
const TOOLS_FILE = "GuitarProWizard.Core/Editing/EditorTools.cs";
const MENU_BAR_FILE = "GuitarProWizard.Core/Editing/EditorMenuBar.cs";
const SETTINGS_FILE = "GuitarProWizard.Core/Settings/WizardSettings.cs";
const PRESETS_FILE = "GuitarProWizard.Core/Settings/BuiltInPresets.cs";
const CLI_FILE = "GuitarProWizard.Cli/Program.cs";
const XAML_DIR = "GuitarProWizard.App";

// Interactive XAML elements: each one is something a user can press, tick, type into or choose from.
const CONTROL_TYPES = ["Button", "ToggleButton", "CheckBox", "ComboBox", "Slider", "RadioButton", "TextBox", "MenuItem", "Expander", "Hyperlink", "ListBox", "DataGrid"];

// Which audit lane looks at a row: settings classes and key/tool groups map to components.
const SETTINGS_COMPONENT = {
  WizardSettings: "app-window", InputSettings: "start-steps", KeyChoice: "pitch", SplitSettings: "split", MatchSettings: "repeats",
  DuplicateSettings: "repeats", TrackSettings: "tracks", TrackOperationSettings: "tracks", KeepSettings: "tracks", PitchSettings: "pitch",
  PracticeSettings: "pitch", LibrarySettings: "library-watch", OutputSettings: "output", SheetSettings: "notation-pdf",
  EditorSettings: "editor-basics", SongViewEntry: "editor-basics", TrackBendLimitEntry: "roll-curves", RunSettings: "start-steps",
};
const SETTINGS_PAGE_COMPONENT = {
  "Songs and files": "start-steps", Split: "split", Repeats: "repeats", Tracks: "tracks", Pitch: "pitch", Notation: "notation-pdf",
  Output: "output", Library: "library-watch", Editor: "editor-basics", Audio: "audio", General: "app-window", Look: "app-window",
  "MIDI input": "roll-basics",
};
const XAML_COMPONENT = {
  MainWindow: "start-steps", EditorView: "editor-basics", PianoRollView: "roll-basics", AudioView: "audio", AboutWindow: "app-window",
  AddTrackWindow: "editor-basics", DetailsWindow: "results-play", DialogWindow: "app-window", FilterListBox: "start-steps",
  KeyPicker: "pitch", MyScalesWindow: "roll-basics", NewSongWindow: "editor-basics", PresetNameWindow: "start-steps",
  ShortcutsWindow: "help", TextWindow: "app-window", Toast: "app-window", ToolDialog: "tools-dialog", TuningWindow: "pitch",
  App: "app-window", PageStyles: "app-window", SettingsPageStyles: "app-window",
};
const KEY_GROUP_COMPONENT = {
  Notes: "editor-basics", Move: "editor-basics", Select: "editor-basics", Edit: "editor-basics", File: "editor-basics", Bar: "editor-basics",
  View: "editor-basics", Play: "editor-play", Check: "editor-check", "Piano roll": "roll-basics", Tools: "tools",
  Everywhere: "app-window", Start: "start-steps", Results: "results-play", Editor: "editor-basics", Audio: "audio",
};

const rows = [];
const problems = [];
const seenIds = new Set();

function read(relativePath) {
  return fs.readFileSync(path.join(SRC, relativePath), "utf8").replace(/\r\n/g, "\n");
}

function lineAt(text, offset) {
  return text.slice(0, offset).split("\n").length;
}

function addRow(row) {
  let id = row.id;
  for (let copy = 2; seenIds.has(id); copy += 1) id = `${row.id}#${copy}`;
  seenIds.add(id);
  rows.push({ ...row, id });
}

function keyWords(keys, ctrl, shift) {
  return [ctrl ? "Ctrl" : "", shift ? "Shift" : "", keys].filter(Boolean).join("+");
}

// ---------- keys: every EditorAction and app key ----------

function enumValues(text, enumName) {
  const match = text.match(new RegExp(`enum ${enumName}\\s*\\{([^}]*)\\}`));
  if (!match) return [];
  return match[1].split("\n").map((line) => line.replace(/\/\/.*$/, "").trim().replace(/,$/, "")).filter((name) => /^\w+$/.test(name));
}

function collectMenuLines() {
  const text = read(MENU_BAR_FILE);
  const lines = new Map();
  let menu = "";
  for (const line of text.split("\n")) {
    const menuMatch = line.match(/^\s*new\("([^"]+)",\s*$/);
    if (menuMatch) menu = menuMatch[1];
    for (const lineMatch of line.matchAll(/Line\("([^"]+)",\s*EditorAction\.(\w+)/g)) lines.set(lineMatch[2], `${menu} > ${lineMatch[1]}`);
  }
  return lines;
}

function collectEditorKeys(menuLines) {
  const file = KEY_FILES.editor;
  const text = read(file);
  const actions = enumValues(text, "EditorAction");
  const covered = new Set();
  const pattern = /new\(("[^"]*"|[\w.]+),\s*(true|false),\s*(true|false),\s*EditorAction\.(\w+),\s*([\w.]+),\s*"([^"]*)"(?:,\s*EditorKeyScope\.(\w+))?/g;
  for (const match of text.matchAll(pattern)) {
    const [, keyExpression, ctrl, shift, action, groupConstant, words, scope] = match;
    const keys = keyExpression.startsWith('"') ? keyExpression.slice(1, -1) : "";
    const group = groupConstant === "EditorTools.KeyGroup" ? "Tools" : groupConstantValue(text, groupConstant);
    covered.add(action);
    addRow({
      id: `key:${action}`, kind: "key", component: scope === "Roll" ? "roll-basics" : KEY_GROUP_COMPONENT[group] ?? "editor-basics",
      name: words, key: keys.startsWith("\u0000") || keys === "" ? null : keyWords(keys, ctrl === "true", shift === "true"),
      where: menuLines.get(action) ?? (scope === "Roll" ? "Piano roll" : `Editor key list (${group})`), source: `src/${file}:${lineAt(text, match.index)}`,
      symbol: `EditorAction.${action}`,
    });
  }
  return { actions, covered };
}

function groupConstantValue(text, constant) {
  const match = text.match(new RegExp(`const string ${constant} = "([^"]+)"`));
  return match ? match[1] : constant;
}

function collectAppKeys() {
  const file = KEY_FILES.app;
  const text = read(file);
  const pattern = /new\("([^"]*)",\s*(true|false),\s*AppKeyAction\.(\w+),\s*(\w+),\s*"([^"]*)"/g;
  for (const match of text.matchAll(pattern)) {
    const [, keys, ctrl, action, groupConstant, words] = match;
    const group = groupConstantValue(text, groupConstant);
    addRow({
      id: `appkey:${action}`, kind: "key", component: KEY_GROUP_COMPONENT[group] ?? "app-window", name: words,
      key: keyWords(keys, ctrl === "true", false), where: `Main window keys (${group})`, source: `src/${file}:${lineAt(text, match.index)}`,
      symbol: `AppKeyAction.${action}`,
    });
  }
}

// ---------- score tools and their dialog fields ----------

// String constants of the Core project ("Melodic.Group" -> "Melodic"), to name a tool's group.
function stringConstants() {
  const constants = new Map();
  const walk = (folder) => {
    for (const entry of fs.readdirSync(folder, { withFileTypes: true })) {
      const full = path.join(folder, entry.name);
      if (entry.isDirectory() && !["bin", "obj"].includes(entry.name)) walk(full);
      if (!entry.isFile() || !entry.name.endsWith(".cs")) continue;
      const text = fs.readFileSync(full, "utf8");
      const classes = [...text.matchAll(/\bclass (\w+)/g)];
      for (const match of text.matchAll(/const string (\w+) = ("[^"]+"|[\w.]+);/g)) {
        const owner = classes.filter((item) => item.index < match.index).at(-1);
        if (owner) constants.set(`${owner[1]}.${match[1]}`, match[2]);
      }
    }
  };
  walk(path.join(SRC, "GuitarProWizard.Core"));
  // A constant may name another one (Group = PatternLibraryTool.Group): follow it to the text.
  const resolve = (value, depth = 0) => (value.startsWith('"') ? value.slice(1, -1) : depth < 5 && constants.has(value) ? resolve(constants.get(value), depth + 1) : value);
  return new Map([...constants].map(([name, value]) => [name, resolve(value)]));
}

// One tool's key: Key(action, keys, ctrl, shift, words), RollKey(action, keys, words), RollShiftKey(...) or RollNoKey(action, words).
function toolKey(body) {
  let match = body.match(/\bKey\(EditorAction\.(\w+),\s*"([^"]*)",\s*(true|false),\s*(true|false),\s*"([^"]*)"/);
  if (match) return { action: match[1], key: match[2] ? keyWords(match[2], match[3] === "true", match[4] === "true") : null, words: match[5], roll: false };
  match = body.match(/\bRoll(Shift)?Key\(EditorAction\.(\w+),\s*"([^"]*)",\s*"([^"]*)"/);
  if (match) return { action: match[2], key: keyWords(match[3], false, Boolean(match[1])), words: match[4], roll: true };
  match = body.match(/\bRollNoKey\(EditorAction\.(\w+),\s*"([^"]*)"/);
  if (match) return { action: match[1], key: null, words: match[2], roll: true };
  return null;
}

const toolBodies = [];

function collectTools(coveredActions, menuLines) {
  const text = read(TOOLS_FILE);
  const constants = stringConstants();
  const starts = [...text.matchAll(/new EditorTool\(("[^"]+"|[\w.]+),\s*"([^"]+)",\s*("[^"]+"|[\w.]+),/g)];
  const named = (expression) => (expression.startsWith('"') ? expression.slice(1, -1) : constants.get(expression) ?? expression);
  starts.forEach((match, index) => {
    const [, idExpression, label, groupExpression] = match;
    const toolId = named(idExpression);
    const group = named(groupExpression);
    const body = text.slice(match.index, index + 1 < starts.length ? starts[index + 1].index : text.length);
    const keyMatch = toolKey(body);
    if (keyMatch) coveredActions.add(keyMatch.action);
    const prefix = keyMatch?.roll || groupExpression.startsWith("Roll") ? "roll" : "tools";
    toolBodies.push({ id: `tool:${toolId}`, body });
    const component = `${prefix}-${group.toLowerCase().replace(/[^a-z]+/g, "-").replace(/^-|-$/g, "")}`;
    addRow({
      id: `tool:${toolId}`, kind: "tool", component, name: label, key: keyMatch?.key ?? null,
      where: `${prefix === "roll" ? "Piano roll" : "Tools menu"} > ${group}`, source: `src/${TOOLS_FILE}:${lineAt(text, match.index)}`,
      symbol: keyMatch ? `EditorAction.${keyMatch.action}` : `tool ${toolId}`, words: keyMatch?.words ?? null,
    });
    // Keep the menu line, so a tool that also has a menu-bar line is not listed as a bare key.
    const toolRow = rows.find((row) => row.id === `tool:${toolId}`);
    if (keyMatch && menuLines.has(keyMatch.action) && toolRow) toolRow.where = menuLines.get(keyMatch.action);
  });
  return starts.length;
}

// The settings of every tool dialog: ToolField.Kind(key, "Label", ...) in the tool's own class file. A field belongs to the
// first tool whose registration names one of that file's classes; shared fields (seed, library) are listed once per file.
function collectToolFields() {
  const folder = path.join(SRC, "GuitarProWizard.Core", "Editing");
  const files = [];
  const walk = (current) => {
    for (const entry of fs.readdirSync(current, { withFileTypes: true })) {
      const full = path.join(current, entry.name);
      if (entry.isDirectory()) walk(full);
      else if (entry.name.endsWith(".cs")) files.push(full);
    }
  };
  walk(folder);
  let count = 0;
  for (const file of files) {
    const text = fs.readFileSync(file, "utf8").replace(/\r\n/g, "\n");
    const fields = [...text.matchAll(/ToolField\.(\w+)\(\s*[\w."]+,\s*\$?"([^"]+)"/g)];
    if (fields.length === 0) continue;
    const classes = [...text.matchAll(/\bclass (\w+)/g)].map((match) => match[1]);
    const owner = toolBodies.find((tool) => classes.some((name) => tool.body.includes(`${name}.`)));
    const ownerRow = owner ? rows.find((row) => row.id === owner.id) : null;
    const relative = path.relative(path.join(APP), file).replace(/\\/g, "/");
    for (const field of fields) {
      count += 1;
      addRow({
        id: `field:${ownerRow ? ownerRow.id.slice(5) : path.basename(file, ".cs")}/${field[2]}`, kind: "tool-setting",
        component: ownerRow ? ownerRow.component : "tools-dialog", name: field[2], key: null,
        where: `${ownerRow ? ownerRow.name : path.basename(file, ".cs")} dialog`, source: `${relative}:${lineAt(text, field.index)}`, symbol: `ToolField.${field[1]}`,
      });
    }
  }
  return count;
}

// ---------- settings saved in settings.json ----------

function collectSettings() {
  const text = read(SETTINGS_FILE);
  let currentClass = "";
  let count = 0;
  text.split("\n").forEach((line, index) => {
    const classMatch = line.match(/public sealed class (\w+)/);
    if (classMatch) currentClass = classMatch[1];
    const propertyMatch = line.match(/public\s+(?!sealed|class|static|const)([\w<>\[\]?,. ]+?)\s+(\w+)\s*\{\s*get;\s*(?:set|init);/);
    if (!propertyMatch) return;
    count += 1;
    addRow({
      id: `setting:${currentClass}.${propertyMatch[2]}`, kind: "setting", component: SETTINGS_COMPONENT[currentClass] ?? "app-window",
      name: propertyMatch[2].replace(/([a-z])([A-Z])/g, "$1 $2"), key: null, where: `settings.json > ${currentClass}`,
      source: `src/${SETTINGS_FILE}:${index + 1}`, symbol: `${currentClass}.${propertyMatch[2]}`, type: propertyMatch[1].trim(),
    });
  });
  return count;
}

// ---------- built-in presets ----------

function collectPresets() {
  const text = read(PRESETS_FILE);
  const names = new Set();
  for (const match of text.matchAll(/PresetName = "([^"]+)"/g)) names.add(match[1]);
  for (const match of text.matchAll(/\] = "([^"]+)"/g)) names.add(match[1]);
  for (const name of names) {
    addRow({ id: `preset:${name}`, kind: "preset", component: "start-steps", name, key: null, where: "Step 2: what to do", source: `src/${PRESETS_FILE}`, symbol: "BuiltInPresets" });
  }
}

// ---------- every interactive control of every window ----------

function attribute(attributes, name) {
  const match = attributes.match(new RegExp(`(?:^|\\s)${name.replace(".", "\\.")}="([^"]*)"`));
  return match ? match[1] : null;
}

function plainLabel(value) {
  if (!value) return null;
  const binding = value.match(/^\{Binding (?:Path=)?([\w.]+)/);
  if (binding) return `(bound: ${binding[1]})`;
  const keyText = value.match(/^\{local:KeyText (?:Editor|App)=(\w+)\}/);
  if (keyText) return `(key text: ${keyText[1]})`;
  if (value.startsWith("{")) return null;
  return value.replace(/&#x([0-9A-F]+);/gi, (_, hex) => String.fromCodePoint(parseInt(hex, 16))).replace(/&amp;/g, "&").slice(0, 90);
}

function sectionMarkers(text) {
  const markers = [];
  for (const match of text.matchAll(/<!-- =+ (.+?) =+ -->/g)) markers.push({ offset: match.index, name: match[1].trim() });
  for (const match of text.matchAll(/<TextBlock Text="([^"]+)" Style="\{StaticResource GroupTitle\}"/g)) markers.push({ offset: match.index, group: match[1] });
  return markers.sort((a, b) => a.offset - b.offset);
}

function placeOf(markers, offset) {
  let section = "";
  let group = "";
  for (const marker of markers) {
    if (marker.offset > offset) break;
    if (marker.name) { section = marker.name; group = ""; }
    if (marker.group) group = marker.group;
  }
  return { section, group };
}

function collectControls() {
  const files = fs.readdirSync(path.join(SRC, XAML_DIR)).filter((name) => name.endsWith(".xaml"));
  let count = 0;
  for (const fileName of files) {
    const relative = `${XAML_DIR}/${fileName}`;
    const text = read(relative);
    const view = fileName.replace(/\.xaml$/, "");
    const markers = sectionMarkers(text);
    const pattern = new RegExp(`<(${CONTROL_TYPES.join("|")})\\b([^>]*)>`, "g");
    for (const match of text.matchAll(pattern)) {
      const [, type, attributes] = match;
      if (/x:Key=/.test(attributes)) continue; // a style or template, not a control on screen
      const label =
        plainLabel(attribute(attributes, "AutomationProperties.Name")) ?? plainLabel(attribute(attributes, "Content")) ??
        plainLabel(attribute(attributes, "Header")) ?? plainLabel(attribute(attributes, "x:Name")) ??
        plainLabel(attribute(attributes, "ToolTip")) ??
        plainLabel(attribute(attributes, "IsChecked") ?? attribute(attributes, "SelectedItem") ?? attribute(attributes, "Text") ?? attribute(attributes, "Command")) ??
        "(no name)";
      const { section, group } = placeOf(markers, match.index);
      let component = view === "SettingsPage" ? SETTINGS_PAGE_COMPONENT[section] ?? "settings-page" : XAML_COMPONENT[view] ?? view.toLowerCase();
      if (view === "MainWindow" && section.startsWith("Run area")) component = "results-play";
      count += 1;
      addRow({
        id: `ui:${view}:${label}`, kind: type === "MenuItem" ? "menu-item" : "control", component, name: label, key: null,
        where: [view, section, group].filter(Boolean).join(" > "), source: `src/${relative}:${lineAt(text, match.index)}`, symbol: type,
        tooltip: plainLabel(attribute(attributes, "ToolTip")),
      });
    }
    if (/Window$/.test(view)) {
      addRow({ id: `dialog:${view}`, kind: "dialog", component: XAML_COMPONENT[view] ?? "app-window", name: view.replace(/Window$/, "").replace(/([a-z])([A-Z])/g, "$1 $2"), key: null, where: view, source: `src/${relative}`, symbol: view });
    }
  }
  return count;
}

// ---------- command line ----------

function collectCli() {
  const text = read(CLI_FILE);
  const options = new Set([...text.matchAll(/"(--[a-z][a-z-]+)"/g)].map((match) => match[1]));
  for (const option of options) {
    addRow({ id: `cli:${option}`, kind: "cli-option", component: "cli", name: option, key: null, where: "ScoreShaper.Cli.exe", source: `src/${CLI_FILE}`, symbol: option });
  }
  return options.size;
}

// ---------- guide: which rows the guide names ----------

function linkGuide() {
  const guide = fs.readFileSync(GUIDE, "utf8").replace(/\r\n/g, "\n");
  const headings = [...guide.matchAll(/^(#{2,3}) (.+)$/gm)].map((match) => ({ offset: match.index, title: match[2] }));
  for (const heading of headings) {
    addRow({ id: `guide:${heading.title}`, kind: "guide-section", component: "help", name: heading.title, key: null, where: "Guide", source: `docs/manual/guide.md:${lineAt(guide, heading.offset)}`, symbol: "guide" });
  }
  const lowerGuide = guide.toLowerCase();
  for (const row of rows) {
    if (row.kind === "guide-section" || row.name.startsWith("(")) continue;
    const offset = lowerGuide.indexOf(row.name.toLowerCase());
    if (offset < 0) { row.guide = null; continue; }
    const heading = headings.filter((item) => item.offset <= offset).at(-1);
    row.guide = heading ? heading.title : "(top)";
  }
}

// ---------- run ----------

const menuLines = collectMenuLines();
const { actions, covered } = collectEditorKeys(menuLines);
collectAppKeys();
const toolCount = collectTools(covered, menuLines);
const fieldCount = collectToolFields();
const settingCount = collectSettings();
collectPresets();
const controlCount = collectControls();
const cliCount = collectCli();
linkGuide();

const missingActions = actions.filter((action) => !covered.has(action));
if (missingActions.length > 0) problems.push(`EditorAction values with no key or tool row: ${missingActions.join(", ")}`);
const registrations = (read(TOOLS_FILE).match(/new EditorTool\(/g) ?? []).length - 1; // one is in a comment
if (toolCount !== registrations) problems.push(`${registrations} tool registrations but ${toolCount} tool rows`);
if (fieldCount === 0) problems.push("no tool dialog settings found");
if (settingCount === 0) problems.push("no settings found");
if (controlCount === 0) problems.push("no controls found");
if (cliCount === 0) problems.push("no CLI options found");

const byKind = {};
const byComponent = {};
for (const row of rows) {
  byKind[row.kind] = (byKind[row.kind] ?? 0) + 1;
  byComponent[row.component] = (byComponent[row.component] ?? 0) + 1;
}

fs.writeFileSync(path.join(HERE, "inventory.json"), JSON.stringify({ generated: new Date().toISOString(), app: APP, counts: { total: rows.length, byKind, byComponent }, rows }, null, 1) + "\n");

const markdown = [
  "# ScoreShaper inventory: every operation and setting",
  "",
  "Generated by `node build-inventory.mjs` (task SS-QA-INV) from the app's source. Do not edit by hand.",
  "",
  `Total rows: ${rows.length}. By kind: ${Object.entries(byKind).map(([kind, count]) => `${kind} ${count}`).join(", ")}.`,
  "",
  "A row with Guide \"-\" is not named in the guide (a Help signal, not always a problem: many controls are named by their section).",
  "",
  "Rows of kind tool-setting are given to the first tool whose registration names a class of the field's file; in files shared by several",
  "tools (e.g. RollNoteTools.cs, GridSelect.cs) the tool in the id and Where can be the wrong one. The lanes judged each field by the code.",
  "",
];
for (const component of Object.keys(byComponent).sort()) {
  markdown.push(`## ${component} (${byComponent[component]})`, "", "| Id | Kind | Name | Key | Where | Guide | Source |", "|---|---|---|---|---|---|---|");
  for (const row of rows.filter((item) => item.component === component)) {
    const cell = (value) => String(value ?? "-").replace(/\|/g, "/");
    markdown.push(`| ${cell(row.id)} | ${row.kind} | ${cell(row.name)} | ${cell(row.key)} | ${cell(row.where)} | ${cell(row.guide)} | ${cell(row.source)} |`);
  }
  markdown.push("");
}
fs.writeFileSync(path.join(HERE, "INVENTORY.md"), markdown.join("\n"));

console.log(`rows ${rows.length}; ${Object.entries(byKind).map(([kind, count]) => `${kind} ${count}`).join(", ")}`);
console.log(`components: ${Object.entries(byComponent).map(([name, count]) => `${name} ${count}`).join(", ")}`);
if (problems.length > 0) {
  for (const problem of problems) console.error(`problem: ${problem}`);
  process.exit(1);
}
