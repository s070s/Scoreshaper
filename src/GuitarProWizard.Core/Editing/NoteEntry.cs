using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Several commands that undo as one step: a note entry is the new bar (at the end of the song), the rest of the
/// beat's length and the note. A step that is refused takes back the steps before it and the song stays as it was.
/// <paramref name="moreSteps"/> are the steps that are known only when the others are done.
/// </summary>
public sealed class EntryCommand(IReadOnlyList<IEditCommand> steps, IEditCommand? namedBy = null, Func<Score, IReadOnlyList<IEditCommand>>? moreSteps = null) : IEditCommand
{
    private readonly List<IEditCommand> done = [];

    /// <summary>The marks that led into a note that is typed over: emptying its beat takes them off, so they are given back at the end.</summary>
    internal TypedOverJoins? Joins { get; init; }

    /// <summary>One command of steps that were applied already, for one Undo of them all.</summary>
    internal static EntryCommand OfDone(IReadOnlyList<IEditCommand> steps)
    {
        var joined = new EntryCommand(steps);
        joined.done.AddRange(steps);
        return joined;
    }

    /// <summary>The note's step names the entry ("Set fret 5 on string 6"), else the last step.</summary>
    public string Description => (namedBy ?? steps[^1]).Description;

    public EditResult Apply(Score score)
    {
        done.Clear();
        var changedBars = new List<int>();
        var refusal = Run(score, steps, changedBars) ?? (moreSteps is null ? null : Run(score, moreSteps(score), changedBars));
        // Music pushed into a bar with a percent sign is the one thing a step says that the musician must hear.
        string message = string.Join(" ", done.OfType<InsertBeatCommand>().Select(step => step.WrittenOutMessage).Where(sentence => sentence.Length > 0));
        if (refusal is not null)
        {
            return refusal;
        }

        if (Joins is not null)
        {
            string lost = Joins.GiveBack(score, changedBars);
            message = string.Join(" ", new[] { message, lost }.Where(sentence => sentence.Length > 0));
        }

        return EditResult.Done(changedBars.Distinct().Order().ToList()) with { Message = message };
    }

    public void Undo(Score score)
    {
        for (int index = done.Count - 1; index >= 0; index--)
        {
            done[index].Undo(score);
        }

        Joins?.Restore(score);
    }

    /// <summary>Null when every step was done, else the refusal, with every step taken back.</summary>
    private EditResult? Run(Score score, IReadOnlyList<IEditCommand> toRun, List<int> changedBars)
    {
        foreach (var step in toRun)
        {
            var result = step.Apply(score);
            if (!result.Success)
            {
                Undo(score);
                return result;
            }

            done.Add(step);
            changedBars.AddRange(result.ChangedBars);
        }

        return null;
    }
}

/// <summary>
/// The hammer-ons, pull-offs, shift slides and legato slides that lead into a beat on strings, as they stand before a note is typed over it. Only places
/// and plain values are kept, as this stays in the Undo list.
/// </summary>
internal sealed class TypedOverJoins
{
    private sealed record Join(BeatPosition From, int StringNumber, bool IsHammerPullOrigin, SlideOutType SlideOutType);

    private readonly BeatPosition position;
    private readonly List<Join> joins;

    private TypedOverJoins(BeatPosition position, List<Join> joins)
    {
        this.position = position;
        this.joins = joins;
    }

    public static TypedOverJoins? Into(Beat beat, BeatPosition position)
    {
        if (!beat.Voice.Bar.Staff.IsStringed)
        {
            return null;
        }

        var origins = beat.Notes.SelectMany(note => new[] { note.HammerPullOrigin, note.SlideOrigin }).OfType<Note>().Distinct();
        var joins = origins.Where(origin => origin.Beat != beat)
            .Select(origin => new Join(BeatPosition.Of(origin.Beat), (int)origin.String, origin.IsHammerPullOrigin, origin.SlideOutType)).ToList();
        return joins.Count == 0 ? null : new TypedOverJoins(position, joins);
    }

    /// <summary>
    /// Gives each mark back when the typed beat has a note on its string, else takes it off, so it does not lead to a far note. Adds the bars of the
    /// marked notes to <paramref name="changedBars"/>; returns the sentence about the marks that went, or "".
    /// </summary>
    public string GiveBack(Score score, List<int> changedBars)
    {
        var typed = Selection.Find(score, position)!;
        int lost = 0;
        foreach (var join in joins)
        {
            var origin = OriginOf(score, join);
            bool stays = typed.GetNoteOnString(join.StringNumber) is not null;
            lost += stays ? 0 : 1;
            origin.IsHammerPullOrigin = stays && join.IsHammerPullOrigin;
            // A slide that leads nowhere (a fall off the note) is not one of these and stays.
            bool isLostSlide = !stays && join.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;
            origin.SlideOutType = isLostSlide ? SlideOutType.None : join.SlideOutType;
            if (!stays)
            {
                RetrogradeCommand.ClearLinks(origin);
            }

            changedBars.Add(join.From.Bar);
        }

        Finish(score, typed);
        return LooseJoins.Sentence(lost);
    }

    /// <summary>After an undo: the marks as they were, and the bars linked again.</summary>
    public void Restore(Score score)
    {
        foreach (var join in joins)
        {
            var origin = OriginOf(score, join);
            origin.IsHammerPullOrigin = join.IsHammerPullOrigin;
            origin.SlideOutType = join.SlideOutType;
        }

        Finish(score, Selection.Find(score, position)!);
    }

    private static Note OriginOf(Score score, Join join) => Selection.Find(score, join.From)!.GetNoteOnString(join.StringNumber)!;

    private void Finish(Score score, Beat typed)
    {
        var bars = joins.Select(join => Selection.Find(score, join.From)!.Voice.Bar).Append(typed.Voice.Bar).Distinct().ToList();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }
}

/// <summary>
/// A beat with notes that is held on, as it stands before a note is typed onto it: a new note is held on with the others, and a corrected fret
/// stays held on. A later beat is a part of the whole beat only when all its notes come from the part before and all of that part's notes go on.
/// </summary>
internal sealed class HeldBeat
{
    private readonly BeatPosition position;
    private readonly Func<BeatPosition, IEditCommand> makeNote;
    private readonly Dictionary<int, double> notesBefore;
    private readonly List<BeatPosition> wholeParts;
    private readonly Dictionary<int, List<BeatPosition>> partsOfNote;

    public HeldBeat(Beat beat, BeatPosition position, Func<BeatPosition, IEditCommand> makeNote)
    {
        this.position = position;
        this.makeNote = makeNote;
        notesBefore = beat.Notes.ToDictionary(Selection.NoteKey, Sound);
        wholeParts = Parts(beat, IsWholePart);
        partsOfNote = notesBefore.Keys.ToDictionary(key => key, key => Parts(beat, (next, previous) => IsHeldOn(Selection.NoteByKey(next, key), previous)));
    }

    /// <summary>The steps after the note: nothing unless exactly one note was added or changed.</summary>
    public IReadOnlyList<IEditCommand> Steps(Score score)
    {
        var notes = Selection.Find(score, position)!.Notes;
        var changed = notes.Where(note => !notesBefore.TryGetValue(Selection.NoteKey(note), out double sound) || sound != Sound(note)).ToList();
        bool isAllThere = notesBefore.Keys.All(key => notes.Any(note => Selection.NoteKey(note) == key));
        if (!isAllThere || changed.Count != 1)
        {
            return [];
        }

        var note = changed[0];
        int key = Selection.NoteKey(note);
        bool isStringed = note.Beat.Voice.Bar.Staff.IsStringed;
        var parts = partsOfNote.GetValueOrDefault(key) ?? wholeParts;
        return parts.SelectMany(part => new[]
        {
            isStringed ? new SetFretCommand(part, (int)note.String, (int)note.Fret) : makeNote(part),
            new TieCommand([part], onlyString: key),
        }).ToList();
    }

    private static double Sound(Note note) => note.Beat.Voice.Bar.Staff.IsStringed ? note.Fret : note.RealValue;

    private static bool IsHeldOn(Note? note, Beat previous) => note is { IsTieDestination: true } && note.TieOrigin?.Beat == previous;

    private static bool IsWholePart(Beat next, Beat previous) =>
        next.Notes.Count == previous.Notes.Count && next.Notes.All(note => IsHeldOn(note, previous));

    private static List<BeatPosition> Parts(Beat first, Func<Beat, Beat, bool> isPart)
    {
        var parts = new List<BeatPosition>();
        var previous = first;
        while (previous.NextBeat is { Notes.Count: > 0 } next && isPart(next, previous))
        {
            parts.Add(BeatPosition.Of(next));
            previous = next;
        }

        return parts;
    }
}

/// <summary>
/// Puts a rest of the length in front of the beat and pushes the music of the track later (insert mode): what no longer
/// fits in its bar moves to the start of the next bar and so on, and a bar is added in all tracks when the last bar
/// overflows. A note moves whole; a rest may be cut at the bar end. Rests that only fill silent bars are dropped, so
/// silence never adds bars. A tuplet group moves as one piece (never split by a bar line), a tied note stays next to the
/// note it is tied to (the pair moves on together, also over a bar line), and the other voices stay where they are: only
/// the cursor's voice is pushed (<see cref="VoiceFlow"/>). Refused: a cursor inside a tuplet or on a tied note, and a piece
/// that cannot fit its bar. Grace notes stay with their note: the rest goes in front of them.
/// </summary>
public sealed class InsertBeatCommand(BeatPosition position, Duration length) : IEditCommand
{
    /// <summary>The dots of the new beat.</summary>
    public int Dots { get; init; }

    private const string InsideTuplet = "Insert mode cannot split a tuplet: put the cursor on its first note.";
    private const string OnTiedNote = "Insert mode cannot split a tie: put the cursor on the first note of the tie.";

    private VoiceFlow? flow;
    private RestCommand? ontoUnusedBar;
    private readonly WrittenRepeats repeats = new();

    public string Description => $"Insert beat 1/{(int)length}";

    /// <summary>What the push said about bars with a percent sign it wrote out; "" for none.</summary>
    internal string WrittenOutMessage => flow?.WrittenOutMessage ?? "";

    /// <summary>The note typed onto the new beat; where a bar line cuts the beat, the note is held over all its pieces.</summary>
    public IEditCommand? Note { get; init; }

    /// <summary>The number where a beat put in "at" this beat goes: in front of the grace notes that lead to it (or that it is one of).</summary>
    internal static int PlaceBeforeGraces(Beat beat)
    {
        int place = (int)beat.Index;
        while (place > 0 && beat.Voice.Beats[place - 1].GraceType != GraceType.None)
        {
            place--;
        }

        return place;
    }

    public EditResult Apply(Score score)
    {
        var beat = Selection.Find(score, position);
        if (beat is null)
        {
            return EditResult.Refused("There is no such beat in this song.");
        }

        if (length < Duration.Whole || length > Duration.SixtyFourth)
        {
            return EditResult.Refused("A length goes from a 1/1 note to a 1/64 note.");
        }

        repeats.Write([beat.Voice.Bar]);
        beat = Selection.Find(score, position);
        if (beat is null)
        {
            repeats.Undo();
            return EditResult.Refused("There is no such beat in this song.");
        }

        var result = InsertAt(score, beat);
        if (!result.Success)
        {
            repeats.Undo();
        }

        return repeats.AddTo(result);
    }

    private EditResult InsertAt(Score score, Beat beat)
    {
        // A bar the track does not play has nothing to push: the rest takes the stand-in's place.
        ontoUnusedBar = BarRebuild.IsUnused(beat.Voice) ? RestCommand.ToRest([position], length) : null;
        if (ontoUnusedBar is not null)
        {
            return WriteNote(score, ontoUnusedBar.Apply(score));
        }

        flow = VoiceFlow.For(beat, out string problem);
        if (flow is null)
        {
            return EditResult.Refused(problem);
        }

        var start = flow.Start;
        int insertIndex = PlaceBeforeGraces(beat);
        // The checks look at the main note: the one behind the grace notes.
        int mainIndex = (int)beat.Index;
        while (mainIndex + 1 < start.Count && beat.Voice.Beats[mainIndex].GraceType != GraceType.None)
        {
            mainIndex++;
        }

        bool isInsideTuplet = insertIndex > 0 && start[mainIndex].Group is not null && start[mainIndex].Group == start[insertIndex - 1].Group;
        if (isInsideTuplet || start[mainIndex].IsTieDestination)
        {
            return EditResult.Refused(isInsideTuplet ? InsideTuplet : OnTiedNote);
        }

        // The new beat is followed to its pieces only when a note goes onto it: a rest that is cut may lose what runs into silent bars.
        start.Insert(insertIndex, VoiceFlow.Slot.NewRest(length, Dots) with { IsPutIn = Note is not null });
        problem = flow.Plan();
        return problem.Length > 0 ? EditResult.Refused(problem) : WriteNote(score, flow.Apply(score));
    }

    public void Undo(Score score)
    {
        Note?.Undo(score);
        UndoInsert(score);
        repeats.Undo();
    }

    private void UndoInsert(Score score)
    {
        if (ontoUnusedBar is not null)
        {
            ontoUnusedBar.Undo(score);
            return;
        }

        flow!.Undo(score);
    }

    /// <summary>Writes the note onto the first piece and holds it over the other pieces, as a length change cuts a note.</summary>
    private EditResult WriteNote(Score score, EditResult inserted)
    {
        if (!inserted.Success || Note is null)
        {
            return inserted;
        }

        var written = Note.Apply(score);
        if (!written.Success)
        {
            UndoInsert(score);
            return written;
        }

        var pieces = flow?.PutIn ?? [];
        if (ontoUnusedBar is not null || pieces.Count < 2)
        {
            return inserted;
        }

        var first = pieces[0];
        var ids = new IdSource(score);
        var held = new List<Beat> { first };
        foreach (var rest in pieces.Skip(1))
        {
            var voice = rest.Voice;
            int at = voice.Beats.IndexOf(rest);
            voice.Beats.RemoveAt(at);
            var copy = RhythmCommand.InsertCopy(voice, at, first, rest.Duration, (int)rest.Dots, tied: true, ids);
            copy.Automations.Clear(); // a sound, volume or pan change stays at its time, on the first piece
            held.Add(copy);
        }

        CutPieces.Share(held);
        var bars = held.Select(beat => beat.Voice.Bar).Distinct().ToList();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
        return inserted;
    }
}

/// <summary>
/// Fills the rest of a short bar's voice with rests of the length (the bar end gets the shorter rests that remain), or with rests grouped by the
/// time signature (<see cref="RestGrouping"/>) when <paramref name="isGrouped"/> is set (the length is then not used).
/// </summary>
public sealed class FillBarCommand(BeatPosition position, Duration length, bool isGrouped = false) : IEditCommand
{
    private Voice? voice;
    private int added;
    private NoteMarks? marks;

    /// <summary>After Apply: how many notes held into the next bar are struck again, as the new rests stand before them.</summary>
    internal int StruckNotes { get; private set; }

    public string Description => $"Fill bar with rests 1/{(int)length}";

    public EditResult Apply(Score score)
    {
        var beat = Selection.Find(score, position);
        if (beat is null)
        {
            return EditResult.Refused("There is no such beat in this song.");
        }

        var place = BeatPosition.Of(beat);
        var shortBar = BarRules.FindLengthProblems(score).FirstOrDefault(problem =>
            (problem.TrackIndex, problem.StaffIndex, problem.BarIndex, problem.VoiceIndex) == (place.Track, place.Staff, place.Bar, place.Voice) && !problem.IsTooLong);
        if (shortBar is null)
        {
            return EditResult.Refused("This bar is already full.");
        }

        voice = beat.Voice;
        double gap = shortBar.ExpectedTicks - shortBar.ActualTicks;
        var (tripletRests, tripletTicks) = RestsToCompleteTuplet(voice, gap);
        // Rounded once, from the exact lengths: a note of a 7:4 group ends between two ticks.
        int left = Math.Max(0, (int)Math.Round(gap - tripletTicks));
        int start = (int)Math.Round(shortBar.ActualTicks + tripletTicks);
        int lengthTicks = BeatChunker.TicksPerWhole / (int)length;
        var pieces = isGrouped
            ? RestGrouping.Pieces(voice.Bar.MasterBar, start, left)
            : Enumerable.Repeat((Duration: length, Dots: 0), left / lengthTicks)
                .Concat(BeatChunker.RestPieces(left % lengthTicks).Select(piece => (piece.Duration, piece.Dots))).ToList();
        string problem = ProblemOf(voice, tripletRests.Count, pieces, left);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var ids = new IdSource(score);
        marks = NoteMarks.Take([voice.Bar], keepsLinks: true);
        var held = HeldNotes.At(voice.Bar.NextBar is { } next ? [next] : []);
        foreach (var rest in tripletRests)
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, rest.Duration, (int)rest.Dots, ids);
            voice.Beats[^1].TupletNumerator = rest.TupletNumerator;
            voice.Beats[^1].TupletDenominator = rest.TupletDenominator;
        }

        foreach (var piece in pieces)
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, ids);
        }

        added = tripletRests.Count + pieces.Count;
        BarRules.Finish([voice.Bar]);
        // Only this voice is checked: a fault of another voice was there before and is no reason to leave this one short.
        if (BarRules.WrittenLength(voice) - BarRules.LengthOf(voice.Bar.MasterBar) > BarRules.TickTolerance)
        {
            Undo(score);
            return EditResult.Refused($"Bar {voice.Bar.Index + 1} is full: shorten a note first.");
        }

        NoteCommand.RefreshBars([voice.Bar]);
        StruckNotes = held.Count(note => !note.IsTieDestination);
        return EditResult.Done([(int)voice.Bar.Index]) with { Message = HeldNotes.StruckSentence(StruckNotes) };
    }

    /// <summary>
    /// The rests that complete a tuplet left open at the end of the voice (each shaped like the shortest note of its group) and the ticks they take; none
    /// when the last group is whole, or the gap is too short for them.
    /// </summary>
    private static (List<Beat> Rests, double Ticks) RestsToCompleteTuplet(Voice voice, double gap)
    {
        var group = TupletGroups.Of(voice.Beats).LastOrDefault();
        if (group is null || group[^1] != voice.Beats[^1] || TupletGroups.IsComplete(group))
        {
            return ([], 0);
        }

        var shortest = group.Where(beat => beat.GraceType == GraceType.None).MinBy(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots))!;
        int shortestTicks = RhythmCommand.Ticks(shortest.Duration, (int)shortest.Dots);
        int written = group.Where(beat => beat.GraceType == GraceType.None).Sum(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots));
        int missing = (int)shortest.TupletNumerator * shortestTicks - written;
        double ticks = missing * shortest.TupletDenominator / shortest.TupletNumerator;
        if (missing <= 0 || missing % shortestTicks != 0 || ticks > gap + BarRules.TickTolerance)
        {
            return ([], 0);
        }

        var rest = new Beat { Duration = shortest.Duration, Dots = shortest.Dots, TupletNumerator = shortest.TupletNumerator, TupletDenominator = shortest.TupletDenominator };
        return ([.. Enumerable.Repeat(rest, missing / shortestTicks)], ticks);
    }

    /// <summary>"" when the rests fill the gap, else the refusal: a bar is never filled only partly.</summary>
    private static string ProblemOf(Voice voice, int tripletRests, List<(Duration Duration, int Dots)> pieces, int left)
    {
        string bar = $"Bar {voice.Bar.Index + 1} cannot be filled";
        var broken = TupletGroups.Of(voice.Beats).FirstOrDefault(group => !TupletGroups.IsComplete(group));
        bool fills = Math.Abs(pieces.Sum(piece => RhythmCommand.Ticks(piece.Duration, piece.Dots)) - left) <= BarRules.TickTolerance;
        if (broken is not null && !fills)
        {
            return $"{bar}: its {broken[0].TupletNumerator}:{broken[0].TupletDenominator} tuplet is incomplete. Complete it or make its notes plain first.";
        }

        return tripletRests + pieces.Count == 0 ? $"{bar}: no rest is as short as what is missing." : "";
    }

    public void Undo(Score score)
    {
        for (int step = 0; step < added; step++)
        {
            voice!.Beats.RemoveAt(voice.Beats.Count - 1);
        }

        marks?.Restore();
        BarRules.Finish([voice!.Bar]);
        NoteCommand.RefreshBars([voice.Bar]);
        marks?.RestoreAfterFinishing();
    }
}

/// <summary>
/// The typing side of the editor: turns a typed fret, a typed letter, a string number, a length or a rest into commands
/// at the cursor. Tab and staff are equals, so every action works wherever the cursor is. A typed fret sets or adds the
/// note on the cursor's string, keeps the beat's other notes and length, and leaves the cursor on the beat; a typed letter
/// replaces what the beat held (overwrite), takes the current length (the rest of the beat's time becomes rests, so a length
/// longer than the beat needs room after it), and moves the cursor on; at the end of the song the next entry adds a bar in all tracks.
/// Every entry is one step of the history. Insert mode pushes the music of the track later instead of replacing the beat;
/// in rhythm mode each length adds a rest that pitch mode later turns into notes, one beat at a time, keeping its length.
/// </summary>
public sealed class NoteEntry(Score score, EditHistory history, EditorCursor cursor, TimeProvider? clock = null)
{
    /// <summary>A second digit this soon after the first makes one two-digit fret.</summary>
    public static readonly TimeSpan TwoDigitWindow = TimeSpan.FromSeconds(1);

    private const int HighestDigit = 9;
    private const int DigitBase = 10;

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private PendingFret? pending;
    private int typedString = StaffPitch.ChooseString;
    private int rhythmBeats;

    /// <summary>The length the next entered note gets (length first); starts as a quarter note.</summary>
    public Duration Length { get; private set; } = Duration.Quarter;

    /// <summary>The chosen dots of the next entered note (0, 1 or 2); a length button takes them back.</summary>
    public int Dots { get; private set; }

    /// <summary>The View menu's Concert pitch: the staff then shows the sounding pitch, so a typed letter means it.</summary>
    public bool ConcertPitch { get; set; }

    /// <summary>Insert mode (an entry pushes later music on) or overwrite mode (an entry replaces the beat; a length longer than the beat needs room after it).</summary>
    public bool IsInsertMode { get; set; }

    /// <summary>Rhythm mode: lengths add rests; switch to pitch mode with <see cref="SetRhythmMode"/> to fill them with notes.</summary>
    public bool IsRhythmMode { get; private set; }

    /// <summary>What the last typed fret did, so a quick second digit can make it a two-digit fret. <see cref="Before"/> is where the cursor stood before the digit.</summary>
    private sealed record PendingFret(int Fret, int StringNumber, int UndoSteps, CursorPlace Before, CursorSpot Spot, long At);

    /// <summary>
    /// The place a digit was typed at: two digits make one fret only when all of it is the same. <see cref="Pitch"/> (the line or space)
    /// counts only for a digit on the staff; on the tab the string says which note is meant.
    /// </summary>
    private sealed record CursorSpot(int Track, int Staff, int Voice, StaffKind Kind, int Bar, int Beat, bool AtEnd, int? Pitch);

    private CursorSpot SpotOfCursor(bool isOnStaff) => new(
        cursor.Track, cursor.StaffIndex, cursor.ActiveVoice, cursor.Kind, cursor.Bar, cursor.Beat, cursor.IsAtEnd, isOnStaff ? cursor.Pitch : null);

    /// <summary>
    /// A digit sets or adds the note on the cursor's string and keeps the beat's other notes and its length (a new beat at the
    /// end of the song gets the chosen length); the cursor stays on the beat, so a second digit within the window makes one
    /// two-digit fret on the same note when the string has it. Insert mode and filling a rhythm's rests still move on.
    /// With <paramref name="choosesString"/> (a digit on the staff) the note goes on the string where this fret sounds nearest the cursor's line or space.
    /// </summary>
    public EditResult TypeFret(int digit, bool choosesString = false)
    {
        if (digit < 0 || digit > HighestDigit)
        {
            return EditResult.Refused("A fret is typed with the digits 0 to 9.");
        }

        int stringNumber = cursor.StringNumber;
        int fret = digit;
        var earlier = pending;
        bool isTwoDigit = earlier is not null && CanJoin(earlier, digit, isOnStaff: choosesString);
        if (isTwoDigit)
        {
            TakeBack(earlier!);
            fret = earlier!.Fret * DigitBase + digit;
        }

        if (choosesString)
        {
            stringNumber = StringNearestCursorPitch(fret);
        }

        var before = cursor.Place;
        bool staysOnBeat = !IsInsertMode && !IsRhythmRestUnderCursor;
        var result = Enter(position => new SetFretCommand(position, stringNumber, fret), staysOnBeat);
        pending = result.Success && !isTwoDigit
            ? new PendingFret(fret, stringNumber, history.UndoSteps, before, SpotOfCursor(choosesString), clock.GetTimestamp())
            : null;
        return result;
    }

    /// <summary>A click on the fretboard: this fret on this string at the cursor, in one history step, as typing the fret does.</summary>
    public EditResult EnterFret(int stringNumber, int fret) => EnterNote(position => new SetFretCommand(position, stringNumber, fret));

    /// <summary>A note from a pane (the keyboard, the drum pad) at the cursor: the beat keeps its length and other notes, a rest or the end of the song takes it, like a typed fret.</summary>
    public EditResult EnterNote(Func<BeatPosition, IEditCommand> makeNote)
    {
        pending = null;
        bool staysOnBeat = !IsInsertMode && !IsRhythmRestUnderCursor;
        return Enter(makeNote, staysOnBeat);
    }

    /// <summary>
    /// Keys played on a MIDI keyboard at the cursor: the notes are entered as a typed letter enters its note (the beat is replaced and gets the length of the length box,
    /// the cursor moves on), in one history step. <paramref name="makeNotes"/> makes the one command that puts all the played keys on the beat.
    /// On a drum track a pad adds its drum as the drum pane does (the beat keeps its hits and its length), and the cursor moves on.
    /// </summary>
    public EditResult EnterPlayed(Func<BeatPosition, IEditCommand> makeNotes)
    {
        pending = null;
        if (!cursor.CurrentStaff.IsPercussion)
        {
            return Enter(makeNotes);
        }

        bool staysOnBeat = !IsInsertMode && !IsRhythmRestUnderCursor;
        var result = Enter(makeNotes, staysOnBeat);
        // An entry that does not stay on its beat has moved the cursor already.
        if (result.Success && staysOnBeat)
        {
            MovePastEntry();
        }

        return result;
    }

    /// <summary>
    /// A letter A-G enters that note, in the key of the bar, nearest to the note before; a typed string chooses its string, otherwise
    /// ScoreShaper does. The letter means the written note, so a track with a written pitch is read the way its staff shows it.
    /// </summary>
    public EditResult TypeLetter(char letter)
    {
        var bar = cursor.CurrentStaff.Bars[cursor.BarInSong];
        int writtenAbove = ConcertPitch ? 0 : SetWrittenPitchCommand.Of(cursor.CurrentStaff.Track);
        int key = (int)WrittenKeySignature.Shown(bar, ConcertPitch);
        int? written = PitchInput.FromLetter(letter, PreviousPitch() + writtenAbove, key);
        return written is null ? EditResult.Refused("A note is typed with the letters A to G.") : EnterPitch(written.Value - writtenAbove);
    }

    /// <summary>Enter on the staff: the note at the cursor's line or space (its pitch follows the clef and key), with the length rules of a typed letter.</summary>
    public EditResult EnterCursorPitch() => EnterPitch(cursor.Pitch);

    private EditResult EnterPitch(int pitch)
    {
        pending = null;
        int stringNumber = typedString;
        typedString = StaffPitch.ChooseString;
        return Enter(position => new SetPitchCommand(position, pitch, stringNumber));
    }

    /// <summary>The string for the next typed letter, as Guitar Pro numbers it (1 = highest); 0 lets ScoreShaper choose.</summary>
    public EditResult TypeString(int stringLabel)
    {
        int stringCount = cursor.CurrentStaff.Tuning.Count;
        if (stringLabel < 0 || stringLabel > stringCount)
        {
            return EditResult.Refused("This track has no such string.");
        }

        typedString = stringLabel == 0 ? StaffPitch.ChooseString : stringCount - stringLabel + 1;
        return EditResult.Done([]);
    }

    /// <summary>
    /// Sets the length of the next entry; the note or rest under the cursor gets it too (pitch first), as in Guitar Pro. At the end of the song
    /// and in an empty bar there is no beat to change, so only the next entry's length is set.
    /// </summary>
    public EditResult SetLength(Duration length)
    {
        pending = null;
        Length = length;
        Dots = 0;
        if (IsRhythmMode)
        {
            return Enter(null);
        }

        bool hasBeat = cursor.EditBeat is { IsEmpty: false };
        if (!hasBeat)
        {
            return EditResult.Done([]);
        }

        var result = history.Do(new SetLengthCommand([cursor.Position!], length) { RefusesWhenUnchanged = true });
        // The length is kept for the next note either way, so nothing needs saying.
        return result.Message == SetLengthCommand.SameLength ? EditResult.Done([]) : result;
    }

    /// <summary>
    /// Chooses the dots of the next entry; a plain rest under the cursor gets them too. A rest whose bar has no room for them keeps its length, the choice
    /// stays and the sentence says what the next note gets. At the end of the song only the choice changes.
    /// </summary>
    public EditResult SetDots(int dots)
    {
        pending = null;
        string problem = RhythmCommand.CheckLength(Length, dots);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        Dots = dots;
        if (cursor.EditBeat is not { IsEmpty: false, Notes.Count: 0 } rest)
        {
            return EditResult.Done([]);
        }

        // A dot the rest has already is no change, so no undo step.
        if ((int)rest.Dots != dots)
        {
            var result = history.Do(new DotCommand([cursor.Position!], dots));
            if (result.Success)
            {
                return result;
            }
        }

        return EditResult.DoneSaying(NextNoteSentence());
    }

    private string NextNoteSentence()
    {
        string dotted = Dots switch
        {
            0 => "",
            1 => "dotted ",
            _ => "double dotted ",
        };
        return $"The next note is a {dotted}1/{(int)Length} note.";
    }

    /// <summary>Enters a rest of the current length at the cursor; a grace note, a tuplet note or a shorter note becomes a rest where it stands.</summary>
    public EditResult EnterRest()
    {
        pending = null;
        return IsNoteTheRestKeySilences ? SilenceBeat() : Enter(null);
    }

    /// <summary>Overwrite mode outside rhythm mode: a note that a rest of the chosen length could not simply take the place of.</summary>
    private bool IsNoteTheRestKeySilences => !IsInsertMode && !IsRhythmMode && !cursor.IsAtEnd && cursor.HasActiveVoiceIn(cursor.Bar)
        && cursor.CurrentBeat is { } beat && (beat.DeadSlapped || beat.Notes.Count > 0
            && (beat.GraceType != GraceType.None || VoiceFlow.IsTuplet(beat) || RhythmCommand.Ticks(beat.Duration, (int)beat.Dots) < RhythmCommand.Ticks(Length, 0)));

    private EditResult SilenceBeat()
    {
        bool isGrace = cursor.CurrentBeat!.GraceType != GraceType.None;
        var graces = isGrace ? [] : GracePositions(cursor.CurrentBeat!, cursor.Position!);
        var result = history.Do(DeleteBeatsCommand.LeaveRests([cursor.Position!, .. graces]));
        if (!result.Success)
        {
            return result;
        }

        cursor.Refresh();
        StepBack(graces.Count);
        // A grace note is gone altogether, so the cursor stands on its main note already.
        if (!isGrace)
        {
            MovePastEntry();
        }

        return result;
    }

    /// <summary>The places of the grace beats before the beat at this place: they go when a rest takes the note's place.</summary>
    private static List<BeatPosition> GracePositions(Beat beat, BeatPosition position) =>
        [.. GraceNotesBefore.BeatsBefore(beat).Select(grace => position with { Beat = (int)grace.Index })];

    // The beats behind removed grace beats have lower numbers now.
    private void StepBack(int beats)
    {
        for (int step = 0; step < beats; step++)
        {
            cursor.PreviousBeat();
        }
    }

    /// <summary>Switches between rhythm and pitch mode. Back in pitch mode the cursor returns to the first rest of the rhythm; each typed note turns one rest into a note and keeps its length.</summary>
    public EditResult SetRhythmMode(bool isRhythm)
    {
        pending = null;
        if (isRhythm == IsRhythmMode)
        {
            return EditResult.Done([]);
        }

        IsRhythmMode = isRhythm;
        if (isRhythm)
        {
            rhythmBeats = 0;
            return EditResult.Done([]);
        }

        for (int back = 0; back < rhythmBeats; back++)
        {
            cursor.PreviousBeat();
        }

        return EditResult.Done([]);
    }

    /// <summary>Fills the cursor's bar with rests of the current length up to the bar end (a short bar of an opened song).</summary>
    public EditResult FillBar()
    {
        pending = null;
        if (cursor.IsAtEnd)
        {
            return EditResult.Refused("Place the cursor in a bar first.");
        }

        return cursor.EditPosition is { } place ? history.Do(new FillBarCommand(place, Length)) : EditResult.Refused(cursor.MissingVoiceSentence);
    }

    /// <summary>The string where the fret sounds nearest the cursor's pitch (the lowest string on a tie).</summary>
    private int StringNearestCursorPitch(int fret)
    {
        var staff = cursor.CurrentStaff;
        return Enumerable.Range(1, staff.Tuning.Count)
            .MinBy(stringNumber => Math.Abs(StaffPitch.OpenPitch(staff, stringNumber) + fret - (int)staff.TranspositionPitch - cursor.Pitch));
    }

    private bool CanJoin(PendingFret earlier, int digit, bool isOnStaff)
    {
        bool isSameSpot = earlier.UndoSteps == history.UndoSteps && earlier.Spot == SpotOfCursor(isOnStaff)
            && (isOnStaff || earlier.StringNumber == cursor.StringNumber);
        // The running time, not the clock of Windows, which can be set back between the two digits.
        bool isQuick = clock.GetElapsedTime(earlier.At) <= TwoDigitWindow;
        int highestFret = BarRules.HighestFret(cursor.CurrentStaff);
        return isSameSpot && isQuick && earlier.Fret > 0 && earlier.Fret * DigitBase + digit <= highestFret;
    }

    /// <summary>Undoes the entry of the first digit and puts the cursor back where it was before that digit.</summary>
    private void TakeBack(PendingFret earlier)
    {
        history.Undo();
        cursor.Restore(earlier.Before);
    }

    /// <summary>A beat of the rhythm made first that still holds a rest: the next note fills it and the cursor goes on.</summary>
    private bool IsRhythmRestUnderCursor => rhythmBeats > 0 && !cursor.IsAtEnd && cursor.CurrentBeat?.Notes.Count == 0;

    /// <summary>
    /// One history step: a bar at the end of the song, the rest of the current length (it clears the beat), then the note unless it is a rest.
    /// A note in a new bar or voice goes onto its first rest and gets the current length there, so a long one is held into the next bar. In a voice
    /// that the bar does not have yet, that rest is the one at the cursor's time (<see cref="PlaceInNewVoice"/>).
    /// A note that <paramref name="staysOnBeat"/> goes onto the beat as it is (its length and other notes stay) and the cursor stays too.
    /// </summary>
    private EditResult Enter(Func<BeatPosition, IEditCommand>? makeNote, bool staysOnBeat = false)
    {
        if (makeNote is not null && IsRhythmMode)
        {
            return EditResult.Refused("In rhythm mode only lengths are typed: switch to pitch mode for the notes.");
        }

        bool isRepeated = !cursor.IsAtEnd && SimileWriter.RepeatsAnotherBar(cursor.CurrentStaff.Bars[cursor.Bar]);
        return isRepeated ? EnterIntoRepeatedBar(makeNote, staysOnBeat) : EnterAtCursor(makeNote, staysOnBeat);
    }

    /// <summary>
    /// The bar with a percent sign is written out first, so the entry sees the notes it goes among; both are one history step. An entry that is
    /// refused leaves the sign, and the redo list as it was.
    /// </summary>
    private EditResult EnterIntoRepeatedBar(Func<BeatPosition, IEditCommand>? makeNote, bool staysOnBeat)
    {
        var redo = history.HoldRedo();
        var written = history.Do(new WriteOutRepeatsCommand(new BeatPosition(cursor.Track, cursor.StaffIndex, cursor.Bar, 0, 0)));
        if (!written.Success)
        {
            return written;
        }

        cursor.Refresh();
        var result = EnterAtCursor(makeNote, staysOnBeat);
        if (!result.Success)
        {
            history.Withdraw(1);
            history.RestoreRedo(redo);
            cursor.Refresh();
            return result;
        }

        history.JoinLast(2);
        string message = string.Join(" ", new[] { written.Message, result.Message }.Where(sentence => sentence.Length > 0));
        return result with { Message = message, ChangedBars = [.. result.ChangedBars.Union(written.ChangedBars).Order()] };
    }

    private EditResult EnterAtCursor(Func<BeatPosition, IEditCommand>? makeNote, bool staysOnBeat)
    {
        bool addsBar = cursor.IsAtEnd;
        int bar = addsBar ? score.MasterBars.Count : cursor.Bar;
        bool makesVoice = addsBar ? cursor.ActiveVoice > 0 : !cursor.HasActiveVoiceIn(bar);
        bool goesIntoNewPlace = addsBar || makesVoice;
        bool isNoteInNewPlace = makeNote is not null && goesIntoNewPlace;
        var (splitAt, newVoiceBeat) = makesVoice && !addsBar ? PlaceInNewVoice(bar) : (0, 0);
        var position = new BeatPosition(cursor.Track, cursor.StaffIndex, bar, makesVoice ? cursor.ActiveVoice : cursor.VoiceIndex, makesVoice ? newVoiceBeat : cursor.Beat);
        var steps = new List<IEditCommand>();
        if (addsBar)
        {
            steps.Add(new InsertBarsCommand(bar, 1));
        }

        if (makesVoice)
        {
            // The voice is made with rests that fill the bar, cut at the cursor's time, and the entry goes onto the beat there.
            // A bar with later voices may lack the active one only: then that one alone is made.
            int firstMade = addsBar ? 1 : Math.Min(AddVoiceCommand.VoiceCount(cursor.CurrentStaff.Bars[bar]), cursor.ActiveVoice);
            for (int made = firstMade; made <= cursor.ActiveVoice; made++)
            {
                steps.Add(new AddVoiceCommand(position with { Voice = 0, Beat = 0 }, 1) { Slot = made, SplitAt = made == cursor.ActiveVoice ? splitAt : 0 });
            }
        }

        bool turnsRest = makeNote is not null && !makesVoice && IsRhythmRestUnderCursor;
        bool isOnExistingBeat = makeNote is not null && !addsBar && !makesVoice && !IsInsertMode && !turnsRest;
        bool isOnRest = isOnExistingBeat && cursor.CurrentBeat is { IsEmpty: false, Notes.Count: 0 };
        bool isOnNote = isOnExistingBeat && cursor.CurrentBeat is { Notes.Count: > 0 };
        bool isOnEmptySpace = isOnExistingBeat && cursor.CurrentBeat is { IsEmpty: true };
        var silenced = makeNote is null && !IsInsertMode && !addsBar && !makesVoice && cursor.CurrentBeat is { Notes.Count: > 0 } sounding ? sounding : null;
        bool silencesGrace = silenced is { GraceType: not GraceType.None };
        var graces = silenced is null || silencesGrace ? [] : GracePositions(silenced, position);
        bool keepsBeat = (staysOnBeat && !addsBar && !makesVoice) || isOnRest || isOnEmptySpace;
        // A rest cannot be held over a bar line: one that is longer than the new bar or voice fills it.
        bool isTooLongForNewPlace = goesIntoNewPlace && RhythmCommand.Ticks(Length, 0) > BarRules.LengthOfBarAt(score, bar) - splitAt;
        // In the middle of a new voice the rests made with it stay as they are then.
        bool isRestMadeAlready = isTooLongForNewPlace && splitAt > 0;
        bool isPushed = IsInsertMode && !addsBar && !makesVoice && !turnsRest && !keepsBeat;
        if (isPushed)
        {
            // The rest, the note and the cursor all use the place in front of the grace notes.
            position = position with { Beat = InsertBeatCommand.PlaceBeforeGraces(cursor.CurrentBeat!) };
        }

        var note = makeNote?.Invoke(position);
        // A rest takes no chosen dots: the Rest key writes the plain length.
        int dots = note is null ? 0 : Dots;
        bool insertsNote = false;
        TypedOverJoins? joins = null;
        if (!turnsRest && !keepsBeat && !isNoteInNewPlace && !isRestMadeAlready && !silencesGrace)
        {
            // A new note over an existing one keeps that note's length, dots and tuplet.
            var replaced = isOnNote ? cursor.CurrentBeat : null;
            IEditCommand emptied = replaced is null
                ? RestCommand.ToRest([position], isTooLongForNewPlace ? Duration.Whole : Length)
                : DeleteBeatsCommand.ForTypingOver(position);
            // An unused bar has nothing to push, so there the new rest takes its place and the note gets its dots below.
            bool isDottedOnUnusedBar = dots > 0 && !addsBar && !makesVoice && BarRebuild.IsUnused(cursor.CurrentBeat!.Voice);
            bool inserts = IsInsertMode && !addsBar && !makesVoice && !isDottedOnUnusedBar;
            joins = replaced is null || inserts ? null : TypedOverJoins.Into(replaced, position);
            // The inserting step writes the note itself: it knows the pieces a bar line cuts the new beat into.
            insertsNote = inserts && note is not null;
            steps.Add(inserts ? new InsertBeatCommand(position, Length) { Note = note, Dots = dots } : emptied);
        }

        bool needsLongerSpace = isOnEmptySpace && UseEmptySpaceCommand.SpaceTicks(cursor.CurrentBeat!) < RhythmCommand.Ticks(Length, 0);
        if (isOnEmptySpace)
        {
            steps.Add(new UseEmptySpaceCommand(position, Length));
        }

        if (note is not null && isOnRest && FullBarRest.IsNeeded(cursor.CurrentBeat!))
        {
            steps.Add(new WriteFullBarRestCommand(position));
        }

        if (note is not null && !insertsNote)
        {
            steps.Add(note);
        }

        // Also the new rest of an unused bar in insert mode gets the chosen dots here; a note typed over a note keeps that note's dots.
        bool isDottedNewRest = dots > 0 && IsInsertMode && !insertsNote && !keepsBeat && !turnsRest && !isNoteInNewPlace;
        if (isNoteInNewPlace || isDottedNewRest)
        {
            steps.Add(new SetLengthCommand([position], Length, dots));
        }

        if (note is not null && keepsBeat && cursor.CurrentBeat is { IsEmpty: false, Notes.Count: 0 } rest)
        {
            steps.AddRange(EntryLengthSteps(position, rest));
        }

        if (note is not null && isOnEmptySpace && dots > 0)
        {
            steps.Add(new SetLengthCommand([position], Length, dots));
        }
        else if (note is not null && needsLongerSpace)
        {
            steps.AddRange(EntryLengthSteps(position, FirstSpaceBeat(cursor.CurrentBeat!)));
        }

        // Last, so the steps before find their beats. A rest typed on a grace note takes that grace beat out.
        if (graces.Count > 0 || silencesGrace)
        {
            steps.Add(DeleteBeatsCommand.LeaveRests(silencesGrace ? [position] : graces));
        }

        // Drum hits are not tied, so a hit added to a held beat stays where it was typed.
        bool joinsHeldBeat = isOnNote && keepsBeat && !cursor.CurrentStaff.IsPercussion;
        var held = note is not null && joinsHeldBeat ? new HeldBeat(cursor.CurrentBeat!, position, makeNote!) : null;
        var result = history.Do(new EntryCommand(steps, note, held is null ? null : held.Steps) { Joins = joins });
        if (result.Success)
        {
            rhythmBeats = IsRhythmMode ? rhythmBeats + 1 : Math.Max(rhythmBeats - (turnsRest ? 1 : 0), 0);
            cursor.Refresh();
            while (isPushed && cursor.Beat > position.Beat)
            {
                cursor.PreviousBeat();
            }

            if (goesIntoNewPlace)
            {
                // The bar the note was written in: a long note may have added more bars behind it.
                cursor.GoToBar(position.Bar);
                for (int beat = 0; beat < newVoiceBeat; beat++)
                {
                    cursor.NextBeat();
                }
            }

            while (graces.Count > 0 && cursor.Beat > position.Beat - graces.Count)
            {
                cursor.PreviousBeat();
            }

            // A removed grace note leaves the cursor on its main note already.
            if (!staysOnBeat && !silencesGrace)
            {
                MovePastEntry();
            }
        }

        return result;
    }

    /// <summary>
    /// Where the first entry of a voice the bar does not have yet goes: the time of the cursor's beat (of voice 1) and the number of the rest
    /// that starts there. A time that cannot be written as rests (inside a triplet) gives way to the nearest earlier beat whose time can.
    /// </summary>
    private (int Ticks, int Beat) PlaceInNewVoice(int bar)
    {
        var shown = cursor.CurrentBeat!.Voice.Beats;
        int barTicks = BarRules.LengthOfBarAt(score, bar);
        for (int index = cursor.Beat; index >= 0; index--)
        {
            // A grace note takes no time: its note's time counts.
            var beat = shown.Skip(index).FirstOrDefault(other => other.GraceType == GraceType.None) ?? shown[index];
            int start = TupletTime.WrittenSpan(beat).Start;
            var restsBefore = BeatChunker.RestPieces(start);
            if (start < barTicks && restsBefore.Sum(piece => piece.Ticks) == start)
            {
                return (start, restsBefore.Count);
            }
        }

        return (0, 0);
    }

    /// <summary>
    /// Goes on from the entered beat. A note longer than the rest of its bar goes on as held parts, which the cursor passes:
    /// else the next entry would cut the note off. It passes grace notes too: one is no place in the bar, and an entry would take its main
    /// note's turn.
    /// </summary>
    private void MovePastEntry()
    {
        var entered = cursor.CurrentBeat;
        cursor.NextBeat();
        while (cursor.CurrentBeat is { } beat && IsPassedOver(beat, entered))
        {
            cursor.NextBeat();
        }
    }

    private static bool IsPassedOver(Beat beat, Beat? entered) =>
        beat.GraceType != GraceType.None || (beat.Notes.Count > 0 && beat.Notes.All(note => IsHeldFrom(note, entered)));

    private static bool IsHeldFrom(Note note, Beat? entered) => note.IsTieDestination && SkipRules.FirstOfTie(note).Beat == entered;

    /// <summary>The first beat of the empty space at the beat as the entry will find it: an unused bar's stand-in is replaced by space of the bar's length first.</summary>
    private static Beat FirstSpaceBeat(Beat beat) => BarRebuild.IsUnused(beat.Voice) ? BarRebuild.SpaceForUnused(beat.Voice, IdSource.For(beat))[0] : beat;

    /// <summary>
    /// A note typed on a rest, or on empty space shorter than the entry length, gets the entry length and dots, not the rest's: a shorter note leaves the rest of the time as rests, a longer one
    /// takes the rests after it and pushes later music on, as a length change does.
    /// </summary>
    private List<IEditCommand> EntryLengthSteps(BeatPosition position, Beat rest)
    {
        // The note takes the place of a tuplet rest as it is: a length change would break the group.
        if (VoiceFlow.IsTuplet(rest))
        {
            return [];
        }

        // A whole-bar rest is written with its real length before the note goes on it.
        var (duration, dots) = FullBarRest.IsNeeded(rest) ? FullBarRest.FirstPiece(rest) : (rest.Duration, (int)rest.Dots);
        bool hasEntryLength = duration == Length && dots == Dots;
        return hasEntryLength ? [] : [new SetLengthCommand([position], Length, Dots)];
    }

    /// <summary>
    /// The sounding pitch of the last note before the cursor in the active voice, else of the note of voice 1 that sounds before the
    /// cursor, else the cursor's own pitch.
    /// </summary>
    private int PreviousPitch()
    {
        var current = cursor.CurrentBeat;
        double time = current?.AbsoluteDisplayStart ?? double.MaxValue;
        var previous = BeatsUpToCursorBar(cursor.ActiveVoice).TakeWhile(beat => beat != current).LastOrDefault(beat => beat.Notes.Count > 0)
            ?? BeatsUpToCursorBar(0).TakeWhile(beat => beat.AbsoluteDisplayStart < time).LastOrDefault(beat => beat.Notes.Count > 0);
        return previous is null ? cursor.Pitch : (int)previous.Notes[^1].RealValue;
    }

    /// <summary>The beats of one voice of the cursor's staff, from the song's start to the end of the cursor's bar.</summary>
    private IEnumerable<Beat> BeatsUpToCursorBar(int voiceIndex) =>
        cursor.CurrentStaff.Bars.Take(cursor.Bar + 1).SelectMany(bar => bar.Voices.ElementAtOrDefault(voiceIndex)?.Beats ?? Enumerable.Empty<Beat>());
}
