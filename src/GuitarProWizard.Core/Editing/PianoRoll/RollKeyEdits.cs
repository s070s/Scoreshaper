using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// What the keys of the roll need to know about the edited voice and the grid (the App fills it from its settings). <paramref name="DrumRows"/> are the rows
/// of a drum staff (the same ones the viewport has): on a drum staff the pitch keys move hits between those rows.
/// </summary>
public sealed record RollKeyContext(
    int TrackIndex, int StaffIndex, int VoiceIndex, bool IsDrumStaff, int GridStepTicks, GridTuplet TripletGrid, RollDrumRows? DrumRows = null);

/// <summary>The place the notes of a key edit end up: ticks and pitches, ends included. The roll scrolls to it (FR-E08).</summary>
public sealed record RollArea(long FromTick, long ToTick, int LowPitch, int HighPitch);

/// <summary>
/// What a key of the roll asks for. <paramref name="Command"/> is the edit (null when nothing is to be done, then <paramref name="Message"/> may say why
/// in plain words; beside a command it names the notes the edit leaves out), <paramref name="Area"/> where the notes end up and <paramref name="PitchToHear"/> the pitch to play (FR-C11).
/// </summary>
public sealed record RollKeyEdit(RollChangeCommand? Command, string Message, RollArea? Area = null, int? PitchToHear = null)
{
    /// <summary>What goes to the history when it is not <see cref="Command"/> itself: a press of a run (<see cref="RollMoveRun"/>).</summary>
    public IRollEditCommand? Step { get; init; }

    public static RollKeyEdit Nothing { get; } = new(null, "");

    public static RollKeyEdit Refused(string message) => new(null, message);
}

/// <summary>
/// The rules of the roll's keyboard edits (FR-E01, E02, E04, E05, E16, BR-GE33, GE34, GE38), without any window: each key press makes one
/// <see cref="RollChangeCommand"/> (one undo step), so a held key repeats it step by step (BR-GE42; with a <see cref="RollMoveRun"/> each step is
/// worked out from the notes of the first press). A moved note keeps its string when its new pitch still fits on it, else the fret choice picks
/// one (the same rule as a drag).
/// </summary>
public static class RollKeyEdits
{
    public const int OctaveSemitones = 12;

    private const string DrumsHaveNoRows = "This drum track has no rows in the piano roll yet.";
    private const string NoSuchDrum = "This drum track has no such drum.";
    private const string AtTheTopRow = "The hits are already on the top row.";
    private const string AtTheBottomRow = "The hits are already on the bottom row.";
    private const string AtTheStart = "The notes are already at the start of the song.";
    private const string AtTheEnd = "The notes are already at the end of the song.";
    private const string AtTheTop = "The notes are already at the highest pitch.";
    private const string AtTheBottom = "The notes are already at the lowest pitch.";
    internal const string NoteIsThere = "There is already a note here.";
    private const string OutOfRange = "That pitch is outside the range of MIDI notes.";
    private const int DefaultStepTicks = 240;

    /// <summary>Every note of the edited voice, in time order: what Ctrl+A selects (BR-GE38).</summary>
    public static IReadOnlyList<SelectedItem> SelectAll(RollModel model) => EditedNotes(model).Select(note => note.Item).ToList();

    /// <summary>The notes of the edited voice (faint notes of other voices left out), by start and then pitch.</summary>
    public static IReadOnlyList<RollNote> EditedNotes(RollModel model) =>
        Enumerable.Range(0, model.Time.BarCount)
            .SelectMany(model.NotesInBar)
            .Where(note => !note.IsFaint)
            .OrderBy(note => note.Start)
            .ThenBy(note => note.Pitch)
            .ToList();

    /// <summary>Left or Right (direction -1 or 1): one grid step; with <paramref name="byBeat"/> one beat of the bar of the first selected note (FR-E04, FR-E05).</summary>
    public static RollKeyEdit MoveInTime(
        RollModel model, IEnumerable<SelectedItem> selection, RollKeyContext context, int direction, bool byBeat, RollMoveRun? run = null)
    {
        var notes = SelectedNotes(model, selection);
        if (notes.Count == 0)
        {
            return RollKeyEdit.Nothing;
        }

        long ticks = byBeat ? direction * (long)model.Time.BeatTicks(model.Time.BarAt(notes[0].WrittenStart)) : GridStepPast(model, notes, context, direction);
        return run is null ? Move(model, notes, context, ticks, 0) : run.Press(model, notes, context, ticks, 0);
    }

    /// <summary>The distance of one Left or Right press: a place that a note that stays has taken is passed over, one more grid step at a time.</summary>
    private static long GridStepPast(RollModel model, List<RollNote> notes, RollKeyContext context, int direction)
    {
        long firstStart = notes[0].WrittenStart;
        long oneStep = GridMove(model.Time, firstStart, context, direction);
        var staying = StayingNotes(model, notes);
        for (long distance = oneStep; Clamp(model, notes, context, distance, 0).Ticks == distance; distance += GridMove(model.Time, firstStart + distance, context, direction))
        {
            if (!LandsOnAStayingNote(model, notes, context, staying, distance, 0))
            {
                return distance;
            }
        }

        // No free place up to the edge of the song: the one step is tried, and refused as it is.
        return oneStep;
    }

    /// <summary>The distance of one Up or Down press, passing over taken places the same way; a longer jump (an octave) is taken as it is.</summary>
    private static int PitchStepPast(RollModel model, List<RollNote> notes, RollKeyContext context, int semitones)
    {
        if (Math.Abs(semitones) != 1)
        {
            return semitones;
        }

        var staying = StayingNotes(model, notes);
        for (int distance = semitones; Clamp(model, notes, context, 0, distance).Semitones == distance; distance += semitones)
        {
            if (!LandsOnAStayingNote(model, notes, context, staying, 0, distance))
            {
                return distance;
            }
        }

        return semitones;
    }

    /// <summary>The notes that do not move, by their start; read once for a key press, not for every step it passes.</summary>
    private static ILookup<long, RollNote> StayingNotes(RollModel model, List<RollNote> notes)
    {
        var selected = notes.Select(note => note.Item).ToHashSet();
        return EditedNotes(model).Where(note => !selected.Contains(note.Item)).ToLookup(note => note.WrittenStart);
    }

    /// <summary>Whether a moved note would start where a note that does not move starts, on the same string (on piano and drums: with the same pitch).</summary>
    private static bool LandsOnAStayingNote(
        RollModel model, List<RollNote> notes, RollKeyContext context, ILookup<long, RollNote> staying, long ticks, int semitones)
    {
        if (context.IsDrumStaff && context.DrumRows is null)
        {
            return false;
        }

        var moved = MovedNotes(model, notes, context, ticks, semitones);
        return moved.Any(change => staying[change.WrittenStart ?? change.Start].Any(other =>
            context.IsDrumStaff || change.StringNumber is null ? other.Pitch == change.Pitch : other.StringNumber == change.StringNumber));
    }

    /// <summary>The notes moved, each on the string it keeps.</summary>
    private static List<RollNoteChange> MovedNotes(RollModel model, List<RollNote> notes, RollKeyContext context, long ticks, int semitones)
    {
        var additions = notes.Select(note => MovedNote(note, ticks, semitones, context.DrumRows)).ToList();
        var strings = RollGestures.KeptStrings([.. notes.Zip(additions, (note, moved) => (note, moved.Pitch))], model.HighestFret);
        return additions.Select((moved, index) => moved with { StringNumber = strings[index] }).ToList();
    }

    /// <summary>One grid step left or right. On a tuplet grid it is counted from the place to the next grid line, so seven steps of 7:4 are a quarter.</summary>
    private static long GridMove(RollTimeMap time, long start, RollKeyContext context, int direction)
    {
        if (context.TripletGrid.IsNone || context.GridStepTicks <= 0)
        {
            return direction * (long)(context.GridStepTicks > 0 ? context.GridStepTicks : DefaultStepTicks);
        }

        double step = context.TripletGrid.ExactStepTicks(context.GridStepTicks);
        return RollGrid.StepFrom(time, start, step, direction) - start;
    }

    /// <summary>Up or Down by <paramref name="semitones"/> (1, -1, or 12 and -12 for an octave): FR-E01, FR-E02.</summary>
    public static RollKeyEdit MoveInPitch(
        RollModel model, IEnumerable<SelectedItem> selection, RollKeyContext context, int semitones, RollMoveRun? run = null)
    {
        var notes = SelectedNotes(model, selection);
        if (notes.Count == 0)
        {
            return RollKeyEdit.Nothing;
        }

        int distance = PitchStepPast(model, notes, context, semitones);
        return run is null ? Move(model, notes, context, 0, distance) : run.Press(model, notes, context, 0, distance);
    }

    /// <summary>Delete takes the selected notes out (FR-E16); with nothing selected it does nothing (BR-GE18). A cut gives its own name for the undo text.</summary>
    public static RollKeyEdit Delete(RollModel model, IEnumerable<SelectedItem> selection, RollKeyContext context, string name = "Delete notes")
    {
        var notes = SelectedNotes(model, selection);
        if (notes.Count == 0)
        {
            return RollKeyEdit.Nothing;
        }

        var command = NewCommand(context, notes.Select(note => note.Item).ToList(), [], name);
        return new RollKeyEdit(command, "");
    }

    /// <summary>
    /// Insert adds a note of <paramref name="ticks"/> at the cursor's tick and pitch row (BR-GE33, BR-GE34). On a drum staff <paramref name="pitch"/> is the drum
    /// sound (a row of the staff) and the hit is one grid step long (BR-GC17); a Percussion pane pad adds its hit this way (FR-R14).
    /// </summary>
    public static RollKeyEdit Insert(RollModel model, RollKeyContext context, long tick, int pitch, int ticks)
    {
        if (context.IsDrumStaff)
        {
            string problem = WhyNotADrumRow(context, pitch);
            // A hit lasts one grid step, to the next grid line.
            ticks = context.GridStepTicks > 0 ? (int)(RollStepEntry.TickAfterRest(model.Time, tick, context) - tick) : ticks;
            if (problem.Length > 0)
            {
                return RollKeyEdit.Refused(problem);
            }
        }

        if (pitch < 0 || pitch > RollViewport.MaxPitch)
        {
            return RollKeyEdit.Refused(OutOfRange);
        }

        if (model.HasNoteWrittenAt(tick, pitch))
        {
            return RollKeyEdit.Refused(NoteIsThere);
        }

        var added = new RollNoteChange(tick, ticks, ticks, pitch);
        var command = NewCommand(context, [], [added], "Add note", addsBarsAtEnd: true);
        return new RollKeyEdit(command, "", new RollArea(tick, tick + ticks, pitch, pitch), pitch);
    }

    /// <summary>
    /// The Insert key: on a tab it adds the open note of the cursor's string on that string (the capo counts), else a note at the cursor's pitch
    /// as <see cref="Insert"/> does. A string that already has a note on the beat is refused. With Scale lock (<paramref name="scaleLock"/>) the note is
    /// the nearest one of the scale, on a tab the lowest fret of the string that has one; when that is another note, the message names it.
    /// </summary>
    public static RollKeyEdit InsertAtCursor(RollModel model, RollKeyContext context, long tick, EditorCursor cursor, int ticks, RollScale? scaleLock = null)
    {
        if (context.IsDrumStaff || cursor.Kind != StaffKind.Tab)
        {
            int locked = context.IsDrumStaff || scaleLock is null ? cursor.Pitch : scaleLock.Nearest(cursor.Pitch);
            return NamingTheNote(Insert(model, context, tick, locked, ticks), cursor.Pitch, locked);
        }

        var staff = cursor.CurrentStaff;
        int stringNumber = cursor.StringNumber;
        bool isTaken = EditedNotes(model).Any(note => note.StringNumber == stringNumber
            && note.WrittenStart <= tick && tick < note.WrittenStart + note.WrittenTicks);
        if (isTaken)
        {
            return RollKeyEdit.Refused(NoteIsThere);
        }

        int open = StaffPitch.OpenPitch(staff, stringNumber) - (int)staff.TranspositionPitch;
        int pitch = scaleLock is null ? open : Enumerable.Range(open, OctaveSemitones).First(scaleLock.Contains);
        var added = new RollNoteChange(tick, ticks, ticks, pitch) { StringNumber = stringNumber };
        var command = NewCommand(context, [], [added], "Add note", addsBarsAtEnd: true);
        return NamingTheNote(new RollKeyEdit(command, "", new RollArea(tick, tick + ticks, pitch, pitch), pitch), open, pitch);
    }

    private static RollKeyEdit NamingTheNote(RollKeyEdit edit, int asked, int written) =>
        edit.Command is null || asked == written ? edit : edit with { Message = $"Scale lock: wrote {NoteNames.ToName(written)}." };

    private static List<RollNote> SelectedNotes(RollModel model, IEnumerable<SelectedItem> selection) =>
        selection.Select(model.Find).OfType<RollNote>().Where(note => !note.IsFaint).Distinct().OrderBy(note => note.Start).ThenBy(note => note.Pitch).ToList();

    /// <summary>All the notes move by the same ticks and semitones, cut back so none leaves the song or the pitch range.</summary>
    internal static RollKeyEdit Move(RollModel model, List<RollNote> notes, RollKeyContext context, long ticks, int semitones)
    {
        if (context.IsDrumStaff && context.DrumRows is null)
        {
            return RollKeyEdit.Refused(DrumsHaveNoRows);
        }

        var (movedTicks, movedSemitones) = Clamp(model, notes, context, ticks, semitones);
        if (movedTicks == 0 && movedSemitones == 0)
        {
            return RollKeyEdit.Refused(WhyNotMoved(notes, ticks, semitones, context.IsDrumStaff));
        }

        var additions = MovedNotes(model, notes, context, movedTicks, movedSemitones);
        var command = NewCommand(context, notes.Select(note => note.Item).ToList(), additions, "Move notes");
        // A muted note is not heard at a pitch, so a sounding one is played when there is one.
        var heard = additions.Where((_, index) => !notes[index].IsMuted).FirstOrDefault() ?? additions[0];
        return new RollKeyEdit(command, "", AreaOf(additions, context.DrumRows), heard.Pitch);
    }

    /// <summary>
    /// Up or Down with Scale lock (FR-I03): the selected notes go to the next scale note. The edit names the notes that stay (the message), where the
    /// moved ones are and which to play, as a move without the lock does.
    /// </summary>
    public static RollKeyEdit MoveInScale(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int semitones, RollScale scale)
    {
        var made = RollOperations.Transpose(score, model, selection, semitones, scale);
        if (made.Command is not { } command)
        {
            return RollKeyEdit.Refused(made.Refusal);
        }

        return new RollKeyEdit(command, made.Skipped, AreaOf(command.Additions, drumRows: null), command.Additions[0].Pitch);
    }

    /// <summary>The distance cut back so no note leaves the song, the pitch range or the drum rows.</summary>
    internal static (long Ticks, int Semitones) Clamp(RollModel model, List<RollNote> notes, RollKeyContext context, long ticks, int semitones)
    {
        int pitches = context.DrumRows is { } rows ? ClampRows(rows, notes, semitones) : ClampPitches(notes, semitones);
        return (ClampTicks(model, notes, ticks), pitches);
    }

    /// <summary>The range of pitches is counted from the sounding notes: a muted note keeps its place.</summary>
    private static int ClampPitches(List<RollNote> notes, int semitones)
    {
        var sounding = notes.Where(note => !note.IsMuted).ToList();
        return sounding.Count == 0 ? 0 : Math.Clamp(semitones, -sounding.Min(note => note.Pitch), RollViewport.MaxPitch - sounding.Max(note => note.Pitch));
    }

    /// <summary>The place of notes that have not moved.</summary>
    internal static RollArea AreaOf(List<RollNote> notes, RollDrumRows? drumRows) =>
        AreaOf(notes.Select(note => MovedNote(note, 0, 0, drumRows)).ToList(), drumRows);

    private static RollArea AreaOf(IReadOnlyList<RollNoteChange> notes, RollDrumRows? drumRows)
    {
        long firstTick = notes.Min(note => note.Start);
        long lastTick = notes.Max(note => note.Start + note.SoundTicks);
        var lowest = notes.MinBy(note => drumRows?.SlotOf(note.Pitch) ?? note.Pitch)!;
        var highest = notes.MaxBy(note => drumRows?.SlotOf(note.Pitch) ?? note.Pitch)!;
        return new RollArea(firstTick, lastTick, lowest.Pitch, highest.Pitch);
    }

    /// <summary>
    /// A move cut back so no note is written before the song. The written start counts, as the grid does: a note that sounds early keeps its small
    /// offset on the first beat, as after Humanize.
    /// </summary>
    internal static long NotBeforeSong(IEnumerable<RollNote> notes, long ticks) => Math.Max(ticks, -notes.Min(note => note.WrittenStart));

    private static long ClampTicks(RollModel model, List<RollNote> notes, long ticks)
    {
        if (ticks < 0)
        {
            return NotBeforeSong(notes, ticks);
        }

        long room = model.Time.SongEnd - notes.Max(note => note.Start + note.SoundTicks);
        return Math.Clamp(ticks, 0, Math.Max(0, room));
    }

    /// <summary>On a drum staff a pitch key moves the hits by rows (up = one row up), cut back so none leaves the rows.</summary>
    private static int ClampRows(RollDrumRows rows, List<RollNote> notes, int steps)
    {
        var slots = notes.Select(note => rows.SlotOf(note.Pitch) ?? 0).ToList();
        return Math.Clamp(steps, -slots.Min(), rows.Count - 1 - slots.Max());
    }

    private static string WhyNotADrumRow(RollKeyContext context, int sound)
    {
        if (context.DrumRows is null)
        {
            return DrumsHaveNoRows;
        }

        return context.DrumRows.SlotOf(sound) is null ? NoSuchDrum : "";
    }

    internal static string WhyNotMoved(List<RollNote> notes, long ticks, int semitones, bool isDrumStaff)
    {
        if (ticks == 0 && notes.All(note => note.IsMuted))
        {
            return MovePlanner.DeadNotesSentence;
        }

        if (ticks != 0)
        {
            return ticks < 0 ? AtTheStart : AtTheEnd;
        }

        if (isDrumStaff)
        {
            return semitones > 0 ? AtTheTopRow : AtTheBottomRow;
        }

        return semitones > 0 ? AtTheTop : AtTheBottom;
    }

    /// <summary>The note moved by ticks and by semitones (by rows on a drum staff: its drum is then the one of the row it lands on).</summary>
    private static RollNoteChange MovedNote(RollNote note, long ticks, int semitones, RollDrumRows? drumRows)
    {
        int pitch = note.IsMuted ? note.Pitch
            : drumRows is null ? note.Pitch + semitones
            : drumRows.SoundAtSlot((drumRows.SlotOf(note.Pitch) ?? 0) + semitones) ?? note.Pitch;
        return new RollNoteChange(note.Start + ticks, note.WrittenTicks, note.SoundTicks, pitch, note.Item, WrittenStart: note.WrittenStart + ticks);
    }

    private static RollChangeCommand NewCommand(
        RollKeyContext context, IReadOnlyList<SelectedItem> removals, IReadOnlyList<RollNoteChange> additions, string description, bool addsBarsAtEnd = false) =>
        new(context.TrackIndex, context.StaffIndex, context.VoiceIndex, removals, additions, description, context.GridStepTicks, context.TripletGrid, addsBarsAtEnd);
}
