// Solves guide clashes line by line: a line only one side changed is that side's; lines both changed need a rule "find => put" applied to ours.
import fs from "fs";
const rules = process.argv.slice(2).map(rule => rule.split(" => "));
const file = "docs/manual/guide.md", raw = fs.readFileSync(file, "utf8"), crlf = raw.includes("\r\n"), L = raw.replace(/\r\n/g, "\n").split("\n");
let i;
while ((i = L.findIndex(l => l.startsWith("<<<<<<<"))) >= 0) {
  const b = L.findIndex((l, k) => k > i && l.startsWith("|||||||")), c = L.findIndex((l, k) => k > b && l === "======="), d = L.findIndex((l, k) => k > c && l.startsWith(">>>>>>>"));
  const o = L.slice(i + 1, b), s = L.slice(b + 1, c), t = L.slice(c + 1, d);
  if (o.length !== s.length || s.length !== t.length) throw new Error("other shape at " + (i + 1));
  const merged = o.map((line, k) => {
    if (line === s[k]) return t[k];
    if (t[k] === s[k] || t[k] === line) return line;
    let out = line, used = 0;
    for (const [find, put] of rules) if (out.includes(find)) { out = out.replace(find, () => put); used++; }
    if (!used) throw new Error("both changed: " + line.slice(0, 80));
    return out;
  });
  L.splice(i, d - i + 1, ...merged);
}
fs.writeFileSync(file, L.join(crlf ? "\r\n" : "\n"));
console.log("guide merged");
