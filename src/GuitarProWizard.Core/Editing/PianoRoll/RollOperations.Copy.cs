using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

public static partial class RollOperations
{
    /// <summary>The most notes Duplicate into time makes: a very long time selection with a tiny selection would otherwise make a huge song.</summary>
    private const int MostNotesIntoTime = 2000;

    /// <summary>The sentence of every roll tool that needs notes and has none selected (the roll's own one source).</summary>
    public const string NoneSelected = RollOperationSupport.NoneSelected;

    public const string NoTimeSelection = "Select a stretch of time on the ruler first.";

    /// <summary>Duplicate before (FR-E10): copies of the selected notes right before the selection, as far back as the selection is long (rounded up to the grid); the originals are kept.</summary>
    public static RollOperationResult DuplicateBefore(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int stepTicks, GridTuplet tripletGrid = default)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        long selectionStart = chosen.Notes.Min(note => note.Start);
        long span = RoundedSpan(model, chosen.Notes, stepTicks);
        if (selectionStart - span < model.Time.BarStart(0))
        {
            return RollOperationResult.Refused("The copies would start before the beginning of the song. There is not enough room before the selection.");
        }

        var copies = chosen.Notes.Select(note => CopyMovedBy(note, -span)).ToList();
        return RollOperationSupport.Make(model, chosen, [], copies, "Duplicate before", stepTicks, tripletGrid);
    }

    /// <summary>
    /// Duplicate into time (FR-E44): the selected notes are copied one after the other, each copy as far on as the selection is long (rounded
    /// up to the grid), starting at the start of the time selection, until the time selected is full. A note that would start after the end is left out and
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

        long selectionStart = chosen.Notes.Min(note => note.Start);
        // Filling a stretch of time repeats the notes themselves (a single note repeats every step), so it keeps the grid rule, not whole bars.
        long span = RoundedSpan(model, chosen.Notes, stepTicks, keepsBars: false);
        long rounds = (windowEnd - windowStart + span - 1) / span;
        if (rounds * chosen.Notes.Count > MostNotesIntoTime)
        {
            return RollOperationResult.Refused($"The copies would be more than {MostNotesIntoTime} notes. Select a shorter time or more notes.");
        }

        var copies = new List<RollNoteChange>();
        for (long round = 0; round < rounds; round++)
        {
            long shift = windowStart + round * span - selectionStart;
            copies.AddRange(chosen.Notes.Select(note => CopyCutAt(note, shift, windowEnd)).OfType<RollNoteChange>().Where(copy => !IsOnASelectedNote(copy, chosen.Notes)));
        }

        if (copies.Count == 0)
        {
            return RollOperationResult.Refused("Nothing to copy. The selected notes already fill the time selected.");
        }

        return RollOperationSupport.Make(model, chosen, [], copies, "Duplicate into time", stepTicks, tripletGrid);
    }

    /// <summary>
    /// Repeat (FR-D11): <paramref name="copies"/> copies of the selected notes, one after the other, the first right after the selection (as far on as the
    /// selection is long, rounded up to the grid, like Duplicate after); the originals are kept. A click on the repeat button makes one copy.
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

        long span = RoundedSpan(model, chosen.Notes, stepTicks);
        long selectionEnd = chosen.Notes.Max(note => note.Start + RollOperationSupport.ReachTicks(note.WrittenTicks, note.SoundTicks));
        long copiesEnd = selectionEnd + (span * copies);
        if (copiesEnd > model.Time.SongEnd)
        {
            return RollOperationResult.Refused(RollOperationSupport.PastSongEnd(model, copiesEnd));
        }

        var made = new List<RollNoteChange>();
        for (int round = 1; round <= copies; round++)
        {
            made.AddRange(chosen.Notes.Select(note => CopyMovedBy(note, span * round)));
        }

        return RollOperationSupport.Make(model, chosen, [], made, "Repeat", stepTicks, tripletGrid);
    }

    /// <summary>The faint marks of the copies <see cref="Repeat"/> would make, to show while the repeat button is dragged; none when the selection cannot be repeated.</summary>
    public static IReadOnlyList<RollGhost> RepeatGhosts(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int copies, int stepTicks)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        if (chosen.Refusal.Length > 0 || copies * chosen.Notes.Count > MostNotesIntoTime)
        {
            return [];
        }

        long span = RoundedSpan(model, chosen.Notes, stepTicks);
        return [.. Enumerable.Range(1, copies).SelectMany(round => chosen.Notes.Select(note => new RollGhost(note.Start + (span * round), note.SoundTicks, note.Pitch, IsErase: false)))];
    }

    /// <summary>The distance between a note and its copy that <see cref="Repeat"/> and <see cref="RepeatGhosts"/> use; 0 when the selection cannot be repeated.</summary>
    public static long RepeatDistance(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int stepTicks)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        return chosen.Refusal.Length > 0 ? 0 : RoundedSpan(model, chosen.Notes, stepTicks);
    }

    // ----- Helpers -----

    /// <summary>
    /// How far the selection reaches from its first start to its last end, rounded up to the grid: the distance between a note and its copy. A selection
    /// that starts on a bar line is a bar-long idea, so its distance is rounded up to whole bars (the length of its first bar) and the copy starts on a bar line.
    /// </summary>
    private static long RoundedSpan(RollModel model, IReadOnlyList<RollNote> notes, int stepTicks, bool keepsBars = true)
    {
        long start = notes.Min(note => note.Start);
        long end = notes.Max(note => note.Start + RollOperationSupport.ReachTicks(note.WrittenTicks, note.SoundTicks));
        int firstBar = model.Time.BarAt(start);
        long barTicks = model.Time.BarEnd(firstBar) - model.Time.BarStart(firstBar);
        if (keepsBars && start == model.Time.BarStart(firstBar) && barTicks > 0)
        {
            long wholeBars = Math.Max(1, (end - start + barTicks - 1) / barTicks);
            return wholeBars * barTicks;
        }

        return RollOperationSupport.RoundUpToGrid(model.Time, end, stepTicks) - start;
    }

    /// <summary>A copy of the note moved by ticks; it comes from the note, so it keeps its techniques and exact values, and a strummed chord stays one beat.</summary>
    private static RollNoteChange CopyMovedBy(RollNote note, long ticks) =>
        new(note.Start + ticks, note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item, WrittenStart: note.WrittenStart + ticks);

    /// <summary>A copy of the note moved by ticks and cut at the end tick; null when it would start at or after that tick.</summary>
    private static RollNoteChange? CopyCutAt(RollNote note, long ticks, long endTick)
    {
        var copy = CopyMovedBy(note, ticks);
        if (copy.Start >= endTick)
        {
            return null;
        }

        int room = (int)(endTick - copy.Start);
        return copy with { WrittenTicks = Math.Min(copy.WrittenTicks, room), SoundTicks = Math.Min(copy.SoundTicks, room) };
    }

    private static bool IsOnASelectedNote(RollNoteChange copy, IReadOnlyList<RollNote> notes) =>
        notes.Any(note => note.Start == copy.Start && note.Pitch == copy.Pitch);
}
