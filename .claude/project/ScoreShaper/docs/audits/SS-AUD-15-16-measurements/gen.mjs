// Generates N original demo songs as alphaTex (guitar, bass, drums), 40 bars each, 6 sections, repeated riffs.
import fs from 'node:fs';
import path from 'node:path';
const [,, outDir, countText] = process.argv;
const count = Number(countText);
fs.mkdirSync(outDir, { recursive: true });
let seed = 12345;
const rand = () => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed / 0x7fffffff; };
const pick = (list) => list[Math.floor(rand() * list.length)];
const guitarRiff = () => Array.from({ length: 8 }, () => rand() < 0.15 ? 'r' : `${pick([0, 2, 3, 5, 7])}.${pick([6, 5, 4, 3])}`).join(' ');
const bassRiff = () => Array.from({ length: 4 }, () => `${pick([0, 2, 3, 5])}.${pick([4, 3])}`).join(' ');
const drumRiff = () => pick(['36 42 38 42', '36 36 38 42', '36 42 38 36', '36 38 36 38']);
const sections = [['Intro', 4], ['Verse', 8], ['Chorus', 8], ['Verse', 8], ['Solo', 4], ['Chorus', 8]];
for (let number = 1; number <= count; number++) {
  const id = String(number).padStart(3, '0');
  const riffs = {};
  for (const [name] of sections) { riffs[name] ??= { g: [guitarRiff(), guitarRiff()], b: [bassRiff(), bassRiff()], d: [drumRiff(), drumRiff()] }; }
  const g = [], b = [], d = [];
  for (const [name, bars] of sections) {
    for (let bar = 0; bar < bars; bar++) {
      const mark = bar === 0 ? `@section "${name}" ` : '';
      const which = bar % 2;
      g.push(`${mark}${bar === 0 ? ':8 ' : ''}${riffs[name].g[which]}`);
      b.push(`${bar === 0 ? ':4 ' : ''}${riffs[name].b[which]}`);
      d.push(`${bar === 0 ? ':4 ' : ''}${riffs[name].d[which]}`);
    }
  }
  const tempo = 80 + (number * 7) % 60;
  // :8 on the guitar track must be reset to :4 for bass/drums, which is done by writing :4 in their first bar.
  const text = `@title "Demo Song ${id}" @tempo ${tempo} . ` +
    `@track "Guitar" ${g.join(" | ")} | ` +
    `@track "Bass" @instrument 33 @tuning G2 D2 A1 E1 ${b.join(" | ")} | ` +
    `@track "Drums" @instrument percussion ${d.join(" | ")} |`;
  fs.writeFileSync(path.join(outDir, `Demo Song ${id}.atex`), text.replaceAll('@', String.fromCharCode(92)));
}
console.log('wrote', count);
