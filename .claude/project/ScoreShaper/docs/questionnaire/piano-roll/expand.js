// Piano-roll questions: turns capability rows (features-*.js) and general groups (general.js) into questions.
// Shared by index.html (browser) and build.mjs (node, through a fake window), so both count the same questions.
//
// Capability row: [name, midiSketchName, what, flags, how, key, plan, gp, options, hint]
//   flags: e edits notes, c creates notes, p changes pitch, t changes timing or length, b pitch curves (bends, LFO),
//          s acts on the selected notes, a a command you run, m a tool you pick, g a mouse gesture, d has a settings
//          window, o a preference, v drawn on screen, x can touch many notes at once, k is itself a key or keyboard thing
//   plan: build Y/N/L (yes, no, later) + stage A/B/C, e.g. "YA"
//   gp:   what a Guitar Pro save does with the result: s stored, r rounded with the usual warning, m MIDI-only, - none
//   options: [[label, default, "other|choices"], ...] for capabilities with settings
// General question: [multi, question, "*recommended|other|...", hint]  ("*" marks the recommendation)
(function (root) {
  "use strict";

  const STAGES = ["Stage 1: the piano roll's first release (draw, edit, play)", "Stage 2: the next update", "Stage 3: a later update"];
  const BUILD = ["Yes", "No", "Later, after the piano roll's first release"];

  function parseRow(areaId, index, row) {
    const [name, ms, what, flags, how, key, plan, gp, opts, hint] = row;
    const stage = String(plan || "")[1];
    return {
      id: areaId + String(index + 1).padStart(2, "0"),
      name, ms: ms || "", what, flags: flags || "", how: how || "", key: key || "",
      // A "no" row (N-) gets stage 3 as its fallback, in case the owner turns it into a yes.
      build: (plan || "YA")[0], stage: "ABC".includes(stage) && stage ? stage : "C", gp: gp || "-", opts: opts || [], hint: hint || "",
    };
  }

  const has = (r, letters) => [...letters].some((letter) => r.flags.includes(letter));
  const all = (r, letters) => [...letters].every((letter) => r.flags.includes(letter));

  // One template = [code, applies(row), make(row) -> [question, options, recommendedIndex, hint?, multi?]]
  const TEMPLATES = [
    ["build", () => true, (r) => [`Build "${r.name}" into the piano roll?`, BUILD, { Y: 0, N: 1, L: 2 }[r.build], r.hint]],
    ["stage", () => true, (r) => [`If "${r.name}" is built, in which stage?`, STAGES, { A: 0, B: 1, C: 2 }[r.stage]]],
    ["name", (r) => r.ms && r.ms !== r.name, (r) => [`Name of "${r.name}" in ScoreShaper's menus?`, [`"${r.name}" (plain words, ScoreShaper style)`, `"${r.ms}" (MIDISketch's name)`, "Another name (note it)"], 0]],
    ["where", (r) => has(r, "adm") && !has(r, "o"), (r) => r.flags.includes("m")
      ? [`Where do you pick the "${r.name}" tool?`, ["Tool buttons above the piano roll", "Its key", "Piano-roll right-click menu", "Tools menu"], [0, 1], "", true]
      : [`Where can you run "${r.name}"?`, ["Piano-roll right-click menu", "Tools menu and Find a tool (Ctrl+Q)", "A button above the piano roll", "Only by its key"], [0, 1], "", true]],
    ["key", (r) => has(r, "adm") && !has(r, "o"), (r) => r.key
      ? [`Key for "${r.name}" while the piano roll has focus?`, [r.key, "No key (menus and Find a tool only)", "Another key (note it)"], 0, `MIDISketch: ${r.how}`]
      : [`Key for "${r.name}" while the piano roll has focus?`, ["No key (menus and Find a tool only)", "Give it a key (note which)"], 0, r.how ? `MIDISketch: ${r.how}` : ""]],
    ["repeat", (r) => has(r, "ad") && has(r, "e"), (r) => [`Should "Repeat Last Tool" repeat "${r.name}"?`, ["Yes, with the same settings", "No"], 0]],
    ["undo", (r) => has(r, "e"), (r) => [`Undo for "${r.name}"?`, ["One undo step for the whole change (a whole drag counts as one)", "One undo step per note changed"], 0]],
    ["live", (r) => all(r, "de"), (r) => [`Should "${r.name}" show its change live while its settings are open (Cancel puts everything back)?`, ["Yes, like ScoreShaper's other tools", "No, change only on OK"], 0]],
    ["multi", (r) => all(r, "se"), (r) => [`With several notes selected, "${r.name}" changes...`, ["Every selected note", "Only the note under the mouse or cursor"], 0]],
    ["none", (r) => all(r, "sa"), (r) => [`With nothing selected, "${r.name}" should...`, ["Do nothing and say \"Select notes first\"", "Work on the whole active track", "Work on the notes in view"], 0]],
    ["tracks", (r) => all(r, "ea"), (r) => [`Across tracks, "${r.name}" changes...`, ["Only the active track", "Selected notes on every visible track"], 0]],
    ["gp", (r) => r.gp === "r" || r.gp === "m", (r) => r.gp === "r"
      ? [`After a Guitar Pro (.gp) save and reopen, "${r.name}"'s result should...`, ["Be rounded to the nearest thing Guitar Pro stores, with the usual one warning", "Be dropped from .gp saves (exact only in MIDI saves), with the warning", "Not be allowed on songs that came from a .gp file"], 0]
      : [`After a Guitar Pro (.gp) save and reopen, "${r.name}"'s result should...`, ["Be gone: kept only in MIDI saves, and the .gp save warns once as now", "Be turned into the nearest thing Guitar Pro stores, where there is one", "Not be allowed on songs that came from a .gp file"], 0]],
    ["mid", (r) => r.gp === "r" || r.gp === "m", (r) => [`Should a MIDI (.mid) save keep "${r.name}"'s result exactly?`, ["Yes, exactly", "No, round it as a .gp save does"], 0]],
    ["shows", (r) => all(r, "be"), (r) => [`How should "${r.name}" show on the staff and tab?`, ["As a bend or vibrato mark on the note", "Not at all (sound only)"], 0]],
    ["bar", (r) => all(r, "te"), (r) => [`If "${r.name}" makes a note cross a bar line, it should...`, ["Split it into tied notes, as the staff needs", "Refuse the change and say why"], 0]],
    ["odd", (r) => all(r, "te"), (r) => [`If "${r.name}" makes a length that written notes cannot show, it should...`, ["Keep the exact length for playback and write the nearest note value", "Write it with tuplets and ties", "Refuse the change"], 0]],
    ["overlap", (r) => r.flags.includes("e") && has(r, "ct"), (r) => [`If "${r.name}" makes two notes of the same pitch overlap, it should...`, ["Shorten the earlier note", "Allow the overlap (it sounds once)", "Refuse the change"], 0]],
    ["vel", (r) => r.flags.includes("c"), (r) => [`Velocity of notes made by "${r.name}"?`, ["The velocity of the last note you touched", "Always 80", "The track's current dynamic"], 0]],
    ["unplay", (r) => all(r, "pe"), (r) => [`On a guitar track, if "${r.name}" puts a note where no string can play it...`, ["Refuse the change and name the note", "Allow it and mark the note red, as out-of-range notes are now", "Move it by octaves until it fits"], 0]],
    ["string", (r) => r.flags.includes("e") && has(r, "cp"), (r) => [`On a guitar track, which string does a note made or moved by "${r.name}" get?`, ["The lowest fret that fits, near the notes around it", "Its old string when the new pitch fits there, else the nearest fret", "Always the lowest fret"], r.flags.includes("c") ? 0 : 1]],
    ["drums", (r) => r.flags.includes("e"), (r) => [`On a drum track, "${r.name}" should...`, ["Work the same, one row per drum sound", "Be greyed out"], has(r, "bp") ? 1 : 0]],
    ["scale", (r) => all(r, "pe"), (r) => [`With Scale Lock on, should "${r.name}" keep notes in the scale?`, ["Yes", "No"], 0]],
    ["snap", (r) => all(r, "tg"), (r) => [`Should "${r.name}" follow the snap grid?`, ["Yes; hold Alt to place freely", "Always snap", "Never snap"], 0]],
    ["sound", (r) => r.flags.includes("e") && has(r, "cp"), (r) => [`Should "${r.name}" sound the notes it makes or changes?`, ["Yes, when \"Hear entered notes\" is on", "Always", "Never"], 0]],
    ["play", (r) => has(r, "ea"), (r) => [`While the song plays, "${r.name}" should...`, ["Work; playback picks up the change at once", "Be greyed out until playback stops"], 0]],
    ["mouse", (r) => r.flags.includes("g") && r.how, (r) => [`Mouse gesture for "${r.name}"?`, [`As in MIDISketch: ${r.how}`, "No mouse gesture: keys and menus only", "Another gesture (note it)"], 0]],
    ["nomouse", (r) => r.flags.includes("g") && !has(r, "ak"), (r) => [`Can "${r.name}" also be done without a mouse?`, ["Yes, by a key or a menu item", "No, mouse only"], 0]],
    ["status", (r) => has(r, "mg"), (r) => [`Show a one-line hint at the bottom of the piano roll while using "${r.name}"?`, ["Yes", "No"], 0]],
    ["tip", (r) => has(r, "amd"), (r) => [`Tooltip for "${r.name}"?`, ["Yes: name, key and one line of help", "No tooltip"], 0]],
    ["reader", (r) => has(r, "amdo"), (r) => [`Should "${r.name}" be reachable by Tab focus and read out by screen readers?`, ["Yes, like the rest of ScoreShaper", "No"], 0]],
    ["remember", (r) => r.flags.includes("d"), (r) => [`Should "${r.name}"'s settings be remembered after closing ScoreShaper?`, ["Yes, like other tool settings", "No, back to the defaults each run"], 0]],
    ["setwhere", (r) => r.flags.includes("o"), (r) => [`Where is "${r.name}" set?`, ["Settings page, Editor section", "The piano roll's own View menu", "Both"], 0]],
    ["colour", (r) => r.flags.includes("v"), (r) => [`Colours of "${r.name}"?`, ["Follow ScoreShaper's light or dark look, like the score cursor", "Fixed colours"], 0]],
    ["contrast", (r) => r.flags.includes("v"), (r) => [`In Windows high-contrast mode, "${r.name}" should...`, ["Use the high-contrast colours, as the score does now", "Be hidden"], 0]],
    ["speed", (r) => has(r, "egm"), (r) => [`How fast must "${r.name}" answer a click or key?`, ["Within 50 ms (the Editor's speed budget)", "Within 100 ms", "No limit"], 0]],
    ["large", (r) => r.flags.includes("x"), (r) => [`With more than 2,000 notes selected, "${r.name}" should...`, ["Still run, with a wait cursor", "Ask first", "Refuse and say why"], 0]],
    ["like", (r) => !!r.how, (r) => [`How closely should "${r.name}" copy MIDISketch?`, ["Same idea, shaped to ScoreShaper's menus, words and keys", "As close to MIDISketch as possible", "Only the idea; design it fresh"], 0]],
    ["order", () => true, (r) => [`Within its stage, when should "${r.name}" be built?`, ["Early: other parts build on it", "In the middle", "Last in its stage"], r.flags.includes("o") ? 1 : has(r, "mc") ? 0 : 1]],
    ["group", (r) => has(r, "ad") && !has(r, "o"), (r) => [`In which Tools-menu group should "${r.name}" sit?`, ["Pitch", "Rhythm and timing", "Edit", "Selection", "View"], r.flags.includes("b") || r.flags.includes("p") ? 0 : r.flags.includes("t") ? 1 : r.flags.includes("e") ? 2 : r.flags.includes("s") ? 3 : 4]],
    ["split", (r) => has(r, "am"), (r) => [`With the score and the piano roll shown together, "${r.name}" works in...`, ["The piano roll only", "Both views (the score's selection counts too)"], r.flags.includes("m") ? 0 : 1]],
    ["cursor", (r) => all(r, "ea"), (r) => [`After "${r.name}", where does the Editor's cursor go?`, ["It stays where it was", "To the first changed note"], 0]],
    ["after", (r) => all(r, "ea"), (r) => [`After "${r.name}", which notes are selected?`, ["The changed or new notes", "The same notes as before", "None"], r.flags.includes("c") ? 0 : 1]],
    ["timesel", (r) => all(r, "as") && r.flags.includes("e"), (r) => [`When a time selection exists in the ruler, "${r.name}" works on...`, ["The selected notes, wherever they are", "Only the selected notes inside the time selection"], 0]],
    ["ties", (r) => r.flags.includes("e") && has(r, "pt"), (r) => [`How should "${r.name}" treat notes tied across beats or bars?`, ["The whole tied chain counts as one note", "Only the part you touched changes"], 0]],
    ["chord", (r) => all(r, "te"), (r) => [`How should "${r.name}" treat chord notes that start together?`, ["Each note on its own, as you selected it", "The whole chord moves together"], 0]],
    ["voice", (r) => r.flags.includes("e"), (r) => [`If the track has a second voice, "${r.name}" works on...`, ["The voice being edited in the Editor", "Both voices"], 0]],
    ["capo", (r) => all(r, "pe"), (r) => [`On a guitar track with a capo, "${r.name}" uses...`, ["Sounding pitches (capo included), as the roll's rows show", "Written fret pitches"], 0]],
    ["spell", (r) => all(r, "pe"), (r) => [`How are notes made or moved by "${r.name}" spelled (C# or Db)?`, ["By the song's key signature", "Always with sharps", "Always with flats"], 0]],
    ["words", (r) => r.ms && r.ms !== r.name && has(r, "adm"), (r) => [`Should Find a tool (Ctrl+Q) also find "${r.name}" by MIDISketch's name "${r.ms}"?`, ["Yes", "No, only by its own name"], 0]],
    ["ondefault", (r) => r.flags.includes("o") && r.opts.length === 0, (r) => [`Is "${r.name}" on when the piano roll is first opened?`, ["On", "Off"], r.build === "Y" ? 0 : 1]],
    ["persong", (r) => r.flags.includes("o"), (r) => [`Does "${r.name}" apply to all songs, or is it kept per song?`, ["All songs: one setting", "Kept per song"], 0]],
    ["skip", (r) => all(r, "ea"), (r) => [`When "${r.name}" cannot change some notes (tuplets, grace notes, notes no string can play), it should...`, ["Change the rest and name what it skipped, as ScoreShaper's tools do now", "Refuse the whole change and say why"], 0]],
    ["hearset", (r) => all(r, "de"), (r) => [`While "${r.name}"'s settings are open, should you hear the change?`, ["Only when you press Play in the settings window", "Yes, the changed bar plays after every change"], 0]],
    ["repeat2", (r) => r.flags.includes("e"), (r) => [`If "${r.name}" changes a bar inside a repeat, then...`, ["The written bar changes, so every pass of the repeat plays the change", "Ask first, because every pass will change"], 0]],
    ["touch", (r) => r.flags.includes("g"), (r) => [`On a touchscreen, "${r.name}" should...`, ["Work with a finger or pen like the mouse", "Not be offered (mouse only)"], 0]],
    ["news", (r) => r.build !== "N", (r) => [`Mention "${r.name}" when it ships?`, ["In the changelog only", "In the changelog and the store page's feature list", "Not mentioned"], r.stage === "A" && has(r, "md") ? 1 : 0]],
    ["demo", () => true, (r) => [`In the Demo edition, "${r.name}" should...`, ["Work fully (the Demo only blocks saving, as now)", "Be locked with a \"Full version\" note"], 0]],
    ["tests", (r) => has(r, "ead"), (r) => r.gp === "r" || r.gp === "m"
      ? [`Tests for "${r.name}"?`, ["Rule tests, one exact-undo check and a save-and-reopen check", "Rule tests and one exact-undo check"], 0]
      : [`Tests for "${r.name}"?`, ["Rule tests and one exact-undo check", "Rule tests, one exact-undo check and a save-and-reopen check"], r.flags.includes("e") ? 1 : 0]],
    ["guide", () => true, (r) => [`Guide entry for "${r.name}"?`, ["One line in the guide's piano-roll chapter, with its key", "A short paragraph", "None"], 0]],
  ];

  function makeQuestion(id, group, cap, made) {
    const [text, labels, rec, hint, multi] = made;
    const recList = Array.isArray(rec) ? rec : [rec];
    return {
      id, g: group, cap: cap ? cap.id : null, multi: !!multi, q: text, hint: hint || "",
      opts: labels.map((t, k) => ({ t, rec: recList.includes(k) })), rec: recList,
      dep: cap && !id.endsWith(".build") ? cap.id + ".build" : null,
    };
  }

  function capabilityQuestions(cap, group) {
    const list = [];
    for (const [code, applies, make] of TEMPLATES) {
      if (applies(cap)) list.push(makeQuestion(`${cap.id}.${code}`, group, cap, make(cap)));
    }
    cap.opts.forEach(([label, def, others], index) => {
      const n = index + 1;
      if (cap.flags.includes("d")) {
        list.push(makeQuestion(`${cap.id}.o${n}`, group, cap, [`Keep the "${label}" setting in "${cap.name}"?`, ["Yes", "No, always use the default"], 0]));
      }
      const choices = [def, ...String(others || "").split("|").filter(Boolean)];
      if (choices.length < 2) choices.push("Another value (note it)");
      list.push(makeQuestion(`${cap.id}.d${n}`, group, cap, [`Default "${label}" for "${cap.name}"?`, choices, 0]));
    });
    return list;
  }

  function parseGeneral(text) {
    const opts = text.split("|").map((t) => ({ t: t.replace(/^\*/, ""), rec: t[0] === "*" }));
    return { opts, rec: opts.map((o, k) => (o.rec ? k : -1)).filter((k) => k >= 0) };
  }

  // Returns { groups: [{ id, title, kind, caps|qs }], all: [question] }
  function expand(areas, general) {
    const groups = [];
    const all = [];
    for (const [gid, title, qs] of general || []) {
      const list = qs.map(([multi, q, options, hint], i) => {
        const { opts, rec } = parseGeneral(options);
        return { id: `${gid}${i + 1}`, g: gid, cap: null, multi: !!multi, q, hint: hint || "", opts, rec, dep: null };
      });
      groups.push({ id: gid, title, kind: "general", qs: list });
      all.push(...list);
    }
    // A later file may add rows to an area named earlier: its rows go after the area's first rows, so ids stay stable.
    const merged = [];
    for (const [areaId, title, rows] of areas || []) {
      const known = merged.find((area) => area[0] === areaId);
      if (known) known[2] = known[2].concat(rows);
      else merged.push([areaId, title, rows.slice()]);
    }
    for (const [areaId, title, rows] of merged) {
      const caps = rows.map((row, i) => {
        const cap = parseRow(areaId, i, row);
        cap.qs = capabilityQuestions(cap, areaId);
        all.push(...cap.qs);
        return cap;
      });
      groups.push({ id: areaId, title, kind: "area", caps });
    }
    return { groups, all };
  }

  root.PRQ = { expand, parseRow, TEMPLATES };
})(typeof window !== "undefined" ? window : globalThis);
