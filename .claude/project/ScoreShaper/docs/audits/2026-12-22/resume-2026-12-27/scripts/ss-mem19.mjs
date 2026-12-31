import fs from 'node:fs';
// node ss-mem18.mjs <memory-dir> <FIX-NOTES> HH:MM <pushed sha> <pushed count> <joined count> "<joint test words>"
const [dir, notes, time, head, pushed, joined, test] = process.argv.slice(2);
if (!test) throw new Error('args: memory-dir notes HH:MM head pushed joined test-words');
function edit(path, pairs) {
  let text = fs.readFileSync(path, 'utf8'); const crlf = text.includes('\r\n'); text = text.replaceAll('\r\n', '\n');
  for (const [from, to] of pairs) {
    const found = typeof from === 'string' ? text.split(from).length - 1 : [...text.matchAll(from)].length;
    if (found !== 1) throw new Error(`${path}: ${from} found ${found}`);
    text = text.replace(from, () => to);
  }
  fs.writeFileSync(path, crlf ? text.replaceAll('\n', '\r\n') : text);
}
edit(notes, [
  ['- Two full bars in Half time need two empty bars.', `- The tool New part is now called Selection to new song. The split choice By repeats is now Between repeat signs (from lane f group 4 on).
- Space, Undo and Redo work wherever the keyboard stands in the Editor. A held key acts once. Only questions that remove something have a red button, and No brings the tool window back.
- Chord to arpeggio has Gate and Octaves and starts with 1/8 notes. The Time signature box lists the last five. Go to with a name goes on to the next section of that name.
- Loop these bars switches Loop on, Clear the loop switches it off. A very short selection plays once. Keep note no longer stops the music.
- Choosing another track, speed, bar or Loop no longer cuts off the music or a recording.
- Percent bars show their notes faintly in the piano roll. A held note stays selected as a whole after a tool. Fold says when it hides a moved note.
- A save cut off by a power cut is finished at the next start. A backup copy that does not open is kept aside. Save offers another place when the folder is gone.
- Dropped songs open with a wrong ending too. Zips, Power Tab, MuseScore and sound files get a sentence that says what to do.
- Of identical songs the saved one stays. Two PCs can save into one folder. Sections without a name get a free letter.
- Guitar Pro 5 songs keep the words of tempo changes and their beam groups. A drum roll or trill under a fermata keeps its speed.
- The results search finds part numbers and file names. The waiting time at a question is no run time. Save as preset stands in the three-dot menu.
- A sound bank can be chosen with Windows' sound too, because Export as audio uses it.
- Root lists name a black key both ways, such as A#/Bb.
- A short note leaves rests that show the beats. Turns and mordents play the notes of the key. A crescendo cut into parts goes on where it stands in the song.
- A new note in the piano roll is as loud as the last note you touched. Another track chosen there keeps the place on screen. Note names follow the key.
- On a track with a written pitch, a screen reader and Details name the note of the staff too. Entered notes and rests are spoken.
- Songs deleted on a phone, a Mac or Linux are no longer read. A Preview says what is only planned. A run names bars with too many notes.
- Export says when the files land in your songs folder. PNG pages carry their resolution. Parts print the same track names as the full score.
- Bars per line now reaches every track of a Guitar Pro file. Tab no longer changes the bars in Print and Export.
- A sound file or microphone that another program uses is named as such. The open song stops while the next one is read. The songs list is read again when you come back.
- Colours and parts no longer end up on another track when a track change is not saved.
- Two full bars in Half time need two empty bars.`],
]);
edit(dir + '/MEMORY.md', [[/\([\d,]+ of 1,865 joined, app main pushed at [\d,]+ on 12-27 \d\d:\d\d\)/g, `(${joined} of 1,865 joined, app main pushed at ${pushed} on 12-27 ${time})`]]);
edit(dir + '/scoreshaper-state.md', [
  [/[\d,]+ of 1,865 fix tasks joined, app main pushed at [\d,]+ on 2026-12-27 \d\d:\d\d/g, `${joined} of 1,865 fix tasks joined, app main pushed at ${pushed} on 2026-12-27 ${time}`],
  [/State 2026-12-27 \d\d:\d\d:/g, `State 2026-12-27 ${time}:`],
  [/[\d,]+ of 1,865 fix tasks joint-tested and pushed \(app main [^)]*\)\./g, `${pushed} of 1,865 fix tasks joint-tested and pushed (app main ${head}; ${test}).`],
]);
console.log('ok');
