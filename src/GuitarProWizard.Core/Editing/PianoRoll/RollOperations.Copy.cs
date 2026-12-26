using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

public static partial class RollOperations
{
    /// <summary>The most notes Duplicate into time makes: a very long time selection with a tiny selection would otherwise make a huge song.</summary>
    private const int MostNotesIntoTime = 2000;

    /// <summary>The sentence of every roll tool that needs notes and has none selected (the roll's own one source).</summary>
    public const string NoneSelected = RollOperationSupport.NoneSelected;

    public const string NoTimeSelection = "Select a stretch of time first. Drag along the ruler, or use Time selection starts here and ends here.";

    /// <summary>
    /// Duplicate before (FR-E10): copies of the selected notes before the selection, the originals kept. A selection that starts on a bar line goes back
    /// whole bars until it fits before its own start; any other one as far back as it is long (rounded up to the grid).
    /// </summary>
    public static RollOperationResult DuplicateBefore(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int stepTicks, GridTuplet tripletGrid = default)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        long span = DistanceBack(model.Time, chosen.Selected, tripletGrid.ExactStepTicks(stepTicks));
        if (span == 0)
        {
            return RollOperationResult.Refused("The copies would start before the beginning of the song. There is not enough room before the selection.");
        }

        var copies = chosen.Notes.Select(note => CopyMovedBy(note, -span)).ToList();
        return MakeCopies(model, chosen, copies, "Duplicate before", stepTicks, tripletGrid);
    }

    /// <summary>
    /// Duplicate into time (FR-E44): the selected notes are copied one after the other, each copy as far on as the selection is long (rounded
    /// up to the grid), starting at the start of the time selection, until the time selected is full. A phrase that starts on a bar line and fills its
    /// bars is repeated on the bar lines instead. A note that would start after the end is left out and
    /// one that runs over the end is cut there; a copy that would sit exactly on a selected note is not made.
    /// </summary>
    public static RollOperationResult DuplicateIntoTimeSelection(
        Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, RollTimeRange? timeSelection, int stepTicks, GridTuplet tripletGrid = default)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        if (timeSelection is null || timeSelection.IsEmpty)
        {
            return RollOperationResult.Refused(NoTimeSelection);
        }

        var window = timeSelection.Normalized();
        long windowStart = Math.Max(window.Start, model.Time.BarStart(0));
        long windowEnd = Math.Min(window.End, model.Time.SongEnd);
        if (windowEnd <= windowStart)
        {
            return RollOperationResult.Refused("The time selection is outside the song.");
        }

        long selectionStart = WrittenStartOf(chosen.Selected);
        // Filling a stretch of time repeats the notes themselves (a single note repeats every step), so it keeps the grid rule, not whole bars:
        // only a phrase of whole bars, put from a bar line on, stays on the bar lines.
        long end = WrittenEnd(chosen.Selected);
        bool staysOnBarLines = FillsBars(model.Time, selectionStart, end) && StartsOnABarLine(model.Time, windowStart);
        var copyStarts = staysOnBarLines
            ? StartsOnBarLines(model.Time, windowStart, windowEnd, end - selectionStart)
            : StartsEvery(RollOperationSupport.RoundUpToGrid(model.Time, end, tripletGrid.ExactStepTicks(stepTicks)) - selectionStart, windowStart, windowEnd);
        if ((long)copyStarts.Count * chosen.Notes.Count > MostNotesIntoTime)
        {
            return RollOperationResult.Refused($"The copies would be more than {MostNotesIntoTime} notes. Select a shorter time.");
        }

        var copies = new List<RollNoteChange>();
        foreach (long copyStart in copyStarts)
        {
            long shift = copyStart - selectionStart;
            copies.AddRange(chosen.Notes.Select(note => CopyCutAt(note, shift, windowEnd)).OfType<RollNoteChange>().Where(copy => !IsOnASelectedNote(copy, chosen.Notes)));
        }

        if (copies.Count == 0)
        {
            return RollOperationResult.Refused("Nothing to copy. The selected notes already fill the time selected.");
        }

        return MakeCopies(model, chosen, copies, "Duplicate into time", stepTicks, tripletGrid);
    }

    /// <summary>
    /// Repeat (FR-D11): <paramref name="copies"/> copies of the selected notes, one after the other, each placed after the one before it as Duplicate after
    /// places its copy (<see cref="CopyShifts"/>); the originals are kept. A click on the repeat button makes one copy.
    /// </summary>
    public static RollOperationResult Repeat(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int copies, int stepTicks, GridTuplet tripletGrid = default)
    {
        if (copies < 1)
        {
            return RollOperationResult.Refused("Choose how many copies to make.");
        }

        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        if (copies * chosen.Notes.Count > MostNotesIntoTime)
        {
            return RollOperationResult.Refused($"The copies would be more than {MostNotesIntoTime} notes. Select fewer notes or make fewer copies.");
        }

        var shifts = CopyShifts(model.Time, chosen.Selected, copies, tripletGrid.ExactStepTicks(stepTicks));
        long copiesEnd = WrittenEnd(chosen.Notes) + shifts[^1];
        if (copiesEnd > model.Time.SongEnd)
        {
            return RollOperationResult.Refused(RollOperationSupport.PastSongEnd(model, copiesEnd));
        }

        var made = shifts.SelectMany(shift => chosen.Notes.Select(note => CopyMovedBy(note, shift))).ToList();

        return MakeCopies(model, chosen, made, "Repeat", stepTicks, tripletGrid);
    }

    /// <summary>The faint marks of the copies <see cref="Repeat"/> would make, to show while the repeat button is dragged; none when the selection cannot be repeated.</summary>
    public static IReadOnlyList<RollGhost> RepeatGhosts(
        Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int copies, int stepTicks, GridTuplet tripletGrid = default)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        if (chosen.Refusal.Length > 0 || copies * chosen.Notes.Count > MostNotesIntoTime)
        {
            return [];
        }

        var shifts = CopyShifts(model.Time, chosen.Selected, copies, tripletGrid.ExactStepTicks(stepTicks));
        return [.. shifts.SelectMany(shift => chosen.Notes.Select(note => new RollGhost(note.Start + shift, note.SoundTicks, note.Pitch, IsErase: false)))];
    }

    /// <summary>
    /// How far each of the first <paramref name="copies"/> copies of <see cref="Repeat"/> and <see cref="RepeatGhosts"/> is from the selection; empty when the
    /// selection cannot be repeated.
    /// </summary>
    public static IReadOnlyList<long> RepeatShifts(
        Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int copies, int stepTicks, GridTuplet tripletGrid = default)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        return chosen.Refusal.Length > 0 ? [] : CopyShifts(model.Time, chosen.Selected, copies, tripletGrid.ExactStepTicks(stepTicks));
    }

    // ----- Helpers -----

    private const string NotesThereAlready = "These notes are there already.";

    /// <summary>
    /// The command for the copies. On a track without strings a copy of a note that stands at its place already is left out as in a paste
    /// (<see cref="JoinEqualNotes"/>), and the result says how many.
    /// </summary>
    private static RollOperationResult MakeCopies(
        RollModel model, ChosenNotes chosen, List<RollNoteChange> copies, string description, int stepTicks, GridTuplet tripletGrid)
    {
        var removals = new List<SelectedItem>();
        var lengthened = new List<RollNoteChange>();
        int joined = 0;
        if (model.Writing != NoteWriting.Strings)
        {
            // A copy carries no velocity of its own: it has that of the note it comes from. Two equal notes of one beat (a pad that fired twice) are one item.
            var velocities = chosen.Notes.GroupBy(note => note.Item).ToDictionary(same => same.Key, same => same.Max(note => note.Velocity));
            joined = JoinEqualNotes(model, copies, removals, lengthened, copy => velocities[copy.From!]);
        }

        if (copies.Count == 0 && lengthened.Count == 0)
        {
            return RollOperationResult.Refused(NotesThereAlready) with { Joined = joined, IsAllThere = true };
        }

        var made = RollOperationSupport.Make(model, chosen, removals, [.. copies, .. lengthened], description, stepTicks, tripletGrid);
        return made with { Joined = joined, Skipped = RollEditorKeys.JoinedMessage(made.Skipped, JoinedSentence(joined)) };
    }

    /// <summary>True for a phrase that starts on a bar line and ends less than one beat before one.</summary>
    private static bool FillsBars(RollTimeMap time, long start, long end)
    {
        int lastBar = time.BarAt(Math.Min(end, time.SongEnd) - 1);
        return StartsOnABarLine(time, start) && BarEndAfter(time, end) - end < time.BeatTicks(lastBar);
    }

    /// <summary>The starts of the copies when each begins where the bar ends in which the one before it ends.</summary>
    private static List<long> StartsOnBarLines(RollTimeMap time, long windowStart, long windowEnd, long length)
    {
        var starts = new List<long>();
        for (long start = windowStart; start < windowEnd; start = BarEndAfter(time, start + length))
        {
            starts.Add(start);
        }

        return starts;
    }

    /// <summary>The starts of the copies one span apart, until the time selected is full.</summary>
    private static List<long> StartsEvery(long span, long windowStart, long windowEnd)
    {
        int rounds = (int)((windowEnd - windowStart + span - 1) / span);
        return [.. Enumerable.Range(0, rounds).Select(round => windowStart + (round * span))];
    }

    // The start, end and bars of a selection are the written ones: a note only heard past a bar line does not make the selection a bar longer.

    private static long WrittenStartOf(IReadOnlyList<RollNote> notes) => notes.Min(note => note.WrittenStart);

    private static long WrittenEnd(IReadOnlyList<RollNote> notes) => notes.Max(note => note.WrittenStart + note.WrittenTicks);

    private static bool StartsOnABarLine(RollTimeMap time, long tick) => tick == time.BarStart(time.BarAt(tick));

    /// <summary>
    /// How far each copy is from the selection. A selection that starts on a bar line is a bar-long idea: every copy starts at the end of the bar in which the
    /// one before it ends, whatever the time signatures. Any other selection is rounded up to the grid and copied at that distance.
    /// </summary>
    private static List<long> CopyShifts(RollTimeMap time, IReadOnlyList<RollNote> notes, int copies, double stepTicks)
    {
        long start = WrittenStartOf(notes);
        long end = WrittenEnd(notes);
        if (!StartsOnABarLine(time, start))
        {
            long distance = RollOperationSupport.RoundUpToGrid(time, end, stepTicks) - start;
            return [.. Enumerable.Range(1, copies).Select(round => distance * round)];
        }

        var shifts = new List<long>();
        long copyStart = start;
        for (int round = 0; round < copies; round++)
        {
            copyStart = BarEndAfter(time, copyStart + (end - start));
            shifts.Add(copyStart - start);
        }

        return shifts;
    }

    /// <summary>The end of the bar in which something ending at the tick ends (a bar line ends the bar before it); after the song its last bar length repeats.</summary>
    private static long BarEndAfter(RollTimeMap time, long end)
    {
        if (end <= time.SongEnd)
        {
            return time.BarEnd(time.BarAt(end - 1));
        }

        long lastBarTicks = Math.Max(1, time.SongEnd - time.BarStart(time.BarCount - 1));
        long barsPast = (end - time.SongEnd + lastBarTicks - 1) / lastBarTicks;
        return time.SongEnd + (barsPast * lastBarTicks);
    }

    /// <summary>How far before the selection Duplicate before puts its copy; 0 when there is no room.</summary>
    private static long DistanceBack(RollTimeMap time, IReadOnlyList<RollNote> notes, double stepTicks)
    {
        long start = WrittenStartOf(notes);
        long length = WrittenEnd(notes) - start;
        if (!StartsOnABarLine(time, start))
        {
            long distance = RollOperationSupport.RoundUpToGrid(time, start + length, stepTicks) - start;
            return start - distance < time.BarStart(0) ? 0 : distance;
        }

        for (int bar = time.BarAt(start) - 1; bar >= 0; bar--)
        {
            if (time.BarStart(bar) + length <= start)
            {
                return start - time.BarStart(bar);
            }
        }

        return 0;
    }

    /// <summary>A copy of the note moved by ticks; it comes from the note, so it keeps its techniques and exact values, and a strummed chord stays one beat.</summary>
    private static RollNoteChange CopyMovedBy(RollNote note, long ticks) =>
        new(note.Start + ticks, note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item, WrittenStart: note.WrittenStart + ticks);

    /// <summary>A copy of the note moved by ticks and cut at the end tick; null when it would be written at or after that tick.</summary>
    private static RollNoteChange? CopyCutAt(RollNote note, long ticks, long endTick)
    {
        var copy = CopyMovedBy(note, ticks);
        long writtenStart = note.WrittenStart + ticks;
        if (writtenStart >= endTick)
        {
            return null;
        }

        int writtenTicks = (int)Math.Min(copy.WrittenTicks, endTick - writtenStart);
        int soundTicks = (int)Math.Clamp(endTick - copy.Start, 1, copy.SoundTicks);
        return copy with { WrittenTicks = writtenTicks, SoundTicks = soundTicks };
    }

    private static bool IsOnASelectedNote(RollNoteChange copy, IReadOnlyList<RollNote> notes) =>
        notes.Any(note => note.WrittenStart == copy.WrittenStart && note.Pitch == copy.Pitch);
}
