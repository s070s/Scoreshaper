using AlphaTab.Model;
using GuitarProWizard.Core.Music;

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
    private const long SixteenthTicks = 240;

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
        // The written end: a note that rings on a little longer than written takes no more room.
        long last = chosen.Notes.Max(note => note.WrittenStart + note.WrittenTicks);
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
        double songTempo = RollPlayLine.TempoAtTick(score, first);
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
    public static RollOperationResult NudgeBy(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, long ticks, RollNudgePart part) =>
        Nudge(score, model, selection, _ => ticks, part, writtenMoveOf: null);

    /// <summary>
    /// The nudge by a time: each note moves by the ticks the time is at its own tempo (at its written start, for an End only nudge at its written end).
    /// The page follows only by whole sixteenths, and only when the whole note moves; the exact timing carries the rest.
    /// </summary>
    public static RollOperationResult NudgeByMilliseconds(
        Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int milliseconds, RollNudgePart part)
    {
        var tempos = new TempoCurve(score);
        double TempoFor(RollNote note) => tempos.At(part == RollNudgePart.EndOnly ? note.WrittenStart + note.WrittenTicks : note.WrittenStart);
        long TicksOf(RollNote note) => MillisecondsToTicks(milliseconds, TempoFor(note));
        var notes = RollOperationSupport.SelectedNotes(score, model, selection);
        if (milliseconds != 0 && notes.Count > 0 && notes.All(note => TicksOf(note) == 0))
        {
            double tempo = TempoFor(notes.MinBy(note => note.WrittenStart)!);
            return RollOperationResult.Refused($"{milliseconds} ms is too short to count at {Math.Round(tempo)} BPM. Type a bigger number.");
        }

        return Nudge(score, model, selection, TicksOf, part, ticks => part == RollNudgePart.WholeNote ? WholeSixteenths(ticks) : 0);
    }

    /// <summary>The ticks rounded to whole sixteenths; half a sixteenth stays where it is.</summary>
    private static long WholeSixteenths(long ticks) =>
        Math.Sign(ticks) * ((Math.Abs(ticks) + (SixteenthTicks / 2) - 1) / SixteenthTicks) * SixteenthTicks;

    /// <summary>
    /// The nudge; <paramref name="ticksOf"/> says how far each note's sound moves. <paramref name="writtenMoveOf"/> says how far the page moves for so
    /// many ticks when the caller has its own rule (an exact place, a time), else null.
    /// </summary>
    private static RollOperationResult Nudge(
        Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, Func<RollNote, long> ticksOf, RollNudgePart part,
        Func<long, long>? writtenMoveOf)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        if (chosen.Notes.All(note => ticksOf(note) == 0))
        {
            return RollOperationResult.Refused("Choose how far to move the notes.");
        }

        var writtenStarts = NudgedWrittenStarts(chosen.Notes, ticksOf, part, writtenMoveOf);
        var writtenEnds = part == RollNudgePart.EndOnly ? NudgedWrittenEnds(chosen.Notes, ticksOf, writtenMoveOf) : new Dictionary<(long, int), long>();
        var changes = new List<RollNoteChange>();
        foreach (var note in chosen.Notes)
        {
            long ticks = ticksOf(note);
            var moved = part == RollNudgePart.EndOnly
                ? ResizedEnd(note, ticks, writtenEnds[(note.WrittenStart, note.WrittenTicks)])
                : NudgedNote(note, ticks, part, writtenStarts[note.WrittenStart]);
            if (moved is null)
            {
                return RollOperationResult.Refused("A note would become too short to write, so nothing was changed. Move less, or move the whole note.");
            }

            changes.Add(moved);
        }

        if (changes.Min(change => Math.Min(change.Start, change.WrittenStart!.Value)) < model.Time.BarStart(0))
        {
            return RollOperationResult.Refused("A note would move before the beginning of the song, so nothing was changed.");
        }

        // Only the written note has to fit: its sound may ring over the end of the song by its own small offset.
        long end = changes.Max(change => change.WrittenStart!.Value + change.WrittenTicks);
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
            ? selected.Min(note => note.Start + note.SoundTicks)
            : selected.Min(note => note.Start);
        if (reference == tick)
        {
            return RollOperationResult.Refused("The notes are at that place already.");
        }

        // A place on the 64th grid can be written as it is: the earliest note goes there (or ends there), and the others keep their written distance to it.
        var earliest = part == RollNudgePart.EndOnly ? selected.MinBy(note => note.Start + note.SoundTicks)! : selected.MinBy(note => note.Start)!;
        long writtenPlace = part == RollNudgePart.EndOnly ? earliest.WrittenStart + earliest.WrittenTicks : earliest.WrittenStart;
        long? writtenMove = On64th(tick) == tick ? tick - writtenPlace : null;
        return Nudge(score, model, selection, _ => tick - reference, part, writtenMove is { } move ? _ => move : null);
    }

    /// <summary>How many ticks a number of milliseconds is at a tempo (beats per minute, a quarter note a beat); rounded to a whole tick.</summary>
    public static long MillisecondsToTicks(double milliseconds, double tempo) =>
        (long)Math.Round(milliseconds * tempo * TicksPerQuarter / MillisecondsPerMinute);

    private const string CannotRingLonger = "The selected notes cannot ring longer: the next note of the same pitch or on the same string starts where they end.";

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

        var room = percent > 100 ? RoomToRing(model) : [];
        var changing = chosen.Notes.Where(note => GateTicks(note, percent, room) != note.SoundTicks).ToList();
        if (changing.Count == 0)
        {
            bool isStopped = chosen.Notes.Any(note => GateTicks(note, percent, room) < GateTicks(note, percent, []));
            return RollOperationResult.Refused(isStopped ? CannotRingLonger : "The selected notes already have that length percent.");
        }

        var removals = changing.Select(note => note.Item).ToList();
        var changes = changing
            .Select(note => new RollNoteChange(note.Start, note.WrittenTicks, GateTicks(note, percent, room), note.Pitch, note.Item, note.StringNumber, WrittenStart: note.WrittenStart))
            .ToList();
        return RollOperationSupport.Make(model, chosen, removals, changes, "Fixed length percent");
    }

    // ----- Helpers -----

    /// <summary>
    /// Where the written ends of an End only nudge go, by old written start and length: by the caller's own rule when it has one,
    /// else by the same rule as the written starts (<see cref="RollOperationSupport.MovedWrittenEnd"/>).
    /// </summary>
    private static Dictionary<(long, int), long> NudgedWrittenEnds(
        IReadOnlyList<RollNote> notes, Func<RollNote, long> ticksOf, Func<long, long>? writtenMoveOf)
    {
        var ends = new Dictionary<(long, int), long>();
        foreach (var beat in notes.GroupBy(note => (note.WrittenStart, note.WrittenTicks)))
        {
            long oldEnd = beat.Key.WrittenStart + beat.Key.WrittenTicks;
            long ticks = ticksOf(beat.First());
            ends[beat.Key] = writtenMoveOf is null ? RollOperationSupport.MovedWrittenEnd(beat, ticks) : oldEnd + writtenMoveOf(ticks);
        }

        return ends;
    }

    /// <summary>The note with its sound ending so many ticks later and written to the given end; null when it would sound under one tick.</summary>
    private static RollNoteChange? ResizedEnd(RollNote note, long ticks, long writtenEnd)
    {
        long soundEnd = note.Start + note.SoundTicks + ticks;
        return soundEnd - note.Start < 1 ? null : RollOperationSupport.Resized(note, note.Start, soundEnd, note.WrittenStart, writtenEnd);
    }

    /// <summary>The sound length of the percentage; past the written length only as far as the note has room to ring on.</summary>
    private static int GateTicks(RollNote note, int percent, Dictionary<SelectedItem, long> room)
    {
        int wanted = Math.Max(1, (int)Math.Round(note.WrittenTicks * percent / 100.0));
        if (!room.TryGetValue(note.Item, out long ticks))
        {
            return wanted;
        }

        return (int)Math.Min(wanted, Math.Max(note.WrittenTicks, ticks));
    }

    /// <summary>
    /// How long each note can sound: to where the next note of its pitch or on its string is written, which cannot sound beside it. A note with no such
    /// note after it has no entry.
    /// </summary>
    private static Dictionary<SelectedItem, long> RoomToRing(RollModel model)
    {
        var room = new Dictionary<SelectedItem, long>();
        var nextOfPitch = new Dictionary<int, long>();
        var nextOnString = new Dictionary<int, long>();
        var chords = RollOperationSupport.EditedNotes(model).Where(note => !note.IsGrace).GroupBy(note => note.WrittenStart).OrderByDescending(chord => chord.Key);
        foreach (var chord in chords)
        {
            foreach (var note in chord)
            {
                long next = nextOfPitch.GetValueOrDefault(note.Pitch, long.MaxValue);
                next = note.StringNumber is { } line ? Math.Min(next, nextOnString.GetValueOrDefault(line, long.MaxValue)) : next;
                if (next < long.MaxValue)
                {
                    room[note.Item] = next - note.Start;
                }
            }

            foreach (var note in chord)
            {
                nextOfPitch[note.Pitch] = chord.Key;
                if (note.StringNumber is { } line)
                {
                    nextOnString[line] = chord.Key;
                }
            }
        }

        return room;
    }

    /// <summary>Where the written start of the note lies when the time from first to last is turned round: its end takes the place of its start.</summary>
    private static long MirroredWrittenStart(RollNote note, long first, long last) =>
        first + last - (note.WrittenStart + note.WrittenTicks);

    /// <summary>The note written at another place, keeping its length and its own timing offset.</summary>
    private static RollNoteChange MovedWritten(RollNote note, long writtenStart) =>
        new(writtenStart + (note.Start - note.WrittenStart), note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item, note.StringNumber, WrittenStart: writtenStart);

    private static RollNoteChange StretchedNote(RollNote note, long first, double factor)
    {
        long writtenStart = first + (long)Math.Round((note.WrittenStart - first) * factor);
        int writtenTicks = Math.Max(1, (int)Math.Round(note.WrittenTicks * factor));
        int soundTicks = Math.Max(1, (int)Math.Round(note.SoundTicks * factor));
        // The note's shift against its written place is a time too, so it stretches with the rest.
        long shift = (long)Math.Round((note.Start - note.WrittenStart) * factor);
        return new RollNoteChange(writtenStart + shift, writtenTicks, soundTicks, note.Pitch, note.Item, note.StringNumber, WrittenStart: writtenStart);
    }

    /// <summary>Where the nudged notes are written, by their old written start.</summary>
    private static Dictionary<long, long> NudgedWrittenStarts(
        IReadOnlyList<RollNote> notes, Func<RollNote, long> ticksOf, RollNudgePart part, Func<long, long>? writtenMoveOf)
    {
        if (part == RollNudgePart.EndOnly)
        {
            return notes.Select(note => note.WrittenStart).Distinct().ToDictionary(start => start, start => start);
        }

        var places = new Dictionary<long, long>();
        foreach (var beat in notes.GroupBy(note => note.WrittenStart))
        {
            // The notes of one beat are written at one place, so they have one tempo and move by the same ticks.
            var members = beat.ToList();
            long ticks = ticksOf(members[0]);
            places[beat.Key] = writtenMoveOf is null
                ? RollOperationSupport.MovedWrittenStarts(members, ticks)[beat.Key]
                : beat.Key + writtenMoveOf(ticks);
        }

        return places;
    }

    /// <summary>The note nudged by ticks and written at the given start, or null when its length would drop under one tick.</summary>
    private static RollNoteChange? NudgedNote(RollNote note, long ticks, RollNudgePart part, long writtenStart)
    {
        long soundChange = part == RollNudgePart.StartOnly ? -ticks : 0;
        // When only the start moves, the written end stays where it was.
        long writtenChange = part == RollNudgePart.StartOnly ? note.WrittenStart - writtenStart : soundChange;
        long writtenTicks = note.WrittenTicks + writtenChange;
        long soundTicks = note.SoundTicks + soundChange;
        if (writtenTicks < 1 || soundTicks < 1)
        {
            return null;
        }

        return new RollNoteChange(note.Start + ticks, (int)writtenTicks, (int)soundTicks, note.Pitch, note.Item, note.StringNumber, WrittenStart: writtenStart);
    }
}
