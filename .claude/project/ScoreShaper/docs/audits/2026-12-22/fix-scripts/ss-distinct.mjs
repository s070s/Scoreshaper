// Counts the distinct tests in the result files of the joint test, and those that ran in more than one part.
// A theory whose rows cannot be listed one by one is one test with many results, so results are not counted.
//   node ss-distinct.mjs <folder> <part>...   prints "<distinct tests> <tests in two parts>"
import fs from 'node:fs';

const [folder, ...parts] = process.argv.slice(2);
const partOfTest = new Map();
let inTwoParts = 0;
for (const part of parts) {
  const results = fs.readFileSync(`${folder}/${part}.trx`, 'utf8');
  for (const [, id] of results.matchAll(/<UnitTestResult [^>]*?testId="([^"]+)"/g)) {
    if (partOfTest.has(id) && partOfTest.get(id) !== part) inTwoParts++;
    partOfTest.set(id, part);
  }
}
console.log(partOfTest.size, inTwoParts);
