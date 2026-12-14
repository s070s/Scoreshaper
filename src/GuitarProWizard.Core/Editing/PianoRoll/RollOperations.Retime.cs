using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Which part of a note an exact timing nudge moves (FR-E22): the whole note, only its start (the end stays) or only its end (the start stays).</summary>
public enum RollNudgePart
{
    WholeNote,
    StartOnly,
    EndOnly,
}

public static partial class RollOperations
{
    private const double TicksPerQuarter = 960;
    private const double MillisecondsPerMinute = 60000;
    private const double SameTempoLimit = 0.005;

    /// <summary>Reverse order (FR-E19): the order of the selected notes in time is reversed; each note keeps its length and a note that ended the selection starts it.</summary>
    public static RollOperationResult FlipBackToFront(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        // The mirror works on the written starts, so a strummed chord (one written start, its own offsets) stays one beat with its offsets.
        long first = chosen.Notes.Min(note => note.WrittenStart);
        long last = chosen.Notes.Max(note => note.WrittenStart + RollOperationSupport.ReachTicks(note.WrittenTicks, note.SoundTicks));
        var changing = chosen.Notes.Where(note => MirroredWrittenStart(note, first, last) != note.WrittenStart).ToList();
        if (changing.Count == 0)
        {
            return RollOperationResult.Refused("Nothing to flip. Select two or more notes that start at different times.");
        }

        var removals = changing.Select(note => note.Item).ToList();
        var changes = changing.Select(note => MovedWritten(note, MirroredWrittenStart(note, first, last))).ToList();
        return RollOperationSupport.Make(model, chosen, removals, changes, "Reverse order");
    }

    /// <summary>
    /// Stretch to tempo (FR-E20): the selection was played at <paramref name="sourceTempo"/> and is re-timed to sound the same at the song's tempo
    /// (the tempo of the bar of the first selected note): every start and length is multiplied by song tempo / source tempo, counted from the first note.
    /// </summary>
    public static RollOperationResult StretchToTempo(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, double sourceTempo)
    {
        if (sourceTempo < TempoCommand.LowestTempo || sourceTempo > TempoCommand.HighestTempo)
        {
            return RollOperationResult.Refused($"A tempo goes from {TempoCommand.LowestTempo} to {TempoCommand.HighestTempo} beats per minute.");
        }

        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        long first = chosen.Notes.Min(note => note.WrittenStart);
        double songTempo = RollPlayLine.TempoAt(score, model.Time.BarAt(first));
        if (Math.Abs(songTempo - sourceTempo) < SameTempoLimit)
        {
            return RollOperationResult.Refused($"The source tempo is the song's tempo ({Math.Round(songTempo)} BPM) already, so there is nothing to stretch.");
        }

        double factor = songTempo / sourceTempo;
        var changes = chosen.Notes.Select(note => StretchedNote(note, first, factor)).ToList();
        long end = changes.Max(change => change.Start + RollOperationSupport.ReachTicks(change.WrittenTicks, change.SoundTicks));
        if (end > model.Time.SongEnd)
        {
            return RollOperationResult.Refused(RollOperationSupport.PastSongEnd(model, end));
        }

        return RollOperationSupport.Make(model, chosen, chosen.Notes.Select(note => note.Item).ToList(), changes, "Stretch to tempo");
    }

    /// <summary>
    /// Exact timing nudge (FR-E22): the selected notes move by an exact number of ticks (a part of the note, see <see cref="RollNudgePart"/>). The result
    /// is not rounded to the grid: the note's own timing offset keeps it (MIDI only; a Guitar Pro save rounds it and warns).
    /// </summary>
    public static RollOperationResult NudgeBy(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, long ticks, RollNudgePart part)
    {
        if (ticks == 0)
        {
            return RollOperationResult.Refused("Choose how far to move the notes.");
        }

        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var changes = new List<RollNoteChange>();
        foreach (var note in chosen.Notes)
        {
            var moved = NudgedNote(note, ticks, part);
            if (moved is null)
            {
                return RollOperationResult.Refused("A note would become too short to write, so nothing was changed. Move less, or move the whole note.");
            }

            changes.Add(moved);
        }

        if (changes.Min(change => change.Start) < model.Time.BarStart(0))
        {
            return RollOperationResult.Refused("A note would move before the beginning of the song, so nothing was changed.");
        }

        long end = changes.Max(change => change.Start + RollOperationSupport.ReachTicks(change.WrittenTicks, change.SoundTicks));
        if (end > model.Time.SongEnd)
        {
            return RollOperationResult.Refused(RollOperationSupport.PastSongEnd(model, end));
        }

        return RollOperationSupport.Make(model, chosen, chosen.Notes.Select(note => note.Item).ToList(), changes, "Exact timing nudge");
    }

    /// <summary>
    /// The nudge that puts the part of the first selected note at the tick (FR-E22, "exact bar.beat.tick"): the start of the earliest note, or for
    /// <see cref="RollNudgePart.EndOnly"/> the earliest end; the other notes keep their distance to it.
    /// </summary>
    public static RollOperationResult NudgeTo(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, long tick, RollNudgePart part)
    {
        // The reference is the earliest of the notes that will move: tuplets and grace notes stay where they are, so they cannot set the place.
        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var selected = chosen.Notes;
        long reference = part == RollNudgePart.EndOnly
            ? selected.Min(note => note.Start + RollOperationSupport.ReachTicks(note.WrittenTicks, note.SoundTicks))
            : selected.Min(note => note.Start);
        if (reference == tick)
        {
            return RollOperationResult.Refused("The notes are at that place already.");
        }

        return NudgeBy(score, model, selection, tick - reference, part);
    }

    /// <summary>How many ticks a number of milliseconds is at a tempo (beats per minute, a quarter note a beat); rounded to a whole tick.</summary>
    public static long MillisecondsToTicks(double milliseconds, double tempo) =>
        (long)Math.Round(milliseconds * tempo * TicksPerQuarter / MillisecondsPerMinute);

    /// <summary>
    /// Fixed length percent, the gate (FR-E43): every selected note sounds the percentage of its written length (staccato below 100, legato at 100, ringing
    /// into the next note above). The written note stays as it is; the sound length is an exact value (rounded in a Guitar Pro save).
    /// </summary>
    public static RollOperationResult SetGate(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int percent)
    {
        if (percent < 1)
        {
            return RollOperationResult.Refused("A length percent must be 1 or more.");
        }

        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var changing = chosen.Notes.Where(note => GateTicks(note, percent) != note.SoundTicks).ToList();
        if (changing.Count == 0)
        {
            return RollOperationResult.Refused("The selected notes already have that length percent.");
        }

        var removals = changing.Select(note => note.Item).ToList();
        var changes = changing
            .Select(note => new RollNoteChange(note.Start, note.WrittenTicks, GateTicks(note, percent), note.Pitch, note.Item, note.StringNumber, WrittenStart: note.WrittenStart))
            .ToList();
        return RollOperationSupport.Make(model, chosen, removals, changes, "Fixed length percent");
    }

    // ----- Helpers -----

    private static int GateTicks(RollNote note, int percent) => Math.Max(1, (int)Math.Round(note.WrittenTicks * percent / 100.0));

    /// <summary>Where the written start of the note lies when the time from first to last is turned round: its end takes the place of its start.</summary>
    private static long MirroredWrittenStart(RollNote note, long first, long last) =>
        first + last - (note.WrittenStart + RollOperationSupport.ReachTicks(note.WrittenTicks, note.SoundTicks));

    /// <summary>The note written at another place, keeping its length and its own timing offset.</summary>
    private static RollNoteChange MovedWritten(RollNote note, long writtenStart) =>
        new(writtenStart + (note.Start - note.WrittenStart), note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item, note.StringNumber, WrittenStart: writtenStart);

    private static RollNoteChange StretchedNote(RollNote note, long first, double factor)
    {
        long writtenStart = first + (long)Math.Round((note.WrittenStart - first) * factor);
        int writtenTicks = Math.Max(1, (int)Math.Round(note.WrittenTicks * factor));
        int soundTicks = Math.Max(1, (int)Math.Round(note.SoundTicks * factor));
        return new RollNoteChange(writtenStart + (note.Start - note.WrittenStart), writtenTicks, soundTicks, note.Pitch, note.Item, note.StringNumber, WrittenStart: writtenStart);
    }

    /// <summary>The note nudged by ticks, or null when its length would drop under one tick.</summary>
    private static RollNoteChange? NudgedNote(RollNote note, long ticks, RollNudgePart part)
    {
        long startMove = part == RollNudgePart.EndOnly ? 0 : ticks;
        long lengthChange = part switch
        {
            RollNudgePart.StartOnly => -ticks,
            RollNudgePart.EndOnly => ticks,
            _ => 0,
        };
        long writtenTicks = note.WrittenTicks + lengthChange;
        long soundTicks = note.SoundTicks + lengthChange;
        if (writtenTicks < 1 || soundTicks < 1)
        {
            return null;
        }

        return new RollNoteChange(note.Start + startMove, (int)writtenTicks, (int)soundTicks, note.Pitch, note.Item, note.StringNumber, WrittenStart: note.WrittenStart + startMove);
    }
}
