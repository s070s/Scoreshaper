// node ss-words3.mjs <file>: for every clash, line by line: base vs ours vs theirs, only the changed words with a little around them.
import fs from "node:fs";
const text = fs.readFileSync(process.argv[2], "utf8").replaceAll("\r", "");
const re = /<<<<<<< [^\n]*\n([\s\S]*?)\|\|\|\|\|\|\| [^\n]*\n([\s\S]*?)=======\n([\s\S]*?)>>>>>>> [^\n]*\n/g;
const show = (base, side) => {
  const b = base.split(/(?<= )/), s = side.split(/(?<= )/);
  let i = 0; while (i < b.length && b[i] === s[i]) i++;
  let j = 0; while (j < b.length - i && j < s.length - i && b[b.length - 1 - j] === s[s.length - 1 - j]) j++;
  return `…${b.slice(Math.max(0, i - 6), i).join("")}[-${b.slice(i, b.length - j).join("")}-]{+${s.slice(i, s.length - j).join("")}+}${b.slice(b.length - j, b.length - j + 4).join("")}`;
};
let n = 0;
for (const m of text.matchAll(re)) {
  n++;
  const [o, b, t] = [m[1], m[2], m[3]].map(x => x.split("\n").slice(0, -1));
  console.log(`#${n} lines ours ${o.length} base ${b.length} theirs ${t.length}`);
  for (let k = 0; k < Math.max(o.length, b.length, t.length); k++) {
    if (o[k] !== b[k]) console.log(` L${k} OURS   ${show(b[k] ?? "", o[k] ?? "")}`.slice(0, 1500));
    if (t[k] !== b[k]) console.log(` L${k} THEIRS ${show(b[k] ?? "", t[k] ?? "")}`.slice(0, 1500));
  }
}
