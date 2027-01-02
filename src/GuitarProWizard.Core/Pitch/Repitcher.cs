using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// Transposes and retunes a whole song in place (spec "Pitch"). Every pitched note moves by the plan's semitones;
/// retuned staves get their new tuning with every note still sounding the same. Drum tracks never change.
/// Guitar and bass notes get new strings and frets (see StringPlacer); piano-style notes get a new written pitch.
/// Chord names, chord diagrams and key signatures move along; forced sharps or flats are cleared, because the old
/// spelling no longer fits. A note that cannot be placed stops the change with a PitchException; every staff is
/// planned before anything changes, so a song that fails is left exactly as it was.
/// </summary>
public static class Repitcher
{
    /// <summary>Changes the song and returns warnings (for example chord diagrams that no longer fit).</summary>
    public static List<string> Apply(Score score, PitchPlan plan)
    {
        var warnings = new List<string>();
        if (!plan.ChangesAnything)
        {
            return warnings;
        }

        // Staves may share chord objects; each chord moves once.
        var movedChords = new HashSet<Chord>();
        var chordSpellings = ChordSpellings(score, plan);
        var unreadNames = new List<string>();
        var changes = new List<Action>();
        var shownNames = ShownTrackNames.Of(score);
        for (int trackIndex = 0; trackIndex < score.Tracks.Count; trackIndex++)
        {
            var track = score.Tracks[trackIndex];
            if (track.IsPercussion || plan.UnsavedTracks.Contains(trackIndex))
            {
                continue;
            }

            foreach (var (staff, staffIndex) in track.Staves.Select((staff, index) => (staff, index)).Where(entry => !entry.staff.IsPercussion))
            {
                var newTuning = plan.NewTunings.GetValueOrDefault((trackIndex, staffIndex));
                var change = PlanStaff(staff, shownNames[trackIndex], plan, newTuning, new ChordMoves(movedChords, chordSpellings, unreadNames), warnings);
                if (change != null)
                {
                    changes.Add(change);
                }
            }
        }

        // Every note fits, so now the song changes.
        var reaches = score.Tracks.Where((track, index) => !track.IsPercussion && !plan.UnsavedTracks.Contains(index)).Select(ChordReach.Before).ToList();
        changes.ForEach(change => change());
        warnings.AddRange(reaches.Select(reach => reach.Sentence()).Where(sentence => sentence.Length > 0));
        string notMoved = ChordNames.NotMovedSentence(unreadNames);
        if (notMoved.Length > 0)
        {
            warnings.Add(notMoved);
        }

        if (plan.ChangesNoteNames)
        {
            MoveKeySignatures(score, plan);
        }

        return warnings;
    }

    /// <summary>
    /// The highest fret a note may use on this staff: fret 24 minus the capo, or the highest fret the song already
    /// uses there, if that is higher.
    /// </summary>
    public static int FretLimit(Staff staff)
    {
        int highestUsed = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Notes).Where(note => note.IsStringed && !note.IsDead)
            .Select(note => (int)note.Fret).DefaultIfEmpty(0).Max();
        return Math.Max(MusicLimits.HighestFret - (int)staff.Capo, highestUsed);
    }

    /// <summary>The change of one staff, ready to run; null when the staff stays as it is. Throws when a note does not fit.</summary>
    private static Action? PlanStaff(
        Staff staff, string trackName, PitchPlan plan, NewTuning? newTuning, ChordMoves chords, List<string> warnings)
    {
        int[] oldLowToHigh = staff.IsStringed ? Tunings.LowToHigh(staff) : [];

        // A tuning only fits a staff with the same number of strings.
        bool retunes = newTuning != null && staff.IsStringed && newTuning.LowToHigh.Length == oldLowToHigh.Length;
        int[] newLowToHigh = retunes ? newTuning!.LowToHigh : oldLowToHigh;
        bool changesStaff = plan.Semitones != 0 || !newLowToHigh.SequenceEqual(oldLowToHigh);
        if (!changesStaff)
        {
            return null;
        }

        var changeNotes = staff.IsStringed
            ? PlanStringedStaff(staff, trackName, plan, retunes ? newTuning : null, newLowToHigh, warnings)
            : PlanPianoStaff(staff, trackName, plan.Semitones);
        return () =>
        {
            changeNotes();
            MoveChords(staff, trackName, oldLowToHigh, newLowToHigh, plan, chords, warnings);
            if (plan.ChangesNoteNames)
            {
                ClearForcedAccidentals(staff);
            }
        };
    }

    // ----- Guitar and bass -----

    private static Action PlanStringedStaff(Staff staff, string trackName, PitchPlan plan, NewTuning? newTuning, int[] newLowToHigh, List<string> warnings)
    {
        int capo = (int)staff.Capo;
        int[] newOpenPitches = newLowToHigh.Select(pitch => pitch + capo).ToArray();
        var placer = new StringPlacer(staff, trackName, plan.Semitones, newOpenPitches, FretLimit(staff));
        var placements = placer.PlaceAll();
        // Notes that fit on no string have a name and octave only, and move by those.
        var moveNamedNotes = PlanPianoStaff(staff, trackName, plan.Semitones);
        // Read before the notes move.
        string harmonics = StringPlacer.ArtificialHarmonicsSentence(placements);
        return () =>
        {
            moveNamedNotes();
            if (harmonics.Length > 0)
            {
                warnings.Add($"Track \"{trackName}\": {harmonics}");
            }

            string lost = ApplyPlacements(staff, placements, plan.Semitones).Sentence();
            if (lost.Length > 0)
            {
                warnings.Add($"Track \"{trackName}\": {lost}");
            }

            if (newTuning != null)
            {
                var highToLow = newLowToHigh.Reverse().Select(pitch => (double)pitch).ToList();
                staff.StringTuning = new Tuning(newTuning.Name, highToLow, newTuning.Name == "Standard");
            }
        };
    }

    /// <summary>Notes are taken out and put back per beat, because a beat looks its notes up by string.</summary>
    internal static HandLosses ApplyPlacements(Staff staff, Dictionary<Note, Placement> placements, int semitones, int stringShift = 0) =>
        ApplyPlacements(staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats), placements, semitones, stringShift);

    /// <param name="trillShift">How far the stored second note of a trill moves.</param>
    /// <returns>The barre lines and finger numbers taken off; <paramref name="losses"/> when one is given, so several calls add up.</returns>
    internal static HandLosses ApplyPlacements(IEnumerable<Beat> beats, Dictionary<Note, Placement> placements, int trillShift, int stringShift = 0, HandLosses? losses = null)
    {
        losses ??= new HandLosses();
        foreach (var beat in beats)
        {
            var notes = beat.Notes.ToList();
            if (!notes.Any(placements.ContainsKey))
            {
                continue;
            }

            var before = BarreLine.PlacesOf(beat);
            notes.ForEach(beat.RemoveNote);
            foreach (var note in notes)
            {
                if (placements.TryGetValue(note, out Placement? placement))
                {
                    StaffPitch.ShiftTrill(note, trillShift);
                    note.String = placement.String;
                    note.Fret = placement.Fret;
                    note.HarmonicType = placement.HarmonicType;
                    note.HarmonicValue = placement.HarmonicValue;
                }

                beat.AddNote(note);
            }

            losses.Follow(beat, before, stringShift);
        }

        return losses;
    }

    // ----- Piano-style staves (no strings) -----

    private static Action PlanPianoStaff(Staff staff, string trackName, int semitones)
    {
        var moves = new List<(Note Note, int Written)>();
        foreach (var bar in staff.Bars)
        {
            foreach (var note in bar.Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Where(note => note.IsPiano))
            {
                // A tied note sounds at its tie's first note, so it gets that note's new pitch.
                var source = MusicReader.TieStart(note).IsPiano ? MusicReader.TieStart(note) : note;
                int written = (int)source.Octave * MusicLimits.SemitonesPerOctave + (int)source.Tone + semitones;
                if (written < MusicLimits.LowestMidiNumber || written > MusicLimits.HighestMidiNumber)
                {
                    throw new PitchException($"Bar {bar.Index + 1}, track \"{trackName}\": a note would go higher or lower than a MIDI file can hold (notes go from 0 to 127).");
                }

                moves.Add((note, written));
            }
        }

        return () =>
        {
            foreach (var (note, written) in moves)
            {
                note.Octave = written / MusicLimits.SemitonesPerOctave;
                note.Tone = written % MusicLimits.SemitonesPerOctave;
                StaffPitch.ShiftTrill(note, semitones);
            }
        };
    }

    private static void ClearForcedAccidentals(Staff staff)
    {
        var notes = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);
        foreach (var note in notes)
        {
            note.AccidentalMode = NoteAccidentalMode.Default;
        }
    }

    // ----- Chords -----

    /// <summary>
    /// Chord names move by the semitones. Chord diagrams keep their shape on each string:
    /// fret + semitones + (old string pitch − new string pitch). Hidden diagrams move too, as they can be shown again. A diagram that no longer fits
    /// between fret 0 and 24 loses its frets (its name stays), so no old shape is left under the new name; a warning says so when it was shown.
    /// </summary>
    private static void MoveChords(
        Staff staff, string trackName, int[] oldLowToHigh, int[] newLowToHigh, PitchPlan plan, ChordMoves chords,
        List<string> warnings)
    {
        if (staff.Chords == null)
        {
            return;
        }

        foreach (var chord in staff.Chords.Select(pair => pair.Value).Where(chords.Moved.Add))
        {
            if (plan.ChangesNoteNames)
            {
                // A move by whole octaves leaves every name right.
                if (plan.Semitones % MusicLimits.SemitonesPerOctave != 0 && ChordNames.CannotMove(chord.Name))
                {
                    chords.UnreadNames.Add(chord.Name);
                }

                bool? useFlats = chords.Spellings.TryGetValue(chord, out bool flatsOfItsBars) ? flatsOfItsBars : ChordSpelling(plan);
                chord.Name = ChordNames.Transpose(chord.Name, plan.Semitones, useFlats);
            }

            if (!MoveDiagram(chord, oldLowToHigh, newLowToHigh, plan.Semitones))
            {
                warnings.Add($"Track \"{trackName}\": the diagram of chord {chord.Name} was hidden, because it no longer fits on the frets.");
            }
        }
    }

    /// <summary>
    /// In a song with more than one key signature: flats or sharps for each chord by the new signatures of the bars that use it, the kind with more
    /// beats. A chord without such a kind is left out, and takes the spelling of the new key.
    /// </summary>
    private static Dictionary<Chord, bool> ChordSpellings(Score score, PitchPlan plan)
    {
        var bars = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).ToList();
        if (!plan.ChangesNoteNames || bars.Select(bar => (int)bar.KeySignature).Distinct().Count() < 2)
        {
            return [];
        }

        int? askedSignature = SignatureForUnsignedSong(bars, plan);
        // For each chord: the beats in a bar with flats count up, the beats in a bar with sharps count down.
        var balances = new Dictionary<Chord, int>();
        foreach (var bar in bars)
        {
            bool? useFlats = KeySpelling.FlatsOfSignature(askedSignature ?? NewSignature((int)bar.KeySignature, plan));
            if (useFlats == null)
            {
                continue;
            }

            foreach (var beat in bar.Voices.SelectMany(voice => voice.Beats).Where(beat => beat.Chord != null))
            {
                balances[beat.Chord!] = balances.GetValueOrDefault(beat.Chord!) + (useFlats == true ? 1 : -1);
            }
        }

        return balances.Where(entry => entry.Value != 0).ToDictionary(entry => entry.Key, entry => entry.Value > 0);
    }

    /// <summary>Flats or sharps from the new key; null = like the old chord name.</summary>
    private static bool? ChordSpelling(PitchPlan plan)
    {
        if (plan.ToKey is not MusicalKey key || key.Signature == 0)
        {
            return null;
        }

        return key.Signature < 0;
    }

    /// <summary>What the chords of a run share: those moved already, their spellings and the names that could not be read.</summary>
    private sealed record ChordMoves(HashSet<Chord> Moved, Dictionary<Chord, bool> Spellings, List<string> UnreadNames);

    private static bool MoveDiagram(Chord chord, int[] oldLowToHigh, int[] newLowToHigh, int semitones)
    {
        int stringCount = chord.Strings.Count;
        if (stringCount == 0)
        {
            return true;
        }

        var newFrets = new List<double>(stringCount);
        for (int index = 0; index < stringCount; index++)
        {
            // Chord diagrams list the highest string first; -1 = not played.
            int fret = (int)chord.Strings[index];
            int lowToHighIndex = oldLowToHigh.Length - 1 - index;
            bool knownString = lowToHighIndex >= 0 && lowToHighIndex < newLowToHigh.Length;
            int newFret = fret < 0 || !knownString
                ? fret
                : fret + semitones + oldLowToHigh[lowToHighIndex] - newLowToHigh[lowToHighIndex];
            if (fret >= 0 && (newFret < 0 || newFret > MusicLimits.HighestFret))
            {
                bool wasShown = chord.ShowDiagram;
                RemoveDiagram(chord);
                return !wasShown;
            }

            newFrets.Add(newFret);
        }

        for (int index = 0; index < stringCount; index++)
        {
            chord.Strings[index] = newFrets[index];
        }

        MoveBarres(chord, semitones, oldLowToHigh, newLowToHigh);
        // A diagram shows DiagramFrets frets; when the shape reaches higher, it starts at its lowest fretted note.
        var fretted = newFrets.Where(fret => fret > 0).ToList();
        chord.FirstFret = fretted.Count == 0 || fretted.Max() <= DiagramFrets ? 1 : fretted.Min();
        return true;
    }

    private static void RemoveDiagram(Chord chord)
    {
        chord.ShowDiagram = false;
        chord.Strings.Clear();
        chord.BarreFrets.Clear();
        chord.FirstFret = 1;
    }

    private const int DiagramFrets = 5;

    /// <summary>
    /// A barre moves with the diagram when every string moved by the same amount; across strings that moved by
    /// different amounts (a drop tuning) it is no longer one fret, so it is left out.
    /// </summary>
    private static void MoveBarres(Chord chord, int semitones, int[] oldLowToHigh, int[] newLowToHigh)
    {
        var stringChanges = oldLowToHigh.Zip(newLowToHigh, (oldPitch, newPitch) => oldPitch - newPitch).Distinct().ToList();
        if (stringChanges.Count > 1)
        {
            chord.BarreFrets.Clear();
            return;
        }

        int barreShift = semitones + stringChanges.DefaultIfEmpty(0).First();
        var moved = chord.BarreFrets.Select(fret => fret + barreShift).ToList();
        chord.BarreFrets.Clear();
        foreach (double fret in moved.Where(fret => fret >= 1 && fret <= MusicLimits.HighestFret))
        {
            chord.BarreFrets.Add(fret);
        }
    }

    // ----- Key signatures -----

    /// <summary>
    /// Every key signature moves by the same semitones. When moving to a chosen key, the song's key gets exactly the
    /// chosen key's signature; other key signatures in the song (key changes) get their usual spelling.
    /// </summary>
    private static void MoveKeySignatures(Score score, PitchPlan plan)
    {
        // Key signatures live on each staff's bars (the master bar only reads the first staff), drum staves included,
        // so the song's key signature is right whichever track comes first.
        var bars = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).ToList();
        int? askedSignature = SignatureForUnsignedSong(bars, plan);
        foreach (var bar in bars)
        {
            bar.KeySignature = (KeySignature)(askedSignature ?? NewSignature((int)bar.KeySignature, plan));
        }
    }

    /// <summary>
    /// A song moved to a key whose signatures are all C although it is not in C/Am (most MIDI files) has no signature of its own, so every bar gets
    /// the chosen key's. Null for every other song: its signatures move with it.
    /// </summary>
    private static int? SignatureForUnsignedSong(List<Bar> bars, PitchPlan plan)
    {
        bool isUnsigned = plan.IsKeyAsked && plan.FromKey is MusicalKey found && found.Class != 0 && bars.All(bar => (int)bar.KeySignature == 0);
        return isUnsigned ? plan.ToKey!.Value.Signature : null;
    }

    private static int NewSignature(int signature, PitchPlan plan)
    {
        var oldKey = new MusicalKey(KeyNames.ClassOfSignature(signature), signature);
        bool isSongKey = plan.FromKey is MusicalKey fromKey && fromKey.Class == oldKey.Class && plan.ToKey != null;
        return isSongKey ? plan.ToKey!.Value.Signature : KeyNames.Shift(oldKey, plan.Semitones).Signature;
    }
}
