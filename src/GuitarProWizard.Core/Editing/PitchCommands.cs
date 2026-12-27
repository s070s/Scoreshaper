using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using MidiTuning = GuitarProWizard.Core.Midi.Tuning;

namespace GuitarProWizard.Core.Editing;

/// <summary>How a staff writes its notes: on strings, as plain pitches, or as drum hits.</summary>
internal enum NoteWriting
{
    Strings,
    PlainPitch,
    Drums,
}

/// <summary>
/// Pitch arithmetic of a stringed staff. alphaTab's sounding pitch of a plain note is
/// fret + open string + capo - the staff's transposition (the same sum StringPlacer uses); strings are alphaTab's numbers.
/// </summary>
internal static class StaffPitch
{
    /// <summary>Tells the pitch commands to pick the string themselves.</summary>
    public const int ChooseString = 0;

    private const int NoHand = 0;
    private const int NotSet = -1; // alphaTab's value for a string, fret, tone or drum a note does not have

    /// <summary>The open string's pitch with the capo on it. staff.Tuning lists the highest string first.</summary>
    public static int OpenPitch(Staff staff, int stringNumber) => (int)staff.Tuning[staff.Tuning.Count - stringNumber] + (int)staff.Capo;

    public static int FretFor(Staff staff, int stringNumber, int pitch) =>
        pitch + (int)staff.TranspositionPitch - OpenPitch(staff, stringNumber);

    public static bool FretFits(Staff staff, int fret) => fret >= 0 && fret <= BarRules.HighestFret(staff);

    /// <summary>
    /// The string on which the pitch gives the fret a note had: the string with its old number first, then the others; null when there is none. Between
    /// basses or guitars with more or fewer low strings this is the string with the same open pitch.
    /// </summary>
    public static int? StringWithFret(Staff staff, int oldString, int pitch, int fret, ISet<int>? takenStrings = null)
    {
        if (!staff.IsStringed || oldString < 1 || !FretFits(staff, fret))
        {
            return null;
        }

        var oldFirst = Enumerable.Range(1, staff.Tuning.Count).OrderBy(number => number == oldString ? 0 : 1);
        return oldFirst.Where(number => takenStrings?.Contains(number) != true && FretFor(staff, number, pitch) == fret).Cast<int?>().FirstOrDefault();
    }

    /// <summary>Gives a note of a staff without strings (piano, strings, flute) the pitch: such a note stores the written octave and tone.</summary>
    public static void SetWrittenPitch(Note note, Staff staff, int pitch)
    {
        int written = pitch + (int)staff.TranspositionPitch;
        note.Octave = written / MusicLimits.SemitonesPerOctave;
        note.Tone = written % MusicLimits.SemitonesPerOctave;
    }

    /// <summary>Gives a note of a staff without strings a new pitch; the second note of a trill keeps its distance.</summary>
    public static void MovePitched(Note note, int pitch)
    {
        ShiftTrill(note, pitch - (int)note.RealValueWithoutHarmonic);
        SetWrittenPitch(note, note.Beat.Voice.Bar.Staff, pitch);
    }

    /// <summary>Puts a new note of the pitch on a beat of a staff without strings.</summary>
    public static Note AddPitched(Beat beat, int pitch, IdSource ids)
    {
        var note = new Note { Id = ids.TakeNoteId() };
        SetWrittenPitch(note, beat.Voice.Bar.Staff, pitch);
        beat.IsEmpty = false;
        beat.AddNote(note);
        return note;
    }

    /// <summary>
    /// Whether a changed note would land on a note of its beat that had another pitch before. Notes that had one pitch already
    /// (a unison of a MusicXML chord) move together and stay equal.
    /// </summary>
    public static bool MakesTwoEqual(Beat beat, IReadOnlyList<(Note Note, int Pitch)> targets)
    {
        var newPitches = targets.ToDictionary(target => target.Note, target => target.Pitch);
        var after = beat.Notes.GroupBy(note => newPitches.GetValueOrDefault(note, (int)note.RealValue));
        return after.Any(samePitch => samePitch.Select(note => (int)note.RealValue).Distinct().Count() > 1);
    }

    public static NoteWriting WritingOf(Staff staff) => staff.IsPercussion ? NoteWriting.Drums : staff.IsStringed ? NoteWriting.Strings : NoteWriting.PlainPitch;

    /// <summary>Takes string, fret, written pitch and drum off a note: what is left of another kind of track would win over what is written next.</summary>
    public static void ClearPlace(Note note)
    {
        note.String = NotSet;
        note.Fret = NotSet;
        note.Octave = NotSet;
        note.Tone = NotSet;
        note.PercussionArticulation = NotSet;
    }

    /// <summary>A note for a staff without strings, whatever it was before: no string or fret, and its sounding pitch written.</summary>
    public static void SetUnstringedPitch(Note note, Staff staff, int pitch)
    {
        ClearPlace(note);
        SetWrittenPitch(note, staff, pitch);
    }

    /// <summary>
    /// What every change of a note's pitch (without its harmonic) takes along: a trill's second note is stored as a pitch of its own and moves too, and
    /// a sharp or flat forced on the old note name is dropped.
    /// </summary>
    public static void ShiftTrill(Note note, int semitones)
    {
        DropSignWhenRenamed(note, semitones);
        if (note.IsTrill)
        {
            note.TrillValue += semitones;
        }
    }

    /// <summary>A Guitar Pro file forces a sharp, flat or natural on every note; a note moved to another name (not by whole octaves) is spelled by the key again.</summary>
    public static void DropSignWhenRenamed(Note note, int semitones)
    {
        if (semitones % MusicLimits.SemitonesPerOctave != 0)
        {
            note.AccidentalMode = NoteAccidentalMode.Default;
        }
    }

    /// <summary>
    /// For a change of the written pitch of a track, which renames its drawn notes: drops their forced signs and returns them, for
    /// <see cref="GiveSignsBack"/>.
    /// </summary>
    internal static List<(Note Note, NoteAccidentalMode Sign)> DropSigns(Track track, int semitones)
    {
        var signed = ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes)
            .Where(note => note.AccidentalMode != NoteAccidentalMode.Default)
            .Select(note => (Note: note, Sign: note.AccidentalMode))
            .ToList();
        signed.ForEach(entry => DropSignWhenRenamed(entry.Note, semitones));
        return signed;
    }

    internal static void GiveSignsBack(List<(Note Note, NoteAccidentalMode Sign)> signs) => signs.ForEach(entry => entry.Note.AccidentalMode = entry.Sign);

    /// <summary>
    /// Whether the second note of a trill still has a fret when the note goes to <paramref name="fret"/>, on its own or another string:
    /// it stays as many frets from the note as it is now.
    /// </summary>
    public static bool TrillFits(Note note, Staff staff, int fret) =>
        !note.IsTrill || FretFits(staff, fret + (int)(note.TrillValue - note.StringTuning) - (int)note.Fret);

    public static string TrillRefusal(Beat beat) =>
        $"The second note of the trill in bar {beat.Voice.Bar.Index + 1} would be below fret 0 or above fret {BarRules.HighestFret(beat.Voice.Bar.Staff)}.";

    /// <summary>
    /// Takes the note off its strings and writes the sounding pitch on a staff without strings. Harmonics, circled string numbers,
    /// hammer-ons, pull-offs and slides to a next note only work along a string, so they come off with their links and arcs.
    /// </summary>
    public static void TakeOffStrings(Note note, Staff staff, int pitch)
    {
        note.String = -1;
        note.Fret = -1;
        SetWrittenPitch(note, staff, pitch);
        note.HarmonicType = HarmonicType.None;
        note.HarmonicValue = 0;
        note.ShowStringNumber = false;
        note.IsHammerPullOrigin = false;
        note.HammerPullOrigin = null;
        note.HammerPullDestination = null;
        if (note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato)
        {
            note.SlideOutType = SlideOutType.None;
        }

        note.SlideTarget = null;
        note.SlideOrigin = null;
        ClearArcs(note);
    }

    private static void ClearArcs(Note note)
    {
        note.HasEffectSlur = false;
        note.IsEffectSlurOrigin = false;
        note.EffectSlurOrigin = null;
        note.EffectSlurDestination = null;
        note.Beat.IsEffectSlurOrigin = false;
        note.Beat.EffectSlurOrigin = null;
        note.Beat.EffectSlurDestination = null;
    }

    /// <summary>A harmonic sounds from its string and harmonic, not from the fret, so a fret change would not give the pitch asked for.</summary>
    public static bool IsPlain(Note note) => note.HarmonicType == HarmonicType.None;

    /// <summary>The string (1 = highest, as Guitar Pro shows it) for a refusal sentence.</summary>
    public static int Label(Staff staff, int stringNumber) => staff.Tuning.Count - stringNumber + 1;

    /// <summary>
    /// A free string for each pitch (same order, null where none fits), chosen by TabPlanner.PlaceChord so the hand stays
    /// near its place. Strings in <paramref name="takenStrings"/> are not used. <paramref name="canTake"/> (index of the pitch, string)
    /// turns down a chosen string; the strings are then chosen again without it. Only frets from <paramref name="lowestFret"/> to <paramref name="highestFret"/> are used.
    /// </summary>
    public static int?[] ChooseStrings(
        Staff staff, IReadOnlyList<int> pitches, ISet<int> takenStrings, int handPosition, Func<int, int, bool>? canTake = null,
        int lowestFret = 0, int highestFret = MusicLimits.HighestFret)
    {
        var blocked = new HashSet<int>(takenStrings);
        while (true)
        {
            var strings = ChooseAmongFree(staff, pitches, blocked, handPosition, lowestFret, highestFret);
            var turnedDown = strings.Select((chosen, index) => chosen is { } number && canTake?.Invoke(index, number) == false ? number : 0).Where(number => number > 0).ToList();
            if (turnedDown.Count == 0)
            {
                return strings;
            }

            blocked.UnionWith(turnedDown);
        }
    }

    private static int?[] ChooseAmongFree(Staff staff, IReadOnlyList<int> pitches, HashSet<int> takenStrings, int handPosition, int lowestFret, int highestFret)
    {
        // PlaceChord wants the strings from the highest sound down; on a ukulele or banjo that is not the order of their numbers.
        var freeStrings = Enumerable.Range(1, staff.Tuning.Count).Where(number => !takenStrings.Contains(number))
            .OrderByDescending(number => OpenPitch(staff, number))
            .ThenByDescending(number => number)
            .ToList();
        var tuning = new MidiTuning(freeStrings.Select(number => OpenPitch(staff, number)).ToArray());
        var written = pitches.Select(pitch => pitch + (int)staff.TranspositionPitch).ToList();

        // A capo takes frets away, so the search itself stops there and tries the next string.
        var places = TabPlanner.PlaceChord(written, tuning, handPosition, lowestFret, Math.Min(highestFret, BarRules.HighestFret(staff)));
        return places.Select(place => place is null ? (int?)null : freeStrings[place.String - 1]).ToArray();
    }

    /// <summary>The hand position of the nearest earlier beat of the voice with a fretted note; open strings say nothing about the hand (0 when there is none).</summary>
    public static int HandPositionBefore(Beat beat)
    {
        var bar = beat.Voice.Bar;
        var staff = bar.Staff;
        var voices = staff.Bars.Take((int)bar.Index + 1).Reverse().Select(other => other.Voices.ElementAtOrDefault((int)beat.Voice.Index)).OfType<Voice>();
        var earlier = voices.SelectMany(voice => voice.Beats.Reverse()).SkipWhile(other => other != beat).Skip(1);
        var previous = earlier.FirstOrDefault(other => other.Notes.Any(note => note.Fret > 0));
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
/// that ScoreShaper chooses near the hand. A new or changed note gets the given spelling. On a track without strings
/// (piano, strings, flute) the pitch joins the beat's notes; the string is not used there.
/// </summary>
public sealed class SetPitchCommand(BeatPosition position, int pitch, int stringNumber, NoteAccidentalMode accidental = NoteAccidentalMode.Default) : NoteCommand(position)
{
    private int placedString;
    private int placedFret;

    // The name as the key of the bar spells it, kept for the undo step; known once the command looked at its beat.
    private string? spelledName;

    public override string Description => $"Set note {spelledName ?? NoteNames.ToName(pitch)}";

    protected override bool NeedsStrings => false;

    protected override bool GivesAnotherPitch(Note note) => (int)note.RealValue != pitch;

    protected override string Check(Beat beat)
    {
        if (pitch < MusicLimits.LowestMidiNumber || pitch > MusicLimits.HighestMidiNumber)
        {
            return $"A note must be between {MusicLimits.LowestMidiNumber} and {MusicLimits.HighestMidiNumber}.";
        }

        spelledName = KeySpelling.NameWithOctave(pitch, beat.Voice.Bar);
        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return "This is a drum track: choose the drum with Up and Down and press a number key, or click it in the Percussion pane.";
        }

        if (!staff.IsStringed)
        {
            return beat.Notes.Any(note => (int)note.RealValue == pitch) ? $"This beat has the note {spelledName} already." : "";
        }

        return stringNumber == StaffPitch.ChooseString ? CheckChosenString(beat) : CheckGivenString(beat);
    }

    protected override void Change(Beat beat)
    {
        var staff = beat.Voice.Bar.Staff;
        if (!staff.IsStringed)
        {
            var added = new Note { Id = NextNoteId(beat), AccidentalMode = accidental };
            StaffPitch.SetWrittenPitch(added, staff, pitch);
            beat.IsEmpty = false;
            beat.AddNote(added);
            NumberNotes(beat);
            TakeSurroundingSound(added);
            return;
        }

        var note = beat.GetNoteOnString(placedString);
        if (note is null)
        {
            TakeSurroundingSound(AddNote(beat, placedString, placedFret, IdSource.For(beat)));
        }
        else
        {
            StaffPitch.ShiftTrill(note, placedFret - (int)note.Fret);
            note.Fret = placedFret;
            BarreLine.TakeFingerOffOpenString(note);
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
        if (!StaffPitch.FretFits(staff, placedFret))
        {
            return $"The note {spelledName} cannot be played on string {StringLabel(stringNumber)}.";
        }

        bool trillFits = beat.GetNoteOnString(stringNumber) is not { } old || StaffPitch.TrillFits(old, staff, placedFret);
        return trillFits ? "" : StaffPitch.TrillRefusal(beat);
    }

    private string CheckChosenString(Beat beat)
    {
        var staff = beat.Voice.Bar.Staff;
        var taken = beat.Notes.Select(note => (int)note.String).ToHashSet();
        int? chosen = StaffPitch.ChooseStrings(staff, [pitch], taken, StaffPitch.HandPositionBefore(beat))[0];
        if (chosen is null)
        {
            return $"The note {spelledName} cannot be played on a free string of this track.";
        }

        placedString = chosen.Value;
        placedFret = StaffPitch.FretFor(staff, placedString, pitch);
        return "";
    }
}

/// <summary>Sets how a note is spelled (sharp, flat, natural, double sharp, double flat; Default = automatic). The sound stays the same.</summary>
public sealed class SpellingCommand(BeatPosition position, int noteKey, NoteAccidentalMode accidental) : NoteCommand(position)
{
    public override string Description => accidental switch
    {
        NoteAccidentalMode.ForceSharp => "Write as sharp",
        NoteAccidentalMode.ForceFlat => "Write as flat",
        NoteAccidentalMode.ForceNatural => "Write as natural",
        _ => "Write as the key says",
    };

    /// <summary>A note is named by its <see cref="Selection.NoteKey"/>: the string, or the pitch on a track without strings.</summary>
    protected override bool NeedsStrings => false;

    protected override bool WritesNewNotes => false;

    protected override string Check(Beat beat)
    {
        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return "A drum hit has no pitch, so it has no sharp or flat.";
        }

        string problem = staff.IsStringed ? CheckStringExists(noteKey) : "";
        if (problem.Length > 0)
        {
            return problem;
        }

        // Spelling is only how the note is shown, so a tied note may change it too.
        if (Selection.NoteByKey(beat, noteKey) is not null)
        {
            return "";
        }

        return staff.IsStringed ? $"String {StringLabel(noteKey)} has no note on this beat." : "This beat has no such note.";
    }

    protected override void Change(Beat beat) => Selection.NoteByKey(beat, noteKey)!.AccidentalMode = accidental;
}

/// <summary>
/// Where a note goes on another string so that it sounds as before. A harmonic keeps its mark when the string has a place of its kind for the pitch;
/// else it becomes a plain note, and <see cref="Notice"/> says so.
/// </summary>
internal sealed record StringPlace(int Fret, HarmonicType Harmonic, double HarmonicValue, string Notice)
{
    /// <summary>Null when the string has no fret for the pitch.</summary>
    public static StringPlace? Of(Note note, Staff staff, int stringNumber)
    {
        // The plain fret of the sounding pitch is also how far above the open string a harmonic has to ring.
        int plainFret = StaffPitch.FretFor(staff, stringNumber, (int)note.RealValue);
        bool isHarmonic = !StaffPitch.IsPlain(note);
        if (isHarmonic && HarmonicCommand.SoundingPlace(note.HarmonicType, plainFret, note.HarmonicValue) is { } harmonic && StaffPitch.FretFits(staff, harmonic.Fret))
        {
            return new StringPlace(harmonic.Fret, note.HarmonicType, harmonic.Value, "");
        }

        if (!StaffPitch.FretFits(staff, plainFret))
        {
            return null;
        }

        string notice = isHarmonic ? $"The harmonic was taken off: string {StaffPitch.Label(staff, stringNumber)} has no harmonic with this pitch." : "";
        return new StringPlace(plainFret, HarmonicType.None, 0, notice);
    }

    public void SetHarmonic(Note note)
    {
        note.HarmonicType = Harmonic;
        note.HarmonicValue = HarmonicValue;
    }
}

/// <summary>Moves a note to the string next to its own (higher or lower) and keeps its pitch.</summary>
public sealed class MoveToStringCommand(BeatPosition position, int stringNumber, bool toHigherString) : NoteCommand(position)
{
    private int newString;
    private StringPlace place = null!;

    public override string Description => $"Move note to the {(toHigherString ? "higher" : "lower")} string";

    protected override bool WritesNewNotes => false;

    protected override string Check(Beat beat)
    {
        string problem = CheckStringExists(stringNumber);
        if (problem.Length == 0)
        {
            problem = CheckChangeable(beat, stringNumber);
        }

        var note = beat.GetNoteOnString(stringNumber);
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
        if (StringPlace.Of(note!, staff, newString) is not { } found)
        {
            return $"String {StringLabel(newString)} cannot play this note.";
        }

        place = found;
        return StaffPitch.TrillFits(note!, staff, place.Fret) ? "" : StaffPitch.TrillRefusal(beat);
    }

    protected override void Change(Beat beat)
    {
        var losses = new HandLosses();
        var note = beat.GetNoteOnString(stringNumber)!;
        PlaceNotes(beat, [(note, newString, place.Fret)], losses: losses);
        place.SetHarmonic(note);
        Notice = string.Join(" ", new[] { losses.Sentence(), place.Notice }.Where(sentence => sentence.Length > 0));
    }
}

/// <summary>
/// Moves selected notes by a number of semitones (1 = a semitone, 12 = an octave; negative = down). Each note keeps its
/// string when the new fret fits, else goes to a free string. All or nothing: one note that cannot be played refuses
/// the whole command, and every moved note is checked to sound exactly at its new pitch.
/// </summary>
public sealed class TransposeSelectionCommand(IReadOnlyList<SelectedItem> items, int semitones) : IEditCommand
{
    private BeatSnapshot? snapshot;

    public string Description => MoveWords(semitones);

    /// <summary>The words of an undo step that moves notes by <paramref name="semitones"/>: "Move up a semitone", "Move down 3 semitones", "Move up 2 octaves".</summary>
    public static string MoveWords(int semitones)
    {
        if (semitones == 0)
        {
            return "Move by 0 semitones";
        }

        string direction = semitones > 0 ? "up" : "down";
        int size = Math.Abs(semitones);
        bool isWholeOctaves = size % MusicLimits.SemitonesPerOctave == 0;
        int count = isWholeOctaves ? size / MusicLimits.SemitonesPerOctave : size;
        string unit = isWholeOctaves ? "octave" : "semitone";
        return count == 1 ? $"Move {direction} a{(isWholeOctaves ? "n" : "")} {unit}" : $"Move {direction} {count} {unit}s";
    }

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

        int lostJoins = JoinedNotes.LostBy(plan.SelectMany(entry => entry.Moves).ToList());
        var result = MovePlanner.Write(plan, out var before);
        snapshot = before;
        return result.Success && lostJoins > 0 ? result with { Message = $"{JoinedNotes.LostSentence(lostJoins)} {result.Message}".TrimEnd() } : result;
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
        problem = problem.Length > 0 ? problem : MovePlanner.LeaveOutDeadNotes(notesByBeat);
        if (problem.Length > 0)
        {
            return problem;
        }

        return notesByBeat.Values.SelectMany(notes => notes).Select(MovePlanner.CheckMovable).FirstOrDefault(found => found.Length > 0) ?? "";
    }

    private string PlanMoves(Dictionary<Beat, List<Note>> notesByBeat, List<(Beat Beat, List<NoteMove> Moves)> plan)
    {
        var pitches = notesByBeat.Values.SelectMany(notes => notes).ToDictionary(note => note, note => (int)note.RealValue + semitones);
        var oneString = JoinedNotes.OneStringFor(pitches);
        // A shared string that leaves another note of a beat without one is given up: the move comes first, and the message counts the lost joins.
        if (PlanBeats(notesByBeat, pitches, oneString, plan).Length == 0)
        {
            return "";
        }

        plan.Clear();
        return PlanBeats(notesByBeat, pitches, [], plan);
    }

    private static string PlanBeats(
        Dictionary<Beat, List<Note>> notesByBeat, Dictionary<Note, int> pitches, Dictionary<Note, int> oneString, List<(Beat Beat, List<NoteMove> Moves)> plan)
    {
        var placed = new Dictionary<Note, int>();
        foreach (var (beat, notes) in notesByBeat)
        {
            var moves = new List<NoteMove>();
            var targets = notes.Select(note => (note, pitches[note])).ToList();
            string problem = MovePlanner.PlanBeat(beat, targets, moves, fixedStrings: oneString, placed: placed);
            if (problem.Length > 0)
            {
                return problem;
            }

            plan.Add((beat, moves));
            moves.ForEach(move => placed[move.Note] = move.String);
        }

        return "";
    }
}

/// <summary>
/// Gives the selected notes a new note name, a new octave, or both (the Pitch and Octave boxes of the side panel): a new name keeps
/// the octave number (C4 to B gives B4), a new octave keeps the name. Each note goes to a playable string as in
/// <see cref="TransposeSelectionCommand"/> (on a track without strings the note simply gets the new pitch). A held (tied) note that is
/// selected whole stays held, on one string; where only a part of it is selected, the tie is taken off there and the message says so
/// (a tie never blocks a direct edit). A note that would leave the instrument's range refuses the whole change with the reason.
/// </summary>
public sealed class SetNotePitchCommand(IReadOnlyList<SelectedItem> items, int? pitchClass, int? octave) : IEditCommand
{
    private readonly List<(Note Note, int Pitch)> pitchedNotes = [];
    private BeatSnapshot? before;

    public string Description => pitchClass is null ? "Change octave" : "Change pitch";

    public EditResult Apply(Score score)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        // Dead notes have no pitch to set, unless nothing else is selected.
        if (notesByBeat.Values.Any(found => found.Any(note => !MovePlanner.IsDeadNote(note))))
        {
            MovePlanner.LeaveOutDeadNotes(notesByBeat);
        }

        var notes = notesByBeat.Values.SelectMany(found => found).ToList();
        if (problem.Length == 0)
        {
            problem = notes.Select(CheckSettable).FirstOrDefault(found => found.Length > 0) ?? "";
        }

        var plan = new List<(Beat Beat, List<NoteMove> Moves)>();
        pitchedNotes.Clear();
        if (problem.Length == 0)
        {
            problem = PlanMoves(notesByBeat, plan);
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (plan.Count == 0)
        {
            // A run that changes nothing must not count as a change: it would leave an undo step with nothing to put back (R1-C05-003).
            return EditResult.Refused(NothingToSet());
        }

        var moved = plan.SelectMany(entry => entry.Moves).Select(move => move.Note).Concat(pitchedNotes.Select(entry => entry.Note)).ToList();
        var tied = moved.Where(TieRelease.IsTied).ToList();
        var partners = tied.SelectMany(TieRelease.PartnersOf).Select(partner => partner.Beat);
        before = BeatSnapshot.Take(plan.Select(entry => entry.Beat).Concat(partners).Distinct());
        int untied = ReleaseParted(tied, plan);
        var result = MovePlanner.Write(plan, out _, SetPitchedNotes);
        if (!result.Success)
        {
            before.Restore();
            BarRules.Finish(before.Bars);
            return result;
        }

        return untied == 0 ? result : result with { Message = $"{UntiedSentence(untied)} {result.Message}".TrimEnd() };
    }

    /// <summary>
    /// Takes a tie off only where its two notes no longer go together: one of them is not changed, or gets another pitch or string.
    /// The number of held notes that lost a tie.
    /// </summary>
    private int ReleaseParted(List<Note> tied, List<(Beat Beat, List<NoteMove> Moves)> plan)
    {
        var places = plan.SelectMany(entry => entry.Moves).ToDictionary(move => move.Note, move => (move.Pitch, move.String));
        foreach (var (note, pitch) in pitchedNotes)
        {
            places[note] = (pitch, 0);
        }

        bool GoTogether(Note first, Note second) =>
            places.TryGetValue(first, out var one) && places.TryGetValue(second, out var other) && one == other;
        var cutBefore = tied.Where(note => note.IsTieDestination && (note.TieOrigin is not { } origin || !GoTogether(origin, note))).ToList();
        var cutAfter = tied.Where(note => note.TieDestination is { } next && !GoTogether(note, next)).ToList();
        int held = cutBefore.Where(note => note.TieOrigin is not null).Concat(cutAfter).Select(SkipRules.FirstOfTie).Distinct().Count();
        cutBefore.ForEach(TieRelease.ReleaseFromBefore);
        cutAfter.ForEach(TieRelease.ReleaseToAfter);
        // A held note that is struck now with another pitch; one whose tie is only cut keeps its sound.
        cutBefore.Where(note => places.TryGetValue(note, out var place) && place.Pitch != (int)note.RealValue).ToList()
            .ForEach(TieRelease.DropCarriedMoves);
        return held;
    }

    private static string UntiedSentence(int count) => count == 1
        ? "Untied 1 held note: only a part of it was selected."
        : $"Untied {count} held notes: only a part of each was selected.";

    public void Undo(Score score)
    {
        before!.Restore();
        BarRules.Finish(before.Bars);
        NoteCommand.RefreshBars(before.Bars);
    }

    /// <summary>Notes of tracks without strings keep their place and get the new written pitch.</summary>
    private void SetPitchedNotes()
    {
        foreach (var (note, pitch) in pitchedNotes)
        {
            StaffPitch.MovePitched(note, pitch);
        }
    }

    private string NothingToSet()
    {
        if (pitchClass is null)
        {
            return "Every selected note is in this octave already.";
        }

        return octave is null ? "Every selected note has this note name already." : "Every selected note has this pitch already.";
    }

    /// <summary>The note's pitch after the change.</summary>
    private int NewPitch(Note note)
    {
        int pitch = (int)note.RealValue;
        int newClass = pitchClass ?? KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave);
        return KeySpelling.PitchOf(newClass, octave ?? KeySpelling.OctaveOf(pitch));
    }

    private static string CheckSettable(Note note)
    {
        int barNumber = (int)note.Beat.Voice.Bar.Index + 1;
        if (note.Beat.Voice.Bar.Staff.IsPercussion)
        {
            return $"The note in bar {barNumber} is a drum hit, so it has no pitch to set.";
        }

        return StaffPitch.IsPlain(note) ? "" : $"The note in bar {barNumber} is a harmonic, so its pitch cannot be set here.";
    }

    private string PlanMoves(Dictionary<Beat, List<Note>> notesByBeat, List<(Beat Beat, List<NoteMove> Moves)> plan)
    {
        var placed = new Dictionary<Note, int>();
        var newPitches = notesByBeat.Values.SelectMany(notes => notes).ToDictionary(note => note, NewPitch);
        var oneString = OneStringForTies(newPitches);
        foreach (var (beat, notes) in notesByBeat)
        {
            var targets = notes.Select(note => (Note: note, Pitch: newPitches[note])).Where(target => target.Pitch != (int)target.Note.RealValue).ToList();
            if (targets.Count == 0)
            {
                continue;
            }

            if (targets.Any(target => target.Pitch is < 0 or > MusicLimits.HighestMidiNumber))
            {
                return $"The note in bar {beat.Voice.Bar.Index + 1} would leave the range of notes.";
            }

            var moves = new List<NoteMove>();
            string problem = beat.Voice.Bar.Staff.IsStringed ? MovePlanner.PlanBeat(beat, targets, moves, fixedStrings: oneString, placed: placed) : PlanPitchedBeat(beat, targets);
            if (problem.Length > 0)
            {
                return problem;
            }

            plan.Add((beat, moves));
            moves.ForEach(move => placed[move.Note] = move.String);
        }

        return CheckTiesOnOneString(placed);
    }

    /// <summary>
    /// A tie that is selected whole and cannot keep its string gets one other string that has the pitch and is free in all its beats,
    /// when there is one.
    /// </summary>
    private static Dictionary<Note, int> OneStringForTies(Dictionary<Note, int> newPitches)
    {
        var chosen = new Dictionary<Note, int>();
        var tied = newPitches.Keys.Where(note => note.Beat.Voice.Bar.Staff.IsStringed && TieRelease.IsTied(note));
        foreach (var note in tied)
        {
            var staff = note.Beat.Voice.Bar.Staff;
            int pitch = newPitches[note];
            var tie = SkipRules.TieOf(note);
            bool isWhole = tie.All(part => newPitches.TryGetValue(part, out int other) && other == pitch);
            if (chosen.ContainsKey(note) || !isWhole || StaffPitch.FretFits(staff, StaffPitch.FretFor(staff, (int)note.String, pitch)))
            {
                continue;
            }

            bool CanHold(int number)
            {
                int fret = StaffPitch.FretFor(staff, number, pitch);
                return StaffPitch.FretFits(staff, fret) && tie.All(part => StaffPitch.TrillFits(part, staff, fret) && IsStringFree(part, number, newPitches, chosen));
            }

            int free = Enumerable.Range(1, staff.Tuning.Count).Where(CanHold).OrderBy(number => Math.Abs(number - (int)note.String)).FirstOrDefault();
            if (free > 0)
            {
                tie.ForEach(part => chosen[part] = free);
            }
        }

        return chosen;
    }

    /// <summary>No note that stays, no other tie and no other voice has the string while this note sounds.</summary>
    private static bool IsStringFree(Note part, int number, Dictionary<Note, int> newPitches, Dictionary<Note, int> chosen)
    {
        bool isHeldHere = part.Beat.Notes.Any(other => other != part
            && (chosen.TryGetValue(other, out int shared) ? shared == number : !newPitches.ContainsKey(other) && (int)other.String == number));
        return !isHeldHere && !MovePlanner.StringsOfOtherVoices(part.Beat, [part], null).Contains(number);
    }

    /// <summary>Both notes of a tie that move must land on one string, or the tie could not be kept.</summary>
    private static string CheckTiesOnOneString(Dictionary<Note, int> placed)
    {
        var parted = placed.Keys.FirstOrDefault(note => note.TieDestination is { } next && placed.TryGetValue(next, out int number) && number != placed[note]);
        return parted is null
            ? ""
            : $"The held note in bar {parted.Beat.Voice.Bar.Index + 1} has no string that plays all of it, so nothing was changed.";
    }

    /// <summary>A beat of a track without strings: two notes of different pitch never get the same one (<see cref="StaffPitch.MakesTwoEqual"/>). "" or the refusal sentence.</summary>
    private string PlanPitchedBeat(Beat beat, List<(Note Note, int Pitch)> targets)
    {
        if (StaffPitch.MakesTwoEqual(beat, targets))
        {
            return $"Two notes in bar {beat.Voice.Bar.Index + 1} would have the same pitch, so nothing was changed.";
        }

        pitchedNotes.AddRange(targets);
        return "";
    }
}

/// <summary>One note's new place: its pitch, string and fret.</summary>
internal sealed record NoteMove(Note Note, int Pitch, int String, int Fret);

/// <summary>What the commands that move several selected notes to new pitches share: the selected notes, the plan of strings and frets for a beat, and the write.</summary>
internal static class MovePlanner
{
    public const string DeadNotesSentence = "Dead notes have no pitch, so nothing was changed.";

    /// <summary>True for a dead note (x) and for what is held on from one: files mark only the first note of a tie.</summary>
    public static bool IsDeadNote(Note note) => note.IsDead || (note.TieOrigin is not null && SkipRules.FirstOfTie(note).IsDead);

    /// <summary>Takes the dead notes (x) out of the selected notes: they have no pitch, so no pitch tool moves them. "" or the sentence when nothing is left.</summary>
    public static string LeaveOutDeadNotes(Dictionary<Beat, List<Note>> notesByBeat)
    {
        foreach (var (beat, notes) in notesByBeat.ToList())
        {
            notes.RemoveAll(IsDeadNote);
            if (notes.Count == 0)
            {
                notesByBeat.Remove(beat);
            }
        }

        return notesByBeat.Count == 0 ? DeadNotesSentence : "";
    }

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
            var notes = beat?.Notes.Where(note => item.IsWholeBeat || Selection.NoteKey(note) == item.NoteKey).ToList();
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

        return notesByBeat.Count == 0 ? "The selection has no notes." : "";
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
    /// fits, else goes to a free string. A string that another voice uses at the same time (at its new place, from <paramref name="placed"/>) is not free.
    /// Notes of the beat that are not listed stay where they are, except those in <paramref name="leaving"/> (on their way to another voice), whose strings are free. A dead note that is not listed gives its string up only when a listed note has no place without it. "" or the refusal sentence.
    /// </summary>
    public static string PlanBeat(
        Beat beat, IReadOnlyList<(Note Note, int Pitch)> targets, List<NoteMove> moves, IReadOnlyCollection<Note>? leaving = null,
        IReadOnlyDictionary<Note, int>? fixedStrings = null, IReadOnlyDictionary<Note, int>? placed = null)
    {
        var gone = leaving ?? [];
        var otherVoices = StringsOfOtherVoices(beat, targets.Select(target => target.Note), placed);
        var deadNotes = beat.Notes.Where(note => note.IsDead && ChordWriting.IsRemovable(note) && !gone.Contains(note) && targets.All(target => target.Note != note)).ToList();
        int before = moves.Count;
        string problem = PlaceTargets(beat, targets, moves, gone, fixedStrings, otherVoices);
        bool isInTheWay = problem.Length > 0 || moves.Skip(before).Any(move => deadNotes.Any(note => (int)note.String == move.String));
        if (deadNotes.Count == 0 || !isInTheWay)
        {
            return problem;
        }

        moves.RemoveRange(before, moves.Count - before);
        problem = PlaceTargets(beat, targets, moves, [.. gone, .. deadNotes], fixedStrings, otherVoices);
        return problem.Length > 0 ? problem : PlaceDeadNotes(beat, targets, gone, deadNotes, moves);
    }

    /// <summary>
    /// The strings the other voices use while this beat sounds: the new one of a note that is planned already, else the one it is on. A string two of
    /// these notes shared before stays as it was.
    /// </summary>
    internal static List<int> StringsOfOtherVoices(Beat beat, IEnumerable<Note> moving, IReadOnlyDictionary<Note, int>? placed)
    {
        var oldStrings = moving.Select(note => (int)note.String).ToHashSet();
        return VoiceOverlaps.Of(beat.Voice.Bar)
            .Where(pair => pair.First == beat || pair.Second == beat)
            .SelectMany(pair => (pair.First == beat ? pair.Second : pair.First).Notes)
            .Where(note => !note.IsDead && !oldStrings.Contains((int)note.String))
            .Select(note => placed is not null && placed.TryGetValue(note, out int planned) ? planned : (int)note.String)
            .ToList();
    }

    /// <summary>Puts the dead notes whose string a sounding note took on strings that are left over, on fret 0.</summary>
    private static string PlaceDeadNotes(
        Beat beat, IReadOnlyList<(Note Note, int Pitch)> targets, IReadOnlyCollection<Note> gone, List<Note> deadNotes, List<NoteMove> moves)
    {
        var used = beat.Notes.Except(targets.Select(target => target.Note)).Except(gone).Except(deadNotes).Select(note => (int)note.String)
            .Concat(moves.Select(move => move.String)).ToHashSet();
        var homeless = deadNotes.Where(note => used.Contains((int)note.String)).ToList();
        used.UnionWith(deadNotes.Except(homeless).Select(note => (int)note.String));
        foreach (var note in homeless)
        {
            int free = Enumerable.Range(1, beat.Voice.Bar.Staff.Tuning.Count).FirstOrDefault(number => !used.Contains(number));
            if (free == 0)
            {
                return $"The notes in bar {beat.Voice.Bar.Index + 1} would not fit on the free strings.";
            }

            used.Add(free);
            moves.Add(new NoteMove(note, (int)note.RealValueWithoutHarmonic, free, 0));
        }

        return "";
    }

    /// <summary>
    /// The listed notes on their new strings and frets; the other notes of the beat, but for those in <paramref name="leaving"/>, keep their strings.
    /// A chord that would get too wide for one hand is put on other strings (<see cref="MovedChordShape"/>).
    /// </summary>
    private static string PlaceTargets(
        Beat beat, IReadOnlyList<(Note Note, int Pitch)> targets, List<NoteMove> moves, IReadOnlyCollection<Note> leaving,
        IReadOnlyDictionary<Note, int>? fixedStrings, List<int> otherVoices)
    {
        int before = moves.Count;
        string problem = PlaceNoteByNote(beat, targets, moves, leaving, fixedStrings, otherVoices);
        var planned = moves.GetRange(before, moves.Count - before);
        var shape = MovedChordShape.Find(beat, targets, planned, leaving, fixedStrings, otherVoices, problem.Length == 0);
        if (shape is null)
        {
            return problem;
        }

        moves.RemoveRange(before, moves.Count - before);
        moves.AddRange(shape);
        return "";
    }

    /// <summary>Each note keeps its string when the new fret fits; the others take free strings.</summary>
    private static string PlaceNoteByNote(
        Beat beat, IReadOnlyList<(Note Note, int Pitch)> targets, List<NoteMove> moves, IReadOnlyCollection<Note> leaving,
        IReadOnlyDictionary<Note, int>? fixedStrings, List<int> otherVoices)
    {
        var staff = beat.Voice.Bar.Staff;
        var waiting = new List<(Note Note, int Pitch)>();
        var reserved = targets.Where(target => fixedStrings?.ContainsKey(target.Note) == true).Select(target => fixedStrings![target.Note]).ToHashSet();
        foreach (var (note, pitch) in targets)
        {
            if (fixedStrings is not null && fixedStrings.TryGetValue(note, out int shared))
            {
                moves.Add(new NoteMove(note, pitch, shared, StaffPitch.FretFor(staff, shared, pitch)));
                continue;
            }

            int fret = StaffPitch.FretFor(staff, (int)note.String, pitch);
            if (!reserved.Contains((int)note.String) && StaffPitch.FretFits(staff, fret) && StaffPitch.TrillFits(note, staff, fret))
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
        var taken = beat.Notes.Except(targets.Select(entry => entry.Note)).Except(leaving).Select(note => (int)note.String)
            .Concat(moves.Select(move => move.String)).Concat(otherVoices).ToHashSet();
        var pitches = waiting.Select(entry => entry.Pitch).ToList();
        bool trillTurnedDown = false;
        bool CanTake(int index, int number)
        {
            bool fits = StaffPitch.TrillFits(waiting[index].Note, staff, StaffPitch.FretFor(staff, number, pitches[index]));
            trillTurnedDown |= !fits;
            return fits;
        }

        var strings = StaffPitch.ChooseStrings(staff, pitches, taken, StaffPitch.HandPositionBefore(beat), CanTake);
        for (int index = 0; index < waiting.Count; index++)
        {
            if (strings[index] is not { } stringNumber)
            {
                return trillTurnedDown ? StaffPitch.TrillRefusal(beat) : RefusalFor(beat, pitches[index]);
            }

            moves.Add(new NoteMove(waiting[index].Note, pitches[index], stringNumber, StaffPitch.FretFor(staff, stringNumber, pitches[index])));
        }

        return "";
    }

    /// <summary>
    /// Writes the planned moves and checks every moved note sounds exactly at its new pitch; one that does not undoes the write and refuses.
    /// <paramref name="snapshot"/> holds the beats as they were, for the undo. <paramref name="alsoChange"/> is more writing of the same command, run after the moves and before the checks.
    /// <paramref name="alsoSaved"/> are further beats that writing changes, so the undo puts them back too.
    /// </summary>
    public static EditResult Write(List<(Beat Beat, List<NoteMove> Moves)> plan, out BeatSnapshot snapshot, Action? alsoChange = null, IEnumerable<Beat>? alsoSaved = null)
    {
        snapshot = BeatSnapshot.Take(plan.Select(entry => entry.Beat).Concat(alsoSaved ?? []).Distinct());
        var losses = new HandLosses();
        foreach (var (beat, moves) in plan)
        {
            moves.ForEach(move => StaffPitch.ShiftTrill(move.Note, move.Pitch - (int)move.Note.RealValueWithoutHarmonic));
            NoteCommand.PlaceNotes(beat, moves.Select(move => (move.Note, move.String, move.Fret)).ToList(), losses: losses);
        }

        alsoChange?.Invoke();
        var wrong = plan.SelectMany(entry => entry.Moves).FirstOrDefault(move => !move.Note.IsDead && (int)move.Note.RealValue != move.Pitch);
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

        string lost = losses.Sentence();
        return result.Success && lost.Length > 0 ? result with { Message = lost } : result;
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
