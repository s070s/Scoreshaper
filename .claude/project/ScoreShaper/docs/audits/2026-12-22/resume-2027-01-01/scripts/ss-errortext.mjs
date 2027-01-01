// Every ErrorText.Describe/Reason call without the next step (3 and 2 arguments needed).
import fs from "node:fs"; import path from "node:path";
const walk = d => fs.readdirSync(d, { withFileTypes: true }).flatMap(e => ["bin", "obj"].includes(e.name) ? [] : e.isDirectory() ? walk(path.join(d, e.name)) : e.name.endsWith(".cs") ? [path.join(d, e.name)] : []);
for (const file of [...walk(process.argv[2] + "/src"), ...walk(process.argv[2] + "/tests")]) {
  const t = fs.readFileSync(file, "utf8");
  for (const m of t.matchAll(/ErrorText\.(Describe|Reason)\(/g)) {
    let depth = 1, i = m.index + m[0].length, commas = 0, str = false;
    for (; i < t.length && depth; i++) {
      const c = t[i];
      if (c === '"' && t[i - 1] !== "\\") str = !str;
      if (str) continue;
      if ("([{".includes(c)) depth++; else if (")]}".includes(c)) depth--; else if (c === "," && depth === 1) commas++;
    }
    if (commas < (m[1] === "Describe" ? 2 : 1)) console.log(path.relative(process.argv[2], file) + ":" + t.slice(0, m.index).split("\n").length + " " + t.slice(m.index, i).replace(/\s+/g, " "));
  }
}
