import fs from 'node:fs';
for (const file of process.argv.slice(2)) {
  const lines = fs.readFileSync(file, 'utf8').trim().split(/\r?\n/).slice(1);
  const groups = new Map();
  for (const line of lines) {
    const [job, edition, songs, run, ms] = line.split(',');
    const key = `${job} | ${edition} | ${songs} songs`;
    if (!groups.has(key)) groups.set(key, []);
    groups.get(key).push(Number(ms));
  }
  for (const [key, values] of groups) {
    const sorted = [...values].sort((a, b) => a - b);
    const median = sorted[Math.floor(sorted.length / 2)];
    console.log(`${key}: runs [${values.map((v) => (v / 1000).toFixed(1)).join(', ')}] s, median ${(median / 1000).toFixed(1)} s = ${(median / 60000).toFixed(2)} min`);
  }
}
