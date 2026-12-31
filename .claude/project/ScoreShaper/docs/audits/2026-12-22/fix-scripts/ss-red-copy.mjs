// Makes the "fails without the fix" folder of a lane: the lane's last commit plus the lane's changed TESTS (never its changed sources).
//   node ss-red-copy.mjs <lane folder> <red folder> [folder with stubs]
// The red folder is a git worktree of its own that only this script writes to. What it wrote is noted in <git dir>/ss-red-files.json,
// so the next call puts exactly those files back first. Stubs (same relative paths as the repo) let new tests compile against old sources.
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';

const [lane, red, stubs] = process.argv.slice(2);
if (!lane || !red) throw new Error('usage: node ss-red-copy.mjs <lane folder> <red folder> [stubs folder]');
const git = (folder, ...args) => execFileSync('git', ['-C', folder, ...args], { encoding: 'utf8', maxBuffer: 64e6, stdio: ['ignore', 'pipe', 'ignore'] });
const head = git(lane, 'rev-parse', 'HEAD').trim();

if (!fs.existsSync(red)) git(lane, 'worktree', 'add', '--detach', red, head);
const noteFile = path.join(git(red, 'rev-parse', '--absolute-git-dir').trim(), 'ss-red-files.json');
const written = fs.existsSync(noteFile) ? JSON.parse(fs.readFileSync(noteFile, 'utf8')) : [];
for (const file of written) {
  const target = path.join(red, file);
  let old = null;
  try {
    old = execFileSync('git', ['-C', red, 'cat-file', '--filters', `HEAD:${file}`], { maxBuffer: 64e6, stdio: ['ignore', 'pipe', 'ignore'] });
  } catch { /* the file is new: it goes away again */ }
  if (old) fs.writeFileSync(target, old);
  else if (fs.existsSync(target)) fs.unlinkSync(target);
}
fs.writeFileSync(noteFile, '[]');
const left = git(red, 'status', '--porcelain').trim();
if (left) throw new Error(`the red folder holds changes this script did not make:\n${left}`);
git(red, 'checkout', '-q', '--detach', head);

const changed = git(lane, '-c', 'core.quotepath=off', 'status', '--porcelain', '-uall').split(/\r?\n/).filter(Boolean)
  .map(line => ({ state: line.slice(0, 2), file: line.slice(3).replace(/^"|"$/g, '') }));
const now = [];
const put = (source, file) => {
  now.push(file);
  fs.writeFileSync(noteFile, JSON.stringify(now));
  fs.mkdirSync(path.dirname(path.join(red, file)), { recursive: true });
  fs.copyFileSync(source, path.join(red, file));
};
for (const { state, file } of changed) {
  if (file.startsWith('tests/') && !state.includes('D')) put(path.join(lane, file), file);
}
if (stubs && fs.existsSync(stubs)) {
  for (const entry of fs.readdirSync(stubs, { recursive: true, withFileTypes: true })) {
    if (!entry.isFile()) continue;
    const full = path.join(entry.parentPath, entry.name);
    put(full, path.relative(stubs, full).split(path.sep).join('/'));
  }
}
console.log(`red folder at ${head.slice(0, 8)} with ${now.length} changed file(s)`);
