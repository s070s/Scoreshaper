// Joins one finished and READ group in one command (run in the main folder's .claude/project):
//   node ScoreShaper/docs/audits/2026-12-22/fix-scripts/ss-join.mjs <group.json> [--picked]
// group.json: { "lane": "b", "message": "commit message (task ids)", "done": ["SS-QB-..."], "reopen": { "SS-QB-...": "note" },
//               "changelog": { "Editing": ["line"] }, "note": "words for the wip note", "handoffs": "commit message for handoffs" }
// Steps: commit the lane, cherry-pick onto `joined`, changelog, close the tasks, wip note, commit and push handoffs, rebase the lane.
// It stops at a clash (solve it in ScoreShaper-check, finish the cherry-pick, call again with --picked). It never pushes the app.
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync, spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const scripts = path.dirname(fileURLToPath(import.meta.url));
const group = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const picked = process.argv.includes('--picked');
const root = 'C:/Users/GS/Desktop/Dev/ScoreShaper';
const lane = `${root}/ScoreShaper-fix-${group.lane}`;
const check = `${root}/ScoreShaper-check`;
const handoffs = process.cwd();
if (!fs.existsSync('ScoreShaper/TASKS.md')) throw new Error('run this in .claude/project of the main folder');
if (!group.message || !(group.done?.length || group.reopen)) throw new Error('message and done are needed');
for (const id of [...(group.done ?? []), ...Object.keys(group.reopen ?? {})]) {
  if (!fs.existsSync(`ScoreShaper/tasks/${id}.json`)) throw new Error(`no open task ${id}`);
}
if (/co-authored|claude|anthropic/i.test(group.message)) throw new Error('no attribution in a commit message');

const git = (folder, ...args) => execFileSync('git', ['-C', folder, ...args], { encoding: 'utf8', maxBuffer: 64e6, stdio: ['ignore', 'pipe', 'pipe'] }).trimEnd();
const script = (name, folder, ...args) => execFileSync('node', [path.join(scripts, name), ...args], { cwd: folder, encoding: 'utf8' }).trim();
const dirty = git(check, 'status', '--porcelain');
if (dirty) throw new Error(`ScoreShaper-check is not clean:\n${dirty}`);

if (!picked) {
  if (!git(lane, 'status', '--porcelain')) throw new Error(`nothing to commit in lane ${group.lane}`);
  const strange = git(lane, 'status', '--porcelain', '-uall').split('\n').map(line => line.slice(3)).filter(file => !/^"?(src|tests|docs|README\.md|MAINTAINING\.md|release|site)/.test(file));
  if (strange.length) throw new Error(`files outside src, tests and docs: ${strange.join(', ')}`);
  git(lane, 'add', '-A', '--', '.');
  git(lane, 'commit', '-q', '-m', group.message);
  const pick = spawnSync('git', ['-C', check, 'cherry-pick', `fix-lane-${group.lane}`], { encoding: 'utf8' });
  if (pick.status !== 0) {
    console.log(`CLASH on joined:\n${git(check, 'status', '--porcelain').split('\n').filter(line => /^(UU|AA|DU|UD|AU|UA)/.test(line)).join('\n')}\nSolve it in ScoreShaper-check, finish the cherry-pick, then call again with --picked.`);
    process.exit(1);
  }
}
const sha = git(check, 'log', '-1', '--format=%h');
for (const [name, lines] of Object.entries(group.changelog ?? {})) script('ss-changelog.mjs', check, name, ...lines);
if (group.changelog && git(check, 'status', '--porcelain')) git(check, 'commit', '-q', '-m', `Changelog: ${group.message.split('(')[0].trim().replace(/^./, letter => letter.toLowerCase())}`, '--', 'release/CHANGELOG.txt');
const top = git(check, 'log', '-1', '--format=%h');

if (group.done?.length) script('ss-set.mjs', handoffs, `done@${sha}`, ...group.done);
for (const [id, note] of Object.entries(group.reopen ?? {})) execFileSync('node', ['tools/tasks.mjs', 'set', 'ScoreShaper', id, 'todo', '--note', note], { cwd: handoffs });
// A parent task is closed as soon as its last subtask is done; that may free the next parent.
const closedParents = [];
for (let ids; (ids = script('ss-parents.mjs', handoffs).split('\n').filter(Boolean).map(line => line.split(' ')[0])).length && closedParents.length < 200;) {
  script('ss-set.mjs', handoffs, `done@${sha}`, ...ids);
  closedParents.push(...ids);
}
const count = fs.readdirSync('ScoreShaper/tasks/done').filter(name => /^SS-QB.*-(FIRST-|[A-C])\d+\.json$/.test(name)).length;
const now = new Date().toTimeString().slice(0, 5);
script('ss-wipadd.mjs', handoffs, `${now}: joined ${sha} (${group.done?.length ?? 0} tasks, lane ${group.lane}), joined head ${top}. ${group.note ?? ''}`.trim());
// The tasks of version 3.0 (SS-30-*) belong to another session.
git(handoffs, 'add', '-A', '--', 'ScoreShaper/tasks', ':!ScoreShaper/tasks/SS-30*');
git(handoffs, 'commit', '-q', '-m', group.handoffs ?? `ScoreShaper: ${group.done.length} more fixes done`, '--', 'RESUME.md', 'ScoreShaper/TASKS.md', 'ScoreShaper/tasks', ':!ScoreShaper/tasks/SS-30*');
try {
  git(handoffs, 'push', '-q', 'origin', 'HEAD:main');
} catch {
  // Another project pushed meanwhile: this session's unpushed commits go on top of that, once. Git refuses this itself while files are changed.
  git(handoffs, 'fetch', '-q', 'origin');
  git(handoffs, 'rebase', '-q', 'origin/main');
  git(handoffs, 'push', '-q', 'origin', 'HEAD:main');
}

// The lane goes on from the joined state; its own copy of the same commit falls away.
const rebase = spawnSync('git', ['-C', lane, '-c', 'core.editor=true', 'rebase', 'joined'], { encoding: 'utf8' });
if (rebase.status !== 0) spawnSync('git', ['-C', lane, '-c', 'core.editor=true', 'rebase', '--skip'], { encoding: 'utf8' });
const same = git(lane, 'rev-list', '--count', 'joined..HEAD') === '0' && !git(lane, 'status', '--porcelain');
console.log(`joined ${sha}, head ${top}, ${count} fix files done; lane ${group.lane} ${same ? 'ready at joined' : 'NOT at joined: look at it'}${closedParents.length ? `; parents closed: ${closedParents.join(' ')}` : ''}`);
