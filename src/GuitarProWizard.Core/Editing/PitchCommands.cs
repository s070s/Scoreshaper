using AlphaTab.Model;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using MidiTuning = GuitarProWizard.Core.Midi.Tuning;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Pitch arithmetic of a stringed staff. alphaTab's sounding pitch of a plain note is
/// fret + open string + capo - the staff's transposition (the same sum StringPlacer uses); strings are alphaTab's numbers.
/// </summary>
internal static class StaffPitch
{
    /// <summary>Tells the pitch commands to pick the string themselves.</summary>
    public const int ChooseString = 0;

    private const int NoHand = 0;

    /// <summary>The open string's pitch with the capo on it. staff.Tuning lists the highest string first.</summary>
    public static int OpenPitch(Staff staff, int stringNumber) => (int)staff.Tuning[staff.Tuning.Count - stringNumber] + (int)staff.Capo;

    public static int FretFor(Staff staff, int stringNumber, int pitch) =>
        pitch + (int)staff.TranspositionPitch - OpenPitch(staff, stringNumber);

    public static bool FretFits(Staff staff, int fret) => fret >= 0 && fret <= BarRules.HighestFret(staff);

    /// <summary>A harmonic sounds from its string and harmonic, not from the fret, so a fret change would not give the pitch asked for.</summary>
    public static bool IsPlain(Note note) => note.HarmonicType == HarmonicType.None;

    /// <summary>The string (1 = highest, as Guitar Pro shows it) for a refusal sentence.</summary>
    public static int Label(Staff staff, int stringNumber) => staff.Tuning.Count - stringNumber + 1;

    /// <summary>
    /// A free string for each pitch (same order, null where none fits), chosen by TabPlanner.PlaceChord so the hand stays
    /// near its place. Strings in <paramref name="takenStrings"/> are not used.
    /// </summary>
    public static int?[] ChooseStrings(Staff staff, IReadOnlyList<int> pitches, ISet<int> takenStrings, int handPosition)
    {
        var freeStrings = Enumerable.Range(1, staff.Tuning.Count).Where(number => !takenStrings.Contains(number)).OrderDescending().ToList();
        var tuning = new MidiTuning(freeStrings.Select(number => OpenPitch(staff, number)).ToArray());
        var written = pitches.Select(pitch => pitch + (int)staff.TranspositionPitch).ToList();

        // PlaceChord counts frets up to 24 without the capo, so a place beyond this staff's limit is no place.
        var places = TabPlanner.PlaceChord(written, tuning, handPosition);
        return places.Select(place => place is not null && FretFits(staff, place.Fret) ? freeStrings[place.String - 1] : (int?)null).ToArray();
    }

    /// <summary>The hand position of the nearest earlier beat of the voice that has notes (0 when there is none).</summary>
    public static int HandPositionBefore(Beat beat)
    {
        var bar = beat.Voice.Bar;
        var staff = bar.Staff;
        var voices = staff.Bars.Take((int)bar.Index + 1).Reverse().Select(other => other.Voices.ElementAtOrDefault((int)beat.Voice.Index)).OfType<Voice>();
        var earlier = voices.SelectMany(voice => voice.Beats.Reverse()).SkipWhile(other => other != beat).Skip(1);
        var previous = earlier.FirstOrDefault(other => other.Notes.Count > 0);
        if (previous is null)
        {
            return NoHand;
        }

        var places = previous.Notes.Select(note => new FretPlace(Label(staff, (int)note.String), (int)note.Fret));
        return TabPlanner.HandPositionAfter(places, NoHand);
    }
}

/// <summary>
/// Puts a pitch on the beat: on the given string (replacing its note or adding one), or with string 0 on a free string
/// that ScoreShaper chooses near the hand. A new or changed note gets the given spelling.
/// </summary>
public sealed class SetPitchCommand(BeatPosition position, int pitch, int stringNumber, NoteAccidentalMode accidental = NoteAccidentalMode.Default) : NoteCommand(position)
{
    private int placedString;
    private int placedFret;

    public override string Description => $"Set note {NoteNames.ToName(pitch)}";

    protected override string Check(Beat beat)
    {
        if (pitch < MusicLimits.LowestMidiNumber || pitch > MusicLimits.HighestMidiNumber)
        {
            return $"A note must be between {MusicLimits.LowestMidiNumber} and {MusicLimits.HighestMidiNumber}.";
        }

        return stringNumber == StaffPitch.ChooseString ? CheckChosenString(beat) : CheckGivenString(beat);
    }

    protected override void Change(Beat beat)
    {
        var note = beat.GetNoteOnString(placedString);
        if (note is null)
        {
            AddNote(beat, placedString, placedFret);
        }
        else
        {
            note.Fret = placedFret;
        }

        beat.GetNoteOnString(placedString)!.AccidentalMode = accidental;
    }

    private string CheckGivenString(Beat beat)
    {
        string problem = CheckStringExists(stringNumber);
        if (problem.Length > 0)
        {
            return problem;
        }

        if (beat.GetNoteOnString(stringNumber) is { } note)
        {
            problem = CheckChangeable(beat, stringNumber);
            if (problem.Length == 0 && !StaffPitch.IsPlain(note))
            {
                problem = $"The note on string {StringLabel(stringNumber)} is a harmonic, so its pitch cannot be changed here.";
            }

            if (problem.Length > 0)
            {
                return problem;
            }
        }

        var staff = beat.Voice.Bar.Staff;
        placedString = stringNumber;
        placedFret = StaffPitch.FretFor(staff, stringNumber, pitch);
        return StaffPitch.FretFits(staff, placedFret) ? "" : $"The note {NoteNames.ToName(pitch)} cannot be played on string {StringLabel(stringNumber)}.";
    }

    private string CheckChosenString(Beat beat)
    {
        var staff = beat.Voice.Bar.Staff;
        var taken = beat.Notes.Select(note => (int)note.String).ToHashSet();
        int? chosen = StaffPitch.ChooseStrings(staff, [pitch], taken, StaffPitch.HandPositionBefore(beat))[0];
        if (chosen is null)
        {
            return $"The note {NoteNames.ToName(pitch)} cannot be played on a free string of this track.";
        }

        placedString = chosen.Value;
        placedFret = StaffPitch.FretFor(staff, placedString, pitch);
        return "";
    }
}

/// <summary>Sets how a note is spelled (sharp, flat, natural, double sharp, double flat; Default = automatic). The sound stays the same.</summary>
public sealed class SpellingCommand(BeatPosition position, int stringNumber, NoteAccidentalMode accidental) : NoteCommand(position)
{
    public override string Description => accidental switch
    {
        NoteAccidentalMode.ForceSharp => "Write as sharp",
        NoteAccidentalMode.ForceFlat => "Write as flat",
        NoteAccidentalMode.ForceNatural => "Write as natural",
        _ => "Write as the key says",
    };

    protected override string Check(Beat beat)
    {
        string problem = CheckStringExists(stringNumber);
        if (problem.Length > 0)
        {
            return problem;
        }

        // Spelling is only how the note is shown, so a tied note may change it too.
        return beat.GetNoteOnString(stringNumber) is null ? $"String {StringLabel(stringNumber)} has no note on this beat." : "";
    }

    protected override void Change(Beat beat) => beat.GetNoteOnString(stringNumber)!.AccidentalMode = accidental;
}

/// <summary>Moves a note to the string next to its own (higher or lower) and keeps its pitch.</summary>
public sealed class MoveToStringCommand(BeatPosition position, int stringNumber, bool toHigherString) : NoteCommand(position)
{
    private int newString;
    private int newFret;

    public override string Description => $"Move note to the {(toHigherString ? "higher" : "lower")} string";

    protected override string Check(Beat beat)
    {
        string problem = CheckStringExists(stringNumber);
        if (problem.Length == 0)
        {
            problem = CheckChangeable(beat, stringNumber);
        }

        var note = beat.GetNoteOnString(stringNumber);
        if (problem.Length == 0 && !StaffPitch.IsPlain(note!))
        {
            problem = $"The note on string {StringLabel(stringNumber)} is a harmonic, so it cannot be moved here.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        newString = toHigherString ? stringNumber + 1 : stringNumber - 1;
        problem = CheckStringExists(newString);
        if (problem.Length > 0)
        {
            return $"There is no string {(toHigherString ? "above" : "below")} string {StringLabel(stringNumber)}.";
        }

        problem = CheckStringFree(beat, newString);
        if (problem.Length > 0)
        {
            return problem;
        }

        var staff = beat.Voice.Bar.Staff;
        newFret = StaffPitch.FretFor(staff, newString, (int)note!.RealValue);
        return StaffPitch.FretFits(staff, newFret) ? "" : $"String {StringLabel(newString)} cannot play this note.";
    }

    protected override void Change(Beat beat) => PlaceNotes(beat, [(beat.GetNoteOnString(stringNumber)!, newString, newFret)]);
}

/// <summary>
/// Moves selected notes by a number of semitones (1 = a semitone, 12 = an octave; negative = down). Each note keeps its
/// string when the new fret fits, else goes to a free string. All or nothing: one note that cannot be played refuses
/// the whole command, and every moved note is checked to sound exactly at its new pitch.
/// </summary>
public sealed class TransposeSelectionCommand(IReadOnlyList<SelectedItem> items, int semitones) : IEditCommand
{
    private BeatSnapshot? snapshot;

    public string Description => semitones switch
    {
        MusicLimits.SemitonesPerOctave => "Move up an octave",
        -MusicLimits.SemitonesPerOctave => "Move down an octave",
        1 => "Move up a semitone",
        -1 => "Move down a semitone",
        _ => $"Move by {semitones} semitones",
    };

    public EditResult Apply(Score score)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = CollectNotes(score, notesByBeat);
        var plan = new List<(Beat Beat, List<NoteMove> Moves)>();
        if (problem.Length == 0)
        {
            problem = PlanMoves(notesByBeat, plan);
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var result = MovePlanner.Write(plan, out var before);
        snapshot = before;
        return result;
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    /// <summary>The selected notes by beat (a whole beat means all its notes). "" or the refusal sentence.</summary>
    private string CollectNotes(Score score, Dictionary<Beat, List<Note>> notesByBeat)
    {
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        if (problem.Length > 0)
        {
            return problem;
        }

        return notesByBeat.Values.SelectMany(notes => notes).Select(MovePlanner.CheckMovable).FirstOrDefault(found => found.Length > 0) ?? "";
    }

    private string PlanMoves(Dictionary<Beat, List<Note>> notesByBeat, List<(Beat Beat, List<NoteMove> Moves)> plan)
    {
        foreach (var (beat, notes) in notesByBeat)
        {
            var moves = new List<NoteMove>();
            var targets = notes.Select(note => (note, (int)note.RealValue + semitones)).ToList();
            string problem = MovePlanner.PlanBeat(beat, targets, moves);
            if (problem.Length > 0)
            {
                return problem;
            }

            plan.Add((beat, moves));
        }

        return "";
    }
}

/// <summary>
/// Moves the selected notes from one scale to another (<see cref="ScaleRemap"/>). Every new pitch is worked out from the original
/// pitches before anything moves, so one note never changes what another becomes; two notes that land on the same pitch at the same
/// time stay two notes, each on a string of its own. A note whose pitch does not change is left alone. A beat where a changed note
/// has no playable string or fret, or is tied, a harmonic or on a track without strings, is skipped whole (nothing of it is
/// written) and named in the result's message; the other beats are changed. Nothing is written when every beat is skipped.
/// </summary>
public sealed class RemapScaleCommand(IReadOnlyList<SelectedItem> items, ScaleChoice source, ScaleChoice target, OutOfScaleRule rule) : IEditCommand
{
    private const int MostSkippedNamed = 5;

    private BeatSnapshot? snapshot;

    public string Description => "Remap to another scale";

    public EditResult Apply(Score score)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var plan = new List<(Beat Beat, List<NoteMove> Moves)>();
        var skipped = new List<Beat>();
        foreach (var (beat, notes) in notesByBeat)
        {
            var changing = notes
                .Select(note => (Note: note, Pitch: ScaleRemap.Map((int)note.RealValue, source, target, rule)))
                .Where(entry => entry.Pitch != (int)entry.Note.RealValue)
                .ToList();
            var moves = new List<NoteMove>();
            if (changing.Count > 0 && !TryPlan(beat, changing, moves))
            {
                skipped.Add(beat);
            }
            else if (moves.Count > 0)
            {
                plan.Add((beat, moves));
            }
        }

        if (plan.Count == 0)
        {
            return EditResult.Refused(skipped.Count > 0 ? SkippedSentence(skipped) : "No selected note changes with these scales.");
        }

        var result = MovePlanner.Write(plan, out var before);
        snapshot = before;
        return result.Success && skipped.Count > 0 ? result with { Message = SkippedSentence(skipped) } : result;
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    private static bool TryPlan(Beat beat, IReadOnlyList<(Note Note, int Pitch)> changing, List<NoteMove> moves) =>
        changing.All(entry => MovePlanner.CheckMovable(entry.Note).Length == 0) && MovePlanner.PlanBeat(beat, changing, moves).Length == 0;

    /// <summary>"Skipped 2 beats with a note that cannot be played there: bar 2 beat 3, bar 5 beat 1."</summary>
    private static string SkippedSentence(List<Beat> skipped)
    {
        var named = skipped.Take(MostSkippedNamed).Select(beat => $"bar {beat.Voice.Bar.Index + 1} beat {beat.Index + 1}").ToList();
        string more = skipped.Count > MostSkippedNamed ? $" and {skipped.Count - MostSkippedNamed} more" : "";
        return $"Skipped {skipped.Count} {(skipped.Count == 1 ? "beat" : "beats")} with a note that cannot be played there: {string.Join(", ", named)}{more}.";
    }
}

/// <summary>One note's new place: its pitch, string and fret.</summary>
internal sealed record NoteMove(Note Note, int Pitch, int String, int Fret);

/// <summary>What the commands that move several selected notes to new pitches share: the selected notes, the plan of strings and frets for a beat, and the write.</summary>
internal static class MovePlanner
{
    /// <summary>The selected notes by beat (a whole beat means all its notes). "" or the refusal sentence.</summary>
    public static string CollectNotes(Score score, IReadOnlyList<SelectedItem> items, Dictionary<Beat, List<Note>> notesByBeat)
    {
        if (items.Count == 0)
        {
            return "Nothing is selected.";
        }

        foreach (var item in items)
        {
            var beat = Selection.Find(score, item.Position);
            var notes = beat?.Notes.Where(note => item.IsWholeBeat || note.String == item.NoteKey).ToList();
            if (notes is null || (!item.IsWholeBeat && notes.Count == 0))
            {
                return "A selected note is no longer in the song.";
            }

            if (notes.Count == 0)
            {
                continue;
            }

            if (!notesByBeat.TryGetValue(beat!, out var collected))
            {
                collected = [];
                notesByBeat[beat!] = collected;
            }

            collected.AddRange(notes.Where(note => !collected.Contains(note)));
        }

        return notesByBeat.Count == 0 ? "The selection has no note to move." : "";
    }

    /// <summary>"" when the note's pitch can be changed by moving it, else the sentence that says why not.</summary>
    public static string CheckMovable(Note note)
    {
        int barNumber = (int)note.Beat.Voice.Bar.Index + 1;
        if (!note.Beat.Voice.Bar.Staff.IsStringed)
        {
            return $"The note in bar {barNumber} is on a track without strings, so it cannot be moved here.";
        }

        bool isTied = note.IsTieDestination || note.TieOrigin is not null || note.TieDestination is not null;
        if (isTied || !StaffPitch.IsPlain(note))
        {
            return $"The note in bar {barNumber} is tied or a harmonic, so it cannot be moved here.";
        }

        return "";
    }

    /// <summary>
    /// Plans the new string and fret of these notes of one beat (each with its new pitch): a note keeps its string when the new fret
    /// fits, else goes to a free string. Notes of the beat that are not listed stay where they are. "" or the refusal sentence.
    /// </summary>
    public static string PlanBeat(Beat beat, IReadOnlyList<(Note Note, int Pitch)> targets, List<NoteMove> moves)
    {
        var staff = beat.Voice.Bar.Staff;
        var waiting = new List<(Note Note, int Pitch)>();
        foreach (var (note, pitch) in targets)
        {
            int fret = StaffPitch.FretFor(staff, (int)note.String, pitch);
            if (StaffPitch.FretFits(staff, fret))
            {
                moves.Add(new NoteMove(note, pitch, (int)note.String, fret));
            }
            else
            {
                waiting.Add((note, pitch));
            }
        }

        if (waiting.Count == 0)
        {
            return "";
        }

        // Strings of the notes that stay, and of those that keep their string, are not free; the waiting notes' old strings are.
        var taken = beat.Notes.Except(waiting.Select(entry => entry.Note)).Select(note => (int)note.String).ToHashSet();
        var pitches = waiting.Select(entry => entry.Pitch).ToList();
        var strings = StaffPitch.ChooseStrings(staff, pitches, taken, StaffPitch.HandPositionBefore(beat));
        for (int index = 0; index < waiting.Count; index++)
        {
            if (strings[index] is not { } stringNumber)
            {
                return RefusalFor(beat, pitches[index]);
            }

            moves.Add(new NoteMove(waiting[index].Note, pitches[index], stringNumber, StaffPitch.FretFor(staff, stringNumber, pitches[index])));
        }

        return "";
    }

    /// <summary>
    /// Writes the planned moves and checks every moved note sounds exactly at its new pitch; one that does not undoes the write and refuses.
    /// <paramref name="snapshot"/> holds the beats as they were, for the undo.
    /// </summary>
    public static EditResult Write(List<(Beat Beat, List<NoteMove> Moves)> plan, out BeatSnapshot snapshot)
    {
        snapshot = BeatSnapshot.Take(plan.Select(entry => entry.Beat));
        foreach (var (beat, moves) in plan)
        {
            NoteCommand.PlaceNotes(beat, moves.Select(move => (move.Note, move.String, move.Fret)).ToList());
        }

        var wrong = plan.SelectMany(entry => entry.Moves).FirstOrDefault(move => (int)move.Note.RealValue != move.Pitch);
        if (wrong is not null)
        {
            snapshot.Restore();
            BarRules.Finish(snapshot.Bars);
            return EditResult.Refused($"A note in bar {wrong.Note.Beat.Voice.Bar.Index + 1} would not sound right, so nothing was changed.");
        }

        var result = BarRules.FinishAndCheck(snapshot);
        if (result.Success)
        {
            NoteCommand.RefreshBars(snapshot.Bars);
        }

        return result;
    }

    private static string RefusalFor(Beat beat, int pitch)
    {
        var staff = beat.Voice.Bar.Staff;
        int barNumber = (int)beat.Voice.Bar.Index + 1;
        var openPitches = Enumerable.Range(1, staff.Tuning.Count).Select(number => StaffPitch.OpenPitch(staff, number)).ToList();
        int transposition = (int)staff.TranspositionPitch;
        if (pitch + transposition < openPitches.Min())
        {
            return $"The note in bar {barNumber} would be below the lowest string.";
        }

        if (pitch + transposition > openPitches.Max() + BarRules.HighestFret(staff))
        {
            return $"The note in bar {barNumber} would be above fret {BarRules.HighestFret(staff)}.";
        }

        return $"The notes in bar {barNumber} would not fit on the free strings.";
    }
}
