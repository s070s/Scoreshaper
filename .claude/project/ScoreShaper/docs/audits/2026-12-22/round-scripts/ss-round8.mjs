// Adds the cut of round 8 (reviews J01-J10, users[].eighth) to lanes.json. Run from the audit folder.
import fs from "node:fs";

const file = "lanes.json";
const plan = JSON.parse(fs.readFileSync(file, "utf8"));

const REAL = "The app repo's `input` folder holds 1,162 real Guitar Pro songs (201 .gp, 82 .gpx, 879 older; a .gp file is a zip with Content/score.gpif, for the older formats write a small reader for what you need, in the temp folder).";
const KNOWN = "This look starts from the known list, so rule 1 of `Round 2 and later` does not hold for you.";

const repairs = (id, taskLanes, words) => ({
  id, taskLanes, title: `The planned repairs of the medium findings: ${words}`,
  journey: `${KNOWN} \`node fixes.mjs ${id}\` prints your list: every medium finding of these parts with its proof, its planned fix and the hints its task already has. Read each fix against the code of today, all of them, none skipped: does it really remove the cause in every case the finding names; does it break something that works now (undo, save and reopen, another caller of the same method, a test that pins the behaviour, an owner's decision, a promise of the guide); do two fixes of your list want opposite things in the same method or the same sentence; is a step missing without which a builder would have to guess? Only a fix that would not work, would do harm or cannot be built as written is a finding, not one that could be nicer. Name the known id in the title, give the case with real values, and in \`fix\` the exact words the task needs instead or in addition. Its severity is that of the harm which would stay or be done.`,
});

plan.reviews = [
  repairs("J01", ["C01", "C16", "FIRST"], "reading songs, release"),
  repairs("J02", ["C02", "C04"], "batch run, sheets and exports"),
  repairs("J03", ["C05", "C07"], "Editor notes, rhythm, techniques, texts"),
  repairs("J04", ["C03", "C06"], "music rules, Editor bars, tracks, tunings, drums"),
  repairs("J05", ["C08", "C09", "C18"], "Editor screen, save, undo, clipboard, tools, windows"),
  repairs("J06", ["C10", "C11", "C13"], "piano roll and view models"),
  repairs("J07", ["C12", "C14", "C15", "C17"], "sound, drawn views, settings and texts, Start and Library"),
  {
    id: "J08", title: "All repairs of one file together",
    journey: `${KNOWN} Read kept.json with task-map.json and links.json with a small script: list the source files by how many findings (all severities) name them in their fix or proof, and take the twenty with the most. For each file put all its planned fixes side by side, method by method, in the order in which the tasks run (tracking.execution_order of the task files in ScoreShaper/tasks, and their depends_on). Which two fixes want opposite things, rewrite the same lines without knowing of each other, need the other one first though the order is the wrong way round, or build the same helper twice under two names? A finding is only a clash that would make a builder do wrong or lose an earlier repair; name both ids, the method and the exact words for the task that must change.`,
  },
  {
    id: "J09", title: "The tasks as the builder reads them",
    journey: `${KNOWN} Take sixty fix tasks evenly spread over the SS-QB, SS-QB5, SS-QB6 and SS-QB7 task files in ScoreShaper/tasks (every n-th leaf task by execution_order, all severities) and read each as somebody who has only this file and the app repo: is it clear what is wrong, where, what must be built, which words the user will see and how it is proven; do the named files, methods, tests and guide places exist today; does the test command find a class; is a decision left open; do the hints agree with the fix? A finding is a place where the builder would have to guess or would build the wrong thing: name the task and the finding, and give the exact words that are missing or wrong. If one kind of mistake shows up often, find all tasks that have it with a script and report it once with the full list.`,
  },
  {
    id: "J10", title: "The app after all repairs, for somebody who has used 2.10.0 for months",
    journey: `${KNOWN} Read titles.tsv and the fixes of every critical, high and medium finding for what they change for a person with years of files: settings.json and the lists beside it, presets, own keys, kits, templates, riff library, catalogue, songs saved by 2.10.0, result folders that a second run goes over, colours, recovery copies, the command line in somebody's script, the watch folder, the Audio Add-on of 2.10.0. Where would the repaired version read an old file wrongly, lose or silently change something old, make everything again that was done, or do something else on the same click without a word in the changelog? A finding is a missing step for old data or a missing word to the user; name the known id and the exact words for its task.`,
  },
];

const jobs = {
  U01: "Four weeks with the app after a guitar lesson: play these songs along at half speed, change the tuning because the own guitar has only standard strings, find the chords of the refrain and learn them with the boxes, tune the guitar, set the click and the count-in, mark what is learned, write the own little riff of eight bars at the end of one song, hear it, and show the teacher a sheet of it.",
  U02: "A tour set of these songs: everything in one tuning and in the order of the evening, a copy without the lead guitar for playing at home, a list with length, tempo and tuning for the crew, two presets run one after the other over the same folder, one song replaced by a better version on the last day, and the whole thing once more by the command line from a script.",
  U03: "An exam book of these songs: the same look on every page, title, composer and rights, bar numbers, only the notes for some and only the tab for others, finger numbers, a level for each piece, chosen bars as exercises with their own names, exchange with a colleague who has only MuseScore, and a second edition half a year later with three corrections.",
  U04: "Work on one song together with a friend who has Guitar Pro 8, five times back and forth: each opens, changes and saves the file; every kind of mark in these songs is touched once (changed, copied to another bar, taken off, undone), a guitar solo of sixteen bars is typed from the page of another song, and at the end the file is compared with the start.",
  U05: "A duo from a rock song: make a piano part for two hands out of the two guitars and the bass, a simpler drum part out of the full one, move the singer's melody to the right hand, set the pedal, thin out chords that a hand cannot reach, give both players a sheet with cues, practise with one of them muted, and take over the drum part as a groove into two other songs.",
  U06: "One gig without changing the instrument: bring all of these songs onto one 8-string guitar and one 5-string bass, choose for every riff between same pitch and same shape, repair what lies above the neck, below the lowest string or out of reach, keep open strings where they ring, double the bass an octave lower, set a capo song beside a dropped one, and check every change by ear and by the numbers.",
  U07: "A remix: take one of these songs apart in the piano roll, double the tempo of the drums, build a half-time part, cut and repeat a bar as a stutter, shift single hits by milliseconds, draw a loudness curve over eight bars, swap drum sounds, send eight bars as MIDI to another program and bring its answer back, and export the parts so that they all begin and end together.",
  U08: "Correct old tabs of these songs against the record: the whole song stands one eighth too late, one part is written in half time, a 7/8 riff is written in 4/4, swing is written as triplets, two bars are missing and one is there twice, the solo is an octave too low, names of parts and chords are wrong; repair all of it with the tools for whole stretches, not note by note, and check nothing else has moved.",
  U09: "Arrange by ear and keyboard: take a full band song, find out by speech who plays when, make a version for one guitar and voice (choose tracks, join two guitars into one, take out what cannot be reached, write chord names and lyrics), set the mixer for practice, start a batch run over a small folder with a preset, read the result page and the library by speech alone, and find yesterday's song again.",
  U10: "Write and publish own Greek songs on the old laptop: Greek title, lyrics with accents under the notes, Greek names of tracks and parts, chords in English and German letters, a riff copied from one of these songs, a power cut in the middle of saving, decimal commas everywhere, prints and PDF with Greek letters, MusicXML, MIDI and text tab for friends with other programs, a folder synced by OneDrive on two computers at once.",
};

const TOTAL = 1162;
const SHIFT = 97;
for (const user of plan.users) {
  const places = user.seventh.match(/at the places ([\d, ]+) \(/)[1].split(",").map(Number);
  const next = places.map((place) => ((place + SHIFT - 1) % TOTAL) + 1).join(", ");
  user.eighth = `With other real songs: sort the relative paths of all files in the app repo's \`input\` folder by name and take the ones at the places ${next}. ${REAL} Read what is in them and use these real values in every step. ${jobs[user.id]} Whenever a step goes wrong or is refused with these songs, count over the whole folder how many songs it would hit.`;
}

fs.writeFileSync(file, `${JSON.stringify(plan, null, 1)}\n`);
const all = plan.users.flatMap((user) => ["sixth", "seventh", "eighth"].flatMap((round) => user[round].match(/at the places ([\d, ]+)/)[1].split(",").map((place) => place.trim()).filter(Boolean)));
console.log(plan.reviews.length, "reviews;", plan.users.filter((user) => user.eighth).length, "users; songs", all.length, "different", new Set(all).size);
