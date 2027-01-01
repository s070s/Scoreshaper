// node ss-both.mjs <file>: keeps both sides of every clash, each a whole member without its last brace.
import fs from "node:fs";
const file = process.argv[2];
const text = fs.readFileSync(file, "utf8");
let count = 0;
const solved = text.replace(/<<<<<<< [^\n]*\n([\s\S]*?)(?:\|\|\|\|\|\|\| [^\n]*\n[\s\S]*?)?=======\r?\n([\s\S]*?)>>>>>>> [^\n]*\n/g, (_, a, b) => { count++; return `${a}    }\r\n\r\n${b}`; });
fs.writeFileSync(file, solved);
console.log("solved", count);
