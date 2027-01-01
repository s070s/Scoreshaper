// Helper worktrees: add (worktree + branch + node_modules), remove (junction-safe, branch only if merged), list.
// Usage:
//   node worktree.mjs add    --repo <repo> --name <folder|abs path> --branch <branch> [--base <branch>] [--node-modules copy|junction|none]
//                            [--node-modules-from <other repo whose node_modules to use>]
//     node_modules links to the repo's own packages (workspaces) lead to the checkout it comes from: copy points them at
//     the worktree; junction cannot, and warns. "notThisWorktree" names the ones that load other code.
//   node worktree.mjs remove --repo <repo> --name <folder|abs path> [--branch <branch>] [--base <branch>] [--force]
//   node worktree.mjs list   --repo <repo> [--base <branch>]
// A relative --name is created next to the repo folder. No packages needed.
// Without --base the base is origin's default branch (origin/HEAD), else main, else master. One that does not exist ends the
// run before anything changes.
// Output: one JSON line (add/remove) or one tab-separated line per worktree (list). Exit 0 = done; 1 = refused or
// failed (JSON has "error" or "reason"); 2 = bad arguments.
// remove deletes only a linked worktree that `git worktree list` names for --repo: never the main working tree, an
// unlisted folder (a sibling repo, any other folder), a locked worktree or one with another worktree of the repo inside.
// It refuses uncommitted or untracked files, and git-ignored ones that no tool rebuilds and that the main checkout does
// not have with the same content, unless --force: those files exist nowhere else. When git refuses, the status is read
// again before anything is deleted.
import { execFileSync, spawnSync } from "node:child_process";
import { existsSync, lstatSync, mkdtempSync, readdirSync, readFileSync, realpathSync, rmSync, symlinkSync, unlinkSync, rmdirSync } from "node:fs";
import { basename, dirname, isAbsolute, join, relative, resolve, sep } from "node:path";
import { tmpdir } from "node:os";

const ROBOCOPY_SUCCESS_MAX = 7; // robocopy exit codes 0–7 mean success (1 = files copied)
const NODE_MODULES_MODES = ["copy", "junction", "none"];
const DIRTY_LINES_SHOWN = 20;
const GIT_OUTPUT_MAX_BYTES = 256 * 1024 * 1024; // the default of 1 MB fails the status of a worktree with many ignored files
// The options settle what a user's git config can change (status.showUntrackedFiles=no hides untracked files).
const STATUS = ["status", "--porcelain", "-z", "--untracked-files=normal", "--no-renames"];
// Ignored content that a tool makes again. TOOL_FOLDERS count at any depth; OUTPUT_FOLDERS are ordinary words, so they
// count only where git ignores that folder itself, not somewhere inside an ignored folder of notes.
const TOOL_FOLDERS = new Set(["node_modules", ".next", ".nuxt", ".svelte-kit", ".turbo", ".vite", ".cache", ".parcel-cache", ".nyc_output",
  "__pycache__", ".pytest_cache", ".mypy_cache", ".ruff_cache", ".venv", ".godot"]);
const OUTPUT_FOLDERS = new Set(["dist", "build", "out", "bin", "obj", "target", "coverage", "test-results", "playwright-report"]);
const TOOL_FILES = /^(next-env\.d\.ts|\.eslintcache|\.ds_store|thumbs\.db|.*\.tsbuildinfo|.*\.pyc)$/i;

function fail(message, code = 1) {
  console.log(JSON.stringify({ error: message }));
  process.exit(code);
}

// "--key value" pairs; a key followed by another "--key" (or nothing) is a boolean flag such as --force.
function readArguments(argv) {
  const options = { command: argv[0] };
  for (let index = 1; index < argv.length; index++) {
    const key = argv[index].replace(/^--/, "");
    const next = argv[index + 1];
    if (next === undefined || next.startsWith("--")) { options[key] = true; continue; }
    options[key] = next; index++;
  }
  return options;
}

function needText(options, ...keys) {
  for (const key of keys) if (typeof options[key] !== "string" || !options[key]) fail(`${options.command} needs --${key} <value>`, 2);
}

// GIT_OPTIONAL_LOCKS=0: `git status` here must not refresh the index and take index.lock from a commit running in a worktree.
const gitEnvironment = { ...process.env, GIT_OPTIONAL_LOCKS: "0" };

function git(repo, args, allowFailure = false) {
  const result = spawnSync("git", ["-C", repo, ...args], { encoding: "utf8", env: gitEnvironment, maxBuffer: GIT_OUTPUT_MAX_BYTES });
  if (result.status !== 0 && !allowFailure) throw new Error(`git ${args.join(" ")} failed: ${(result.stderr || result.error?.message || "").trim()}`);
  return { ok: result.status === 0, output: (result.stdout || "").trim(), rawOutput: result.stdout || "", error: (result.stderr || "").trim() };
}

// The branch the repo merges into, found as session-closeout's leftovers.mjs does. origin/HEAD may name a branch that has no
// local copy: then main or master counts.
function detectBase(repo) {
  const hasLocalBranch = name => git(repo, ["rev-parse", "--verify", "--quiet", `refs/heads/${name}`], true).ok;
  const remoteHead = git(repo, ["symbolic-ref", "--short", "refs/remotes/origin/HEAD"], true).output;
  if (remoteHead.startsWith("origin/") && hasLocalBranch(remoteHead.slice("origin/".length))) return remoteHead.slice("origin/".length);
  return ["main", "master"].find(hasLocalBranch) ?? "main";
}

// A base git does not know must not read as "not merged".
function readBase(options) {
  const base = options.base ?? detectBase(options.repo);
  if (git(options.repo, ["rev-parse", "--verify", "--quiet", `${base}^{commit}`], true).ok) return base;
  throw new Error(`base branch ${base} does not exist in ${options.repo}; nothing changed. Pass --base <branch>`);
}

function worktreePath(repo, name) {
  return resolve(isAbsolute(name) ? name : join(dirname(resolve(repo)), name));
}

// git prints forward slashes; Windows and macOS file names ignore case; realpath settles 8.3 names and links.
function normalizedPath(path) {
  let full;
  try { full = realpathSync.native(path); } catch { full = resolve(path); }
  return process.platform === "win32" || process.platform === "darwin" ? full.toLowerCase() : full;
}

function samePath(left, right) {
  return normalizedPath(left) === normalizedPath(right);
}

// The porcelain list: the first entry is always the main working tree, the rest are linked worktrees.
// null = git could not list them (not a repo).
function readWorktreeList(repo) {
  const listed = git(repo, ["worktree", "list", "--porcelain"], true);
  if (!listed.ok) return null;
  return listed.output.split(/\n\n+/).map(block => ({
    path: (block.match(/^worktree (.+)$/m) || [])[1],
    branch: ((block.match(/^branch refs\/heads\/(.+)$/m) || [])[1]) ?? "(detached)",
    locked: /^locked( |$)/m.test(block),
  })).filter(entry => entry.path);
}

function isInside(child, parent) {
  const rel = relative(parent, child);
  return rel === "" || (!rel.startsWith("..") && !isAbsolute(rel));
}

function copyNodeModules(source, target) {
  if (process.platform === "win32") {
    const result = spawnSync("robocopy", [source, target, "/E", "/MT:16", "/NFL", "/NDL", "/NJH", "/NJS", "/NP"], { stdio: "inherit" });
    // status null = robocopy missing or killed; never report that as a successful copy.
    if (result.error || result.status === null || result.status > ROBOCOPY_SUCCESS_MAX) {
      throw new Error(`robocopy failed (${result.error?.message ?? `exit code ${result.status}`}); the worktree has no usable node_modules`);
    }
    return;
  }
  execFileSync("cp", ["-a", source, target], { stdio: "inherit" });
}

function isRealFolder(path) {
  try { return lstatSync(path).isDirectory(); } catch { return false; }
}

// Every package link in a node_modules folder: its own, those of scopes, of nested node_modules and of the pnpm and npm stores.
function* packageLinks(nodeModules) {
  for (const entry of readdirSync(nodeModules, { withFileTypes: true })) {
    const fullPath = join(nodeModules, entry.name);
    if (entry.isSymbolicLink()) { yield fullPath; continue; }
    if (!entry.isDirectory()) continue;
    const holdsPackages = entry.name.startsWith("@") || ["node_modules", ".pnpm", ".store"].includes(entry.name);
    const folder = holdsPackages ? fullPath : join(fullPath, "node_modules");
    if (isRealFolder(folder)) yield* packageLinks(folder);
  }
}

// The links that lead to a package of the repo itself: { link: path in node_modules, folder: the package's path in the repo }.
function readWorkspaceLinks(nodeModules) {
  const root = dirname(nodeModules);
  const found = [];
  for (const link of packageLinks(nodeModules)) {
    let real;
    try { real = realpathSync.native(link); } catch { continue; } // a link to nothing
    const folder = relative(root, real);
    if (isInside(real, root) && !folder.split(sep).includes("node_modules") && isRealFolder(real)) found.push({ link: relative(nodeModules, link), folder });
  }
  return found;
}

// In a copy, a workspace link is a frozen copy of the package (robocopy follows junctions) or still leads to the source
// repo. Each becomes a link to the same package in the worktree. Returns the links whose package the worktree does not have.
function pointLinksToWorktree(nodeModules, worktree, workspaceLinks) {
  return workspaceLinks.filter(({ link, folder }) => {
    const ownPackage = join(worktree, folder);
    const copied = join(nodeModules, link);
    if (!isRealFolder(ownPackage)) return true;
    if (samePath(copied, ownPackage)) return false; // a relative link is right as copied
    if (isRealFolder(copied)) rmSync(copied, { recursive: true, force: true }); else unlinkLink(copied);
    symlinkSync(ownPackage, copied, "junction");
    return false;
  });
}

function addWorktree(options) {
  needText(options, "repo", "name", "branch");
  const repo = options.repo;
  const path = worktreePath(repo, options.name);
  if (existsSync(path)) throw new Error(`folder already exists: ${path}`);
  const mode = options["node-modules"] ?? "none";
  if (!NODE_MODULES_MODES.includes(mode)) fail(`--node-modules must be one of ${NODE_MODULES_MODES.join(", ")}`, 2);
  // A site repo may have no node_modules of its own; --node-modules-from points at a repo with the same packages.
  // Absolute: a junction made from a relative path points relative to the new worktree, not to the cwd.
  const source = resolve(options["node-modules-from"] ?? repo, "node_modules");
  if (mode !== "none" && !existsSync(source)) throw new Error(`no node_modules in ${source}; pass --node-modules-from <repo with the same packages>`);
  // a --repo git cannot read ends here with git's reason: readBase would take it for a missing base branch
  git(repo, ["rev-parse", "--git-dir"]);
  const branchExists = git(repo, ["rev-parse", "--verify", "--quiet", `refs/heads/${options.branch}`], true).ok;
  const args = branchExists ? ["worktree", "add", path, options.branch] : ["worktree", "add", path, "-b", options.branch, readBase(options)];
  git(repo, args);
  const result = { added: path, branch: options.branch, reusedBranch: branchExists, nodeModules: mode };
  try { addNodeModules(mode, source, path, result); }
  catch (error) {
    // remove --branch needs the same base; one that add found itself, remove finds too
    const branchArguments = branchExists ? "" : ` --branch ${options.branch}${options.base ? ` --base ${options.base}` : ""}`;
    const remove = `remove --repo "${repo}" --name "${path}"${branchArguments}`;
    console.log(JSON.stringify({ error: error.message, ...result, next: `the worktree was created without a usable node_modules; run ${remove}, then add again` }));
    process.exit(1);
  }
  console.log(JSON.stringify(result));
}

// Copies or links source to the worktree's node_modules; adds a warning to result for packages that load other code.
function addNodeModules(mode, source, path, result) {
  if (mode === "none") return;
  const target = join(path, "node_modules");
  // The real folder: cp -a of a node_modules that is itself a link would copy only that link.
  const realSource = realpathSync.native(source);
  let foreignLinks = readWorkspaceLinks(realSource);
  if (mode === "copy") {
    copyNodeModules(realSource, target);
    foreignLinks = pointLinksToWorktree(target, path, foreignLinks);
  } else {
    symlinkSync(source, target, "junction");
  }
  if (foreignLinks.length > 0) {
    result.warning = "the packages in notThisWorktree do not load this worktree's code; "
      + (mode === "copy" ? "this branch does not have their folders" : "if the work changes or tests one of them, use --node-modules copy");
    result.notThisWorktree = foreignLinks.map(({ link }) => link.split(sep).join("/")).sort();
  }
}

// Every junction and symbolic link inside the worktree (node_modules junctions at any depth) is unlinked before
// removal, or a delete that follows it (robocopy /MIR) empties the real folder it points at. Links are unlinked,
// never entered. On Windows a cloud placeholder is listed as a link too, but lstat says it is a real folder or file. A
// failed lstat or unlink throws, so no delete runs after it. Returns the paths of the links.
function unlinkFolderLinks(folder) {
  const links = [];
  const pending = [folder];
  while (pending.length > 0) {
    const current = pending.pop();
    for (const entry of readdirSync(current, { withFileTypes: true })) {
      const fullPath = join(current, entry.name);
      const type = entry.isSymbolicLink() ? lstatSync(fullPath, { throwIfNoEntry: false }) : entry;
      if (type?.isSymbolicLink()) { unlinkLink(fullPath); links.push(fullPath); continue; }
      if (type?.isDirectory()) pending.push(fullPath);
    }
  }
  return links;
}

// A directory junction on Windows can refuse unlink; rmdir then removes the link itself, not its target.
function unlinkLink(link) {
  try { unlinkSync(link); } catch { rmdirSync(link); }
}

function removeLongPathFolder(path) {
  if (process.platform !== "win32") { rmSync(path, { recursive: true, force: true }); return; }
  const empty = mkdtempSync(join(tmpdir(), "empty-"));
  spawnSync("robocopy", [empty, path, "/MIR", "/NFL", "/NDL", "/NJH", "/NJS", "/NP"]);
  rmSync(empty, { recursive: true, force: true });
  rmSync(path, { recursive: true, force: true });
}

function sameContent(left, right) {
  try { return lstatSync(left).size === lstatSync(right).size && readFileSync(left).equals(readFileSync(right)); }
  catch { return false; } // missing or unreadable: not proven to be the same
}

// The files below an ignored path that would be lost: not rebuildable, not a link, not the same in the main checkout.
function* lostIgnoredFiles(worktree, mainCheckout, ignoredPath) {
  // A tool folder that ignores itself (its own .gitignore holds "*") is not named by git, only what is in it.
  if (dirname(ignoredPath).split("/").some(folder => TOOL_FOLDERS.has(folder.toLowerCase()))) return;
  if (OUTPUT_FOLDERS.has(basename(ignoredPath).toLowerCase()) && lstatSync(join(worktree, ignoredPath)).isDirectory()) return;
  const pending = [ignoredPath];
  while (pending.length > 0) {
    const current = pending.pop();
    const fullPath = join(worktree, current);
    const stats = lstatSync(fullPath);
    if (stats.isDirectory()) {
      if (!TOOL_FOLDERS.has(basename(current).toLowerCase())) pending.push(...readdirSync(fullPath).sort().reverse().map(name => `${current}/${name}`));
    } else if (stats.isFile() && !TOOL_FILES.test(basename(current)) && !sameContent(fullPath, join(mainCheckout, current))) {
      yield current;
    }
  }
}

function readLostIgnoredFiles(worktree, mainCheckout, ignoredPaths) {
  const lost = [];
  for (const ignoredPath of ignoredPaths) {
    for (const file of lostIgnoredFiles(worktree, mainCheckout, ignoredPath)) {
      if (lost.length === DIRTY_LINES_SHOWN) return [...lost, "... and more"];
      lost.push(file);
    }
  }
  return lost;
}

function refuse(path, reason, details = {}) {
  console.log(JSON.stringify({ removed: false, path, reason, ...details }));
  process.exit(1);
}

// Exits through refuse() unless path is a listed, unlocked, linked worktree of repo with no other worktree inside, whose
// git status is readable and clean, without ignored files that would be lost (or force is set). A status git cannot
// produce never counts as clean.
function checkRemovable(repo, path, force) {
  const worktrees = readWorktreeList(repo);
  if (!worktrees) refuse(path, `git cannot list the worktrees of ${repo} (not a git repo?); nothing removed`);
  const index = worktrees.findIndex(entry => samePath(entry.path, path));
  if (index === -1) refuse(path, `not a linked worktree of ${repo} (git worktree list does not name it); nothing removed`);
  if (index === 0) refuse(path, "this is the repo's main working tree, not a linked worktree; nothing removed");
  const repoTop = git(repo, ["rev-parse", "--show-toplevel"], true);
  if (repoTop.ok && samePath(repoTop.output, path)) refuse(path, "this is the --repo checkout itself; pass another checkout of the repo as --repo");
  if (worktrees[index].locked) {
    refuse(path, "the worktree is locked; nothing removed. The user checks why and runs git worktree unlock <path>, then remove again");
  }
  if (!existsSync(path)) return;
  // git status of this worktree says nothing of the others. An entry whose folder is gone has nothing left to lose.
  const inside = worktrees.filter((entry, position) => position !== index && existsSync(entry.path) && isInside(normalizedPath(entry.path), normalizedPath(path)));
  if (inside.length > 0) {
    refuse(path, "other worktrees of the repo lie inside this one and would be deleted with it; nothing removed. Check and remove those first",
      { worktreesInside: inside.map(entry => (entry.locked ? `${entry.path} (locked)` : entry.path)) });
  }
  // Without its own .git link, git answers for a repo further up and would report that one's status.
  const top = git(path, ["rev-parse", "--show-toplevel"], true);
  if (!top.ok || !samePath(top.output, path)) {
    refuse(path, "git sees no worktree at this folder (its .git link is missing or broken); nothing removed", { gitSaid: top.error });
  }
  const status = git(path, [...STATUS, "--ignored=matching"], true);
  if (!status.ok) refuse(path, "git status failed inside the worktree, so it cannot count as clean; nothing removed", { gitSaid: status.error });
  if (force) return;
  const entries = status.rawOutput.split("\0").filter(Boolean);
  const dirty = entries.filter(entry => !entry.startsWith("!! "));
  const ignoredPaths = entries.filter(entry => entry.startsWith("!! ")).map(entry => entry.slice("!! ".length).replace(/\/$/, ""));
  const ignored = readLostIgnoredFiles(path, worktrees[0].path, ignoredPaths);
  const found = [];
  if (dirty.length > 0) found.push("uncommitted or untracked files");
  if (ignored.length > 0) found.push("git-ignored files that the main checkout does not have with the same content");
  if (found.length === 0) return;
  refuse(path, `${found.join(", and ")}; commit or save them, or ask the user and pass --force`,
    { ...(dirty.length > 0 && { dirty: dirty.slice(0, DIRTY_LINES_SHOWN) }), ...(ignored.length > 0 && { ignored }) });
}

// git worktree remove refused or failed without --force. While git still lists the worktree it has deleted nothing, so
// its reason can be a file written after checkRemovable: exits through refuse() when the status shows anything but the
// links this script unlinked itself. Once git has begun to delete, it no longer lists the worktree: its own check passed.
function checkStillClean(repo, path, links, gitSaid) {
  const listed = readWorktreeList(repo);
  if (listed && !listed.some(entry => samePath(entry.path, path))) return;
  const linkNames = links.map(link => relative(path, link).split(sep).join("/"));
  const details = {
    linksUnlinked: links.length,
    ...(links.length > 0 && {
      unlinked: linkNames.slice(0, DIRTY_LINES_SHOWN),
      restore: "these links are gone from the worktree: the user can bring back a tracked one with git restore <link> (the guard stops an agent there), a node_modules link has to be made again",
    }),
    gitSaid,
  };
  const status = git(path, STATUS, true);
  if (!status.ok) refuse(path, "git refused the removal and git status fails inside the worktree; no file deleted", details);
  const unlinked = new Set(linkNames.map(name => ` D ${name}`));
  const dirty = status.rawOutput.split("\0").filter(entry => entry && !unlinked.has(entry));
  if (dirty.length > 0) {
    refuse(path, "the worktree changed after the first check (is a helper still writing?); no file deleted", { dirty: dirty.slice(0, DIRTY_LINES_SHOWN), ...details });
  }
}

function removeWorktree(options) {
  needText(options, "repo", "name");
  const repo = options.repo;
  const path = worktreePath(repo, options.name);
  if (isInside(resolve(process.cwd()), path)) throw new Error("cwd is inside the worktree; cd out first");
  const force = options.force === true;
  checkRemovable(repo, path, force);
  const base = typeof options.branch === "string" ? readBase(options) : null; // only the branch is compared with it
  const links = existsSync(path) ? unlinkFolderLinks(path) : [];
  const removed = git(repo, ["worktree", "remove", ...(force ? ["--force"] : []), path], true);
  // Reached only for a listed, unlocked, clean (or --force) worktree whose links are all unlinked: what git could
  // not delete (long paths, a file in use) gets the robocopy fallback.
  if (!removed.ok && existsSync(path)) {
    if (!force) checkStillClean(repo, path, links, removed.error);
    removeLongPathFolder(path);
  }
  if (!existsSync(path)) git(repo, ["worktree", "prune"], true);
  const result = { removed: path, linksUnlinked: links.length, stillThere: existsSync(path) };
  if (!removed.ok) result.gitSaid = removed.error;
  if (typeof options.branch === "string") {
    result.branch = options.branch;
    if (!git(repo, ["rev-parse", "--verify", "--quiet", `refs/heads/${options.branch}`], true).ok) {
      result.branchDeleted = false; result.branchKept = "no such local branch";
    } else if (!git(repo, ["merge-base", "--is-ancestor", options.branch, base], true).ok) {
      result.branchDeleted = false; result.branchKept = `not merged into ${base}`;
    } else {
      // -d also checks the branch is merged into the repo's current HEAD; -D would skip that check.
      const deleted = git(repo, ["branch", "-d", options.branch], true);
      result.branchDeleted = deleted.ok;
      if (!deleted.ok) result.deleteError = deleted.error;
    }
  }
  console.log(JSON.stringify(result));
  if (result.stillThere) process.exit(1);
}

// "unknown" when git status fails there: never shown as 0 changed files.
function countChanges(path) {
  const status = git(path, ["status", "--porcelain"], true);
  return status.ok ? status.output.split("\n").filter(Boolean).length : "unknown";
}

function listWorktrees(options) {
  needText(options, "repo");
  const worktrees = readWorktreeList(options.repo);
  if (!worktrees) throw new Error(`git cannot list the worktrees of ${options.repo}`);
  const base = readBase(options);
  for (const { path, branch, locked } of worktrees) {
    const detached = branch === "(detached)";
    const merged = detached ? "-" : git(options.repo, ["merge-base", "--is-ancestor", branch, base], true).ok;
    const ahead = detached ? "-" : git(options.repo, ["rev-list", "--count", `${base}..${branch}`], true).output;
    const changed = existsSync(path) ? countChanges(path) : "missing";
    const modules = join(path, "node_modules");
    let nodeModules = "none"; try { nodeModules = lstatSync(modules).isSymbolicLink() ? "junction" : "copy"; } catch { /* none */ }
    // "merged" alone is misleading: a branch with no commits of its own counts as merged even with uncommitted work.
    console.log(`${path}\t${branch}\tahead=${ahead}\tmerged=${merged}\tchanged-files=${changed}\tnode_modules=${nodeModules}\tlocked=${locked}`);
  }
}

const options = readArguments(process.argv.slice(2));
const commands = { add: addWorktree, remove: removeWorktree, list: listWorktrees };
if (!commands[options.command]) fail("command must be add, remove or list", 2);
try { commands[options.command](options); }
catch (error) { fail(error.message); }
