using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The shared steps of the tab note commands: find the beat, check the change before making it, snapshot, change,
/// finish and check the bar. Strings are alphaTab's numbers (1 = lowest, as Selection uses them); sentences count them
/// the way Guitar Pro shows them (1 = highest).
/// </summary>
public abstract class NoteCommand(BeatPosition position) : IEditCommand
{
    private BeatSnapshot? snapshot;
    private KeptSwing? keptSwing;
    private readonly WrittenRepeats repeats = new();
    private int stringCount;
    private readonly List<Note> untiedNotes = [];

    /// <summary>What a successful change has to tell the musician; "" for nothing.</summary>
    protected string Notice { get; set; } = "";

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public abstract string Description { get; }

    /// <summary>The place of the beat the command works on.</summary>
    protected BeatPosition Position => position;

    public virtual EditResult Apply(Score score)
    {
        var beat = Selection.Find(score, position);
        if (beat is null)
        {
            return EditResult.Refused("There is no such beat in this song.");
        }

        var staff = beat.Voice.Bar.Staff;
        if (NeedsStrings && !staff.IsStringed)
        {
            return EditResult.Refused($"This track has no strings: type a letter A to G, or press {EditorKeys.ShortcutOf(EditorAction.SwitchStaff)} to type on the staff.");
        }

        if (WritesNewNotes)
        {
            repeats.Write([beat.Voice.Bar]);
            beat = Selection.Find(score, position);
        }

        stringCount = staff.Tuning.Count;
        untiedNotes.Clear();
        Notice = "";
        string problem = beat is null ? "There is no such beat in this song." : Check(beat);
        if (beat is null || problem.Length > 0)
        {
            repeats.Undo();
            return EditResult.Refused(problem);
        }

        // A tied note is untied first (in the same undo step); its partners change too, so they are saved as well.
        var untied = untiedNotes.Distinct().ToList();
        var partners = untied.SelectMany(TieRelease.PartnersOf).Select(partner => partner.Beat).Where(other => other != beat);
        snapshot = BeatSnapshot.Take(partners.Distinct().Prepend(beat));
        keptSwing = KeptSwing.Take(snapshot.Bars);
        var struckAnew = untied.Where(note => note.IsTieDestination && GivesAnotherPitch(note)).ToList();
        untied.ForEach(TieRelease.Release);
        struckAnew.ForEach(TieRelease.DropCarriedMoves);
        Change(beat);
        var result = BarRules.FinishAndCheck(snapshot);
        if (result.Success)
        {
            keptSwing.Settle(snapshot.Bars);
            RefreshBars(snapshot.Bars);
        }
        else
        {
            repeats.Undo();
        }

        return repeats.AddTo(result.Success && Notice.Length > 0 ? result with { Message = Notice } : result);
    }

    public virtual void Undo(Score score)
    {
        keptSwing?.Undo();
        keptSwing = null;
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        RefreshBars(snapshot.Bars);
        repeats.Undo();
    }

    /// <summary>
    /// True when the command can put a new note into a bar; a command that only changes or removes a note that is there finds none in a bar with
    /// a percent sign, and leaves the sign.
    /// </summary>
    protected virtual bool WritesNewNotes => true;

    /// <summary>
    /// A natural harmonic keeps its fret twice: it is drawn and played from HarmonicValue, so that follows a new fret. On a fret where
    /// no harmonic rings the note becomes a plain one.
    /// </summary>
    private protected static void KeepNaturalHarmonic(Note note)
    {
        if (note.HarmonicType != HarmonicType.Natural)
        {
            return;
        }

        bool rings = HarmonicPitches.Rings(note.Fret);
        note.HarmonicType = rings ? HarmonicType.Natural : HarmonicType.None;
        note.HarmonicValue = rings ? note.Fret : 0;
    }

    /// <summary>Whether the change gives this note, which is there already, another pitch. A change that keeps the pitch keeps its bend.</summary>
    protected virtual bool GivesAnotherPitch(Note note) => false;

    /// <summary>Whether the command works on strings (true); the drum commands work on a track without strings.</summary>
    protected virtual bool NeedsStrings => true;

    /// <summary>"" when the change can be made, else the refusal sentence. Changes nothing.</summary>
    protected abstract string Check(Beat beat);

    protected abstract void Change(Beat beat);

    /// <summary>The string as Guitar Pro numbers it (1 = highest string).</summary>
    protected int StringLabel(int stringNumber) => stringCount - stringNumber + 1;

    protected string CheckStringExists(int stringNumber) =>
        stringNumber >= 1 && stringNumber <= stringCount ? "" : "This track has no such string.";

    protected string CheckStringFree(Beat beat, int stringNumber) =>
        beat.GetNoteOnString(stringNumber) is null ? "" : $"String {StringLabel(stringNumber)} already has a note on this beat.";

    /// <summary>The note to change: it must exist. A tied note is untied before the change (a tie never blocks a direct edit).</summary>
    protected string CheckChangeable(Beat beat, int stringNumber) =>
        CheckChangeable(beat.GetNoteOnString(stringNumber), $"String {StringLabel(stringNumber)} has no note on this beat.");

    /// <summary>The same for a note found another way (by pitch on a track without strings): <paramref name="whenMissing"/> when there is none.</summary>
    protected string CheckChangeable(Note? note, string whenMissing)
    {
        if (note is null)
        {
            return whenMissing;
        }

        if (TieRelease.IsTied(note))
        {
            untiedNotes.Add(note);
        }

        return "";
    }

    /// <summary>Puts a new note on the beat; a rest or empty beat becomes a note beat of the same length.</summary>
    /// <param name="ids">The command's <see cref="IdSource"/>: the song is scanned for the next free id once and not for each note.</param>
    internal static Note AddNote(Beat beat, int stringNumber, int fret, IdSource ids)
    {
        var note = new Note { String = stringNumber, Fret = fret, Id = ids.TakeNoteId() };
        beat.IsEmpty = false;
        // A dead slap would be played in place of the note.
        beat.DeadSlapped = false;
        beat.AddNote(note);
        return note;
    }

    /// <summary>The loudness a note with no source note gets on this beat: that of the notes already on it, else the beat's own dynamics.</summary>
    internal static DynamicValue DynamicsAt(Beat beat) => beat.Notes.Count > 0 ? beat.Notes[0].Dynamics : beat.Dynamics;

    /// <summary>Gives a new note the loudness and techniques of the note it comes from: dynamics, the exact MIDI values, palm mute, let ring, staccato, accent and ghost.</summary>
    internal static void CopySound(Note from, Note to)
    {
        to.Dynamics = from.Dynamics;
        NotePerformances.Copy(from, to);
        to.IsPalmMute = from.IsPalmMute;
        to.IsLetRing = from.IsLetRing;
        to.IsStaccato = from.IsStaccato;
        to.Accentuated = from.Accentuated;
        to.IsGhost = from.IsGhost;
    }

    /// <summary>
    /// What a small note (flam, grace note) takes from the note it leads to, so it is as loud and starts as early or late: loudness, exact velocity,
    /// start shift with its swing part and the ghost mark. Length, pitch curve, keyswitch, let ring and accent belong to the main note.
    /// </summary>
    internal static void CopySmallNoteSound(Note from, Note to)
    {
        to.Dynamics = from.Dynamics;
        to.IsGhost = from.IsGhost;
        if (NotePerformances.Get(from) is { } values)
        {
            NotePerformances.Set(to, new NotePerformance(values.Velocity, values.OffsetTicks, SwingTicks: values.SwingTicks));
        }
    }

    /// <summary>
    /// A typed or clicked note sounds like the music around it. In a chord it takes the exact velocity and the start shift of the nearest struck note (on a
    /// drum beat of the loudest hit). On a beat of its own it takes only the exact velocity of the struck note before it, unless another loudness mark was
    /// set in between. A source without exact values gives none, so a song with loudness marks stays as it is.
    /// </summary>
    internal static void TakeSurroundingSound(Note added)
    {
        var struck = added.Beat.Notes.Where(note => note != added && !note.IsTieDestination).ToList();
        if (struck.Count == 0)
        {
            TakeVelocityFromBefore(added);
            return;
        }

        if (NotePerformances.Get(NearestOf(struck, added)) is { } values)
        {
            NotePerformances.Set(added, new NotePerformance(values.Velocity, values.OffsetTicks, SwingTicks: values.SwingTicks));
        }
    }

    private static void TakeVelocityFromBefore(Note added)
    {
        var before = BarRules.BeatBefore(added.Beat);
        while (before is not null && before.Notes.Count == 0)
        {
            before = BarRules.BeatBefore(before);
        }

        if (before is null)
        {
            return;
        }

        var struck = before.Notes.Where(note => !note.IsTieDestination).ToList();
        // A held note sounds as loud as the note it is held from.
        var source = SkipRules.FirstOfTie(NearestOf(struck.Count > 0 ? struck : [.. before.Notes], added));
        if (source.Beat.Dynamics == added.Beat.Dynamics && NotePerformances.Get(source)?.Velocity is { } velocity)
        {
            NotePerformances.Set(added, new NotePerformance(Velocity: velocity));
        }
    }

    /// <summary>The note on the nearest string, without strings of the nearest pitch, of two equally near ones the lower; on drums the loudest hit.</summary>
    private static Note NearestOf(List<Note> notes, Note added)
    {
        var staff = added.Beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return notes.MaxBy(VelocityNotes.Of)!;
        }

        return staff.IsStringed
            ? notes.OrderBy(note => Math.Abs(note.String - added.String)).ThenBy(note => note.String).First()
            : notes.OrderBy(note => Math.Abs(note.RealValue - added.RealValue)).ThenBy(note => note.RealValue).First();
    }

    /// <summary>alphaTab's numbers new notes from one shared counter; the saved file needs every id once, so take the next free one.</summary>
    internal static double NextNoteId(Beat beat) => NextNoteId(beat.Voice.Bar.Staff.Track.Score);

    /// <summary>The next free note id of the song: one more than the highest one (0 when the song has no note).</summary>
    internal static double NextNoteId(Score score)
    {
        // This scan runs on every edit of a long song: plain loops, one track on each thread (the scan only reads).
        double highest = score.Tracks.AsParallel().Select(HighestNoteId).DefaultIfEmpty(-1).Max();
        return highest + 1;
    }

    private static double HighestNoteId(Track track)
    {
        double highest = -1;
        foreach (var staff in track.Staves)
        {
            foreach (var bar in staff.Bars)
            {
                foreach (var voice in bar.Voices)
                {
                    foreach (var beat in voice.Beats)
                    {
                        foreach (var note in beat.Notes)
                        {
                            highest = Math.Max(highest, note.Id);
                        }
                    }
                }
            }
        }

        return highest;
    }

    /// <summary>
    /// A copy of a beat starts with note numbers from alphaTab's own counter, which would make the next free number depend on how often the song was edited;
    /// take those numbers out, then give the copied notes the next free ones.
    /// </summary>
    internal static void RenumberCopiedNotes(IEnumerable<Beat> copies, IdSource ids)
    {
        var copiedNotes = copies.SelectMany(beat => beat.Notes).ToList();
        foreach (var note in copiedNotes)
        {
            note.Id = -1;
        }

        copiedNotes.ForEach(note => note.Id = ids.TakeNoteId());
    }

    /// <summary>
    /// Moves every note of a beat onto a beat of the same time in another voice or staff. That beat is a note beat then: no longer empty space, which is
    /// neither drawn nor played, and, when it stood for the whole bar, written as long as the beat the notes come from.
    /// </summary>
    internal static void MoveNotes(Beat source, Beat target)
    {
        if (target.IsFullBarRest)
        {
            target.Duration = source.Duration;
            target.Dots = source.Dots;
            target.TupletNumerator = source.TupletNumerator;
            target.TupletDenominator = source.TupletDenominator;
        }

        target.IsEmpty = false;
        foreach (var note in source.Notes.ToList())
        {
            source.RemoveNote(note);
            target.AddNote(note);
        }
    }

    internal static void NumberNotes(Beat beat)
    {
        for (int index = 0; index < beat.Notes.Count; index++)
        {
            beat.Notes[index].Index = index;
        }
    }

    /// <summary>
    /// Puts the notes of one beat on new strings with new frets. The beat finds notes by string, so every note is taken
    /// out before its string changes and put back after (two notes may swap strings).
    /// </summary>
    /// <param name="losses">Gets the barre line and finger numbers that could not follow the notes.</param>
    internal static void PlaceNotes(Beat beat, IReadOnlyList<(Note Note, int String, int Fret)> moves, int stringShift = 0, HandLosses? losses = null)
    {
        var before = BarreLine.PlacesOf(beat);
        foreach (var move in moves)
        {
            beat.RemoveNote(move.Note);
        }

        foreach (var (note, stringNumber, fret) in moves)
        {
            note.String = stringNumber;
            note.Fret = fret;
            beat.AddNote(note);
        }

        NumberNotes(beat);
        (losses ?? new HandLosses()).Follow(beat, before, stringShift);
    }

    /// <summary>Voice.Finish (done by BarRules) leaves the bar's own flags (empty, filled voices) as they were; Bar.Finish brings them up to date.</summary>
    internal static void RefreshBars(IEnumerable<Bar> bars)
    {
        var settings = ScoreReader.CreateAlphaTabSettings();
        var barList = bars.ToList();
        BarRules.FinishWholeBars(barList, settings);
        // Finishing a bar a second time gives a chain of hammer-ons a second arc, so the arcs are set once more.
        NoteLinks.RedrawArcs(barList, settings);
    }
}

/// <summary>Sets the fret of the note on a string, or adds a note there (a click on an empty tab line places fret 0).</summary>
public sealed class SetFretCommand(BeatPosition position, int stringNumber, int fret) : NoteCommand(position)
{
    public override string Description => $"Set fret {fret} on string {StringLabel(stringNumber)}";

    protected override bool GivesAnotherPitch(Note note) => fret != (int)note.Fret;

    protected override string Check(Beat beat)
    {
        string problem = CheckStringExists(stringNumber);
        if (problem.Length > 0 || beat.GetNoteOnString(stringNumber) is not { } note)
        {
            return problem;
        }

        return StaffPitch.TrillFits(note, beat.Voice.Bar.Staff, fret) ? CheckChangeable(beat, stringNumber) : StaffPitch.TrillRefusal(beat);
    }

    protected override void Change(Beat beat)
    {
        var note = beat.GetNoteOnString(stringNumber);
        if (note is null)
        {
            TakeSurroundingSound(AddNote(beat, stringNumber, fret, IdSource.For(beat)));
            return;
        }

        StaffPitch.ShiftTrill(note, fret - (int)note.Fret);
        note.Fret = fret;
        // A muted hit never shows or plays its number, so who types one wants a sounding note.
        note.IsDead = false;
        BarreLine.TakeFingerOffOpenString(note);
        KeepNaturalHarmonic(note);
    }
}

/// <summary>Changes the fret of a placed note on its string, or moves it to another string with a new fret.</summary>
public sealed class MoveNoteCommand : NoteCommand
{
    private readonly int fromString;
    private readonly int toString;
    private readonly Func<int, int> newFret;
    private readonly string what;
    private StringPlace? otherString;

    private MoveNoteCommand(BeatPosition position, int fromString, int toString, Func<int, int> newFret, string what)
        : base(position)
    {
        this.fromString = fromString;
        this.toString = toString;
        this.newFret = newFret;
        this.what = what;
    }

    public override string Description => $"{what} on string {StringLabel(fromString)}";

    protected override bool WritesNewNotes => false;

    protected override bool GivesAnotherPitch(Note note) => toString == fromString && newFret((int)note.Fret) != (int)note.Fret;

    /// <summary>The note keeps its string and gets this fret.</summary>
    public static MoveNoteCommand ToFret(BeatPosition position, int stringNumber, int fret) =>
        new(position, stringNumber, stringNumber, _ => fret, $"Move note to fret {fret}");

    /// <summary>The note keeps its string and goes up (positive) or down (negative) by this many frets.</summary>
    public static MoveNoteCommand ByFrets(BeatPosition position, int stringNumber, int frets) =>
        new(position, stringNumber, stringNumber, oldFret => oldFret + frets, frets > 0 ? "Raise note" : "Lower note");

    /// <summary>The note goes to another string with the given fret.</summary>
    public static MoveNoteCommand ToOtherString(BeatPosition position, int fromString, int toString, int fret) =>
        new(position, fromString, toString, _ => fret, "Move note to another string");

    /// <summary>The same for the place found for the note (<see cref="StringPlace"/>), which may set or take off its harmonic.</summary>
    internal static MoveNoteCommand ToPlace(BeatPosition position, int fromString, int toString, StringPlace place) =>
        new(position, fromString, toString, _ => place.Fret, "Move note to another string") { otherString = place };

    protected override string Check(Beat beat)
    {
        string problem = CheckStringExists(toString);
        if (problem.Length == 0)
        {
            problem = CheckChangeable(beat, fromString);
        }

        if (problem.Length == 0 && toString != fromString)
        {
            problem = CheckStringFree(beat, toString);
        }

        var staff = beat.Voice.Bar.Staff;
        if (problem.Length == 0 && beat.GetNoteOnString(fromString) is { } note && !StaffPitch.TrillFits(note, staff, newFret((int)note.Fret)))
        {
            return StaffPitch.TrillRefusal(beat);
        }

        return problem;
    }

    protected override void Change(Beat beat)
    {
        var note = beat.GetNoteOnString(fromString)!;
        int fret = newFret((int)note.Fret);
        var staff = beat.Voice.Bar.Staff;
        StaffPitch.ShiftTrill(note, StaffPitch.OpenPitch(staff, toString) + fret - StaffPitch.OpenPitch(staff, fromString) - (int)note.Fret);
        if (toString == fromString)
        {
            note.Fret = fret;
            BarreLine.TakeFingerOffOpenString(note);
        }
        else
        {
            var losses = new HandLosses();
            PlaceNotes(beat, [(note, toString, fret)], losses: losses);
            otherString?.SetHarmonic(note);
            Notice = string.Join(" ", new[] { losses.Sentence(), otherString?.Notice ?? "" }.Where(sentence => sentence.Length > 0));
        }

        KeepNaturalHarmonic(note);
    }
}

/// <summary>
/// Removes one note of a chord, named by its <see cref="Selection.NoteKey"/>: the string on a track with strings, else the pitch
/// (drums, piano). A beat left without notes is a rest of the same length.
/// </summary>
public sealed class RemoveNoteCommand(BeatPosition position, int noteKey) : NoteCommand(position)
{
    private bool isStringed = true;

    public override string Description => isStringed ? $"Remove note on string {StringLabel(noteKey)}" : "Remove note";

    /// <summary>Set by a command that takes the emptied grace beats out itself, after its last step.</summary>
    internal bool KeepsEmptyGraceBeats { get; init; }

    /// <summary>Set by a command that looks for the hammer-ons that lose their next note itself, over all the notes it deletes.</summary>
    internal bool LeavesLostMarksToCaller { get; init; }

    private readonly EmptyGraceBeats graces = new();

    public override EditResult Apply(Score score)
    {
        // Looked for before the change, while the note is still there.
        var lostHammerOns = LeavesLostMarksToCaller ? null : LostHammerOns.Of(NamedNotes(score));
        var result = base.Apply(score);
        if (result.Success && !KeepsEmptyGraceBeats)
        {
            graces.TakeOut([Selection.Find(score, Position)!]);
        }

        return result.Success && lostHammerOns is not null ? lostHammerOns.DropAndSay(result) : result;
    }

    private List<Note> NamedNotes(Score score) =>
        Selection.Find(score, Position) is { } beat && Selection.NoteByKey(beat, noteKey) is { } note ? [note] : [];

    public override void Undo(Score score)
    {
        graces.PutBack();
        base.Undo(score);
    }

    protected override bool NeedsStrings => false;

    protected override bool WritesNewNotes => false;

    protected override string Check(Beat beat)
    {
        isStringed = beat.Voice.Bar.Staff.IsStringed;
        return isStringed ? CheckChangeable(beat, noteKey) : CheckChangeable(Selection.NoteByKey(beat, noteKey), "This beat has no such note.");
    }

    protected override void Change(Beat beat)
    {
        var note = Selection.NoteByKey(beat, noteKey)!;
        StrumSettings.CloseUp(beat, [note]);
        beat.RemoveNote(note);
        NumberNotes(beat);
        if (beat.Notes.Count == 0)
        {
            BeatEffects.ClearNoteMarks(beat);
        }
    }
}

/// <summary>Adds a note on a free string of the beat (the chord grows); refused when the string has a note.</summary>
public sealed class AddChordNoteCommand(BeatPosition position, int stringNumber, int fret) : NoteCommand(position)
{
    public override string Description => $"Add fret {fret} on string {StringLabel(stringNumber)}";

    protected override string Check(Beat beat)
    {
        string problem = CheckStringExists(stringNumber);
        return problem.Length > 0 ? problem : CheckStringFree(beat, stringNumber);
    }

    protected override void Change(Beat beat) => TakeSurroundingSound(AddNote(beat, stringNumber, fret, IdSource.For(beat)));
}

/// <summary>
/// The next free beat, note and voice ids of one command. The song is scanned for the highest id once, at the first id asked for, then the ids count up
/// (the same numbers one scan for each new beat or note gives, as long as the command removes no beat or note that holds the highest id).
/// A command makes its own source in Apply, so Redo scans the song as it was and gets the same ids as the first run.
/// </summary>
public sealed class IdSource(Score score)
{
    private double? nextBeatId;
    private double? nextNoteId;
    private double? nextVoiceId;

    public static IdSource For(Beat beat) => new(beat.Voice.Bar.Staff.Track.Score);

    /// <summary>Scans the song now, for a command that removes beats before it asks for the first id (the scan has to see them, as a scan for each new beat did).</summary>
    public IdSource ScanNow()
    {
        nextBeatId = RhythmCommand.NextBeatId(score);
        nextNoteId = NoteCommand.NextNoteId(score);
        return this;
    }

    public double TakeBeatId()
    {
        double id = nextBeatId ?? RhythmCommand.NextBeatId(score);
        nextBeatId = id + 1;
        return id;
    }

    public double TakeNoteId()
    {
        double id = nextNoteId ?? NoteCommand.NextNoteId(score);
        nextNoteId = id + 1;
        return id;
    }

    public double TakeVoiceId()
    {
        double id = nextVoiceId ?? AddVoiceCommand.NextVoiceId(score);
        nextVoiceId = id + 1;
        return id;
    }
}
