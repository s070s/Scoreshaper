// Shared by the scripts of this audit: folders, JSON reading and the file owners of lanes.json. Node 24, no dependencies.
import fs from "node:fs";
import path from "node:path";
import { execFileSync } from "node:child_process";
import { fileURLToPath } from "node:url";

export const HERE = path.dirname(fileURLToPath(import.meta.url));
export const APP = JSON.parse(fs.readFileSync(path.join(HERE, "..", "..", "..", "project.json"), "utf8")).repository_root;

export function readJson(name, fallback) {
  const file = path.join(HERE, name);
  if (!fs.existsSync(file)) {
    if (fallback === undefined) throw new Error(`${name} is missing`);
    return fallback;
  }
  return JSON.parse(fs.readFileSync(file, "utf8").replace(/^\uFEFF/, ""));
}

const lanesFile = readJson("lanes.json");
export const lanes = lanesFile.lanes;
export const users = lanesFile.users;

export const slices = lanesFile.slices ?? [];
// The cuts of rounds 5 to 7 and 9; only their parts that are lists of files own files.
export const crossings = (lanesFile.crossings ?? []).filter((crossing) => crossing.files);
export const checks = (lanesFile.checks ?? []).filter((check) => check.files);
export const probes = (lanesFile.probes ?? []).filter((probe) => probe.files);
export const workings = (lanesFile.workings ?? []).filter((working) => working.files);

const compile = (list) => list.map((lane) => ({ id: lane.id, list: lane.files.map((text) => new RegExp(text)) }));
const patterns = compile(lanes);

// The lane that owns a repo path (forward slashes), or null.
export function ownerOf(filePath) {
  return ownerIn(patterns, filePath);
}

function ownerIn(cut, filePath) {
  return cut.find((lane) => lane.list.some((pattern) => pattern.test(filePath)))?.id ?? null;
}

const SOURCE = /^src\/.*\.(cs|xaml|csproj|manifest)$/;

// Every tracked file a lane (or, with the round 4 cut, a slice) owns, with its line count; unowned lists source files nobody owns.
export function ownedFiles(list = lanes) {
  const cut = compile(list);
  const tracked = execFileSync("git", ["-C", APP, "ls-files", "-z"], { encoding: "utf8", maxBuffer: 1 << 26 }).split("\0").filter(Boolean);
  const byLane = new Map(list.map((lane) => lane.id).sort().map((id) => [id, []]));
  const unowned = [];
  for (const file of tracked) {
    const owner = ownerIn(cut, file);
    if (!owner) { if (SOURCE.test(file)) unowned.push(file); continue; }
    if (file.startsWith("src/") && !SOURCE.test(file)) continue;
    const lines = fs.readFileSync(path.join(APP, file), "utf8").split("\n").length;
    byLane.get(owner).push({ path: file, lines });
  }
  return { byLane, unowned };
}
