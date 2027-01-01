'use strict';
// Puts the scripts a repo carries where its rules, skills and hooks name them: the client's config dir. Installed beside
// each client's launcher by tools/install-repo.mjs. Copies, not links, because two repos may be open at once. A file this
// did not write, or that changed since, is never replaced: tailor-agents/from-repo.json there records what it wrote.
const crypto = require('crypto');
const fs = require('fs');
const os = require('os');
const path = require('path');

const RECORD_FILE = path.join('tailor-agents', 'from-repo.json');
const PROFILE_FILE = 'pc-profile.json';
const BYTES_PER_GB = 1024 ** 3;

const hashOf = content => crypto.createHash('sha256').update(content).digest('hex');

// The limits heavy.mjs reads; one heavy job at a time on a machine nobody measured.
function profileText() {
  const profile = {
    threads: os.cpus().length, ramGb: Math.round(os.totalmem() / BYTES_PER_GB), heavySlots: 1, freeRamFloorGb: 2,
  };
  return `${JSON.stringify(profile, null, 2)}\n`;
}

function readRecord(configDir) {
  try {
    return JSON.parse(fs.readFileSync(path.join(configDir, RECORD_FILE), 'utf8')).files ?? {};
  } catch {
    return {};
  }
}

// parts: [file or folder of the repo, its name in the config dir]
function collectFiles(parts) {
  const files = new Map([[PROFILE_FILE, Buffer.from(profileText())]]);
  for (const [source, target] of parts) {
    if (!fs.existsSync(source)) continue;
    if (fs.statSync(source).isFile()) {
      files.set(target, fs.readFileSync(source));
      continue;
    }
    for (const entry of fs.readdirSync(source, { recursive: true, withFileTypes: true })) {
      if (!entry.isFile()) continue;
      const filePath = path.join(entry.parentPath, entry.name);
      files.set(path.join(target, path.relative(source, filePath)).replace(/\\/g, '/'), fs.readFileSync(filePath));
    }
  }
  return files;
}

function copyParts(configDir, parts) {
  const record = readRecord(configDir);
  const before = JSON.stringify(record);
  for (const [name, content] of collectFiles(parts)) {
    const filePath = path.join(configDir, name);
    const wanted = hashOf(content);
    const current = fs.existsSync(filePath) ? hashOf(fs.readFileSync(filePath)) : null;
    if (current !== null && current !== record[name]) continue;
    if (current !== wanted) {
      fs.mkdirSync(path.dirname(filePath), { recursive: true });
      fs.writeFileSync(filePath, content);
    }
    record[name] = wanted;
  }
  if (JSON.stringify(record) === before) return;
  fs.mkdirSync(path.join(configDir, path.dirname(RECORD_FILE)), { recursive: true });
  fs.writeFileSync(path.join(configDir, RECORD_FILE), `${JSON.stringify({ files: record }, null, 2)}\n`);
}

module.exports = { PROFILE_FILE, copyParts, profileText };
