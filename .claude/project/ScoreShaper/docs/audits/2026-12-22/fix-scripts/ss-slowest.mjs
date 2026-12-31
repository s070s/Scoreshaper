// node ss-slowest.mjs <folder with .trx files>: writes slowest.txt there (the 200 slowest tests, seconds, part, name).
import fs from 'node:fs';

const folder = process.argv[2];
const rows = [];
for (const file of fs.readdirSync(folder).filter(name => name.endsWith('.trx'))) {
  for (const [result] of fs.readFileSync(`${folder}/${file}`, 'utf8').matchAll(/<UnitTestResult [^>]*>/g)) {
    const [, hours, minutes, seconds] = result.match(/duration="(\d+):(\d+):([\d.]+)"/) ?? [0, 0, 0, 0];
    rows.push([+hours * 3600 + +minutes * 60 + +seconds, file.slice(0, -4), (result.match(/testName="([^"]*)"/) ?? [])[1]]);
  }
}
rows.sort((a, b) => b[0] - a[0]);
fs.writeFileSync(`${folder}/slowest.txt`, rows.slice(0, 200).map(([time, part, name]) => `${time.toFixed(1)} s  ${part}  ${name}`).join('\n'));
