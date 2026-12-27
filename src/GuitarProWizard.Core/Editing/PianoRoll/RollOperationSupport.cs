using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What a roll operation made: the command to apply as one undo step, or the sentence that says why it was refused.</summary>
/// <param name="Command">The command, or null when the operation was refused.</param>
/// <param name="Refusal">The plain-words reason when <paramref name="Command"/> is null, else "".</param>
/// <param name="Skipped">The sentence that names the notes the operation left as they were (tuplets, grace notes, unplayable notes), else "".</param>
public sealed record RollOperationResult(RollChangeCommand? Command, string Refusal, string Skipped = "")
{
    public bool IsRefused => Command is null;

    /// <summary>How many pasted notes were there already (the same pitch and start on a track without strings) and so were not written again.</summary>
    public int Joined { get; init; }

    /// <summary>True for a paste that was refused only because every note is there already.</summary>
    internal bool IsAllThere { get; init; }

    /// <summary>The pitches of the pasted notes that are written, in the order of the first notes the command places.</summary>
    internal IReadOnlyList<int> WrittenPitches { get; init; } = [];

    public static RollOperationResult Refused(string sentence) => new(null, sentence);
}

/// <summary>The selected notes an operation works on, and the sentence about those it leaves (tuplets, grace notes, and what the operation adds).</summary>
internal sealed record ChosenNotes(IReadOnlyList<RollNote> Notes, SkipReport Skips, string Refusal)
{
    /// <summary>Every selected note, also those left out: what a distance is measured on (R10-VL08-001).</summary>
    public IReadOnlyList<RollNote> Selected { get; init; } = [];
}

/// <summary>The steps every roll operation shares: finding the selected notes, skipping what cannot change, shortening overlaps, building the command.</summary>
internal static class RollOperationSupport
{
    public const string NoneSelected = "Select notes first.";

    /// <summary>Every note of the edited voice, sorted by start, then pitch, then note key (the order a stack of equal notes is cycled in).</summary>
    public static List<RollNote> EditedNotes(RollModel model) => OrderedByStart(RollKeyEdits.EditedNotes(model));

    /// <summary>The first note of the list (sorted by start) that starts after the tick, or null; a binary search, not a scan of every note.</summary>
    public static RollNote? FirstStartingAfter(List<RollNote> sortedNotes, long tick) => sortedNotes.ElementAtOrDefault(CountStartingBy(sortedNotes, tick));

    /// <summary>How many notes of the sorted list start at or before the tick: the place of the first later one.</summary>
    private static int CountStartingBy(List<RollNote> sortedNotes, long tick)
    {
        int low = 0;
        int high = sortedNotes.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (sortedNotes[middle].Start <= tick)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>The first note after the given note that is written in a later beat: a note of the same strummed chord (the same written start) is not the next note.</summary>
    public static RollNote? FirstInLaterBeat(List<RollNote> sortedNotes, RollNote note)
    {
        int position = CountStartingBy(sortedNotes, note.Start);
        while (position < sortedNotes.Count && sortedNotes[position].WrittenStart == note.WrittenStart)
        {
            position++;
        }

        return position < sortedNotes.Count ? sortedNotes[position] : null;
    }

    public static List<RollNote> OrderedByStart(IEnumerable<RollNote> notes) =>
        [.. notes.OrderBy(note => note.Start).ThenBy(note => note.Pitch).ThenBy(note => note.NoteKey).ThenBy(note => note.Position.Beat)];

    /// <summary>Makes the placed notes the selection, each with every piece of its tie: a tool names a held note by its first piece only.</summary>
    public static void SelectWithTies(Score score, Selection selection, IReadOnlyList<SelectedItem> notes)
    {
        selection.Clear();
        selection.Combine(score, SkipRules.WithTiedPieces(score, notes), SelectionCombine.Add);
    }

    /// <summary>
    /// The notes of the edited voice that the selection items address. A tie chain is one note: an item that names a later note of a chain
    /// finds the chain by its first note. Items of other tracks, other voices (faint notes) and whole beats are ignored.
    /// </summary>
    public static List<RollNote> SelectedNotes(Score score, RollModel model, IEnumerable<SelectedItem> selection)
    {
        var found = new List<RollNote>();
        // The set tells at once whether a note is in the list already (a search of the list for each item is slow for a whole song).
        var seen = new HashSet<RollNote>();
        foreach (var item in selection)
        {
            var note = model.Find(item) ?? FindThroughTie(score, model, item);
            if (note is not null && !note.IsFaint && seen.Add(note))
            {
                found.Add(note);
            }
        }

        return OrderedByStart(found);
    }

    private static RollNote? FindThroughTie(Score score, RollModel model, SelectedItem item)
    {
        var beat = item.NoteKey is null ? null : Selection.Find(score, item.Position);
        var note = beat is null ? null : Selection.NoteByKey(beat, item.NoteKey!.Value);
        if (note is null || !note.IsTieDestination)
        {
            return null;
        }

        var first = SkipRules.FirstOfTie(note);
        return model.Find(new SelectedItem(BeatPosition.Of(first.Beat), Selection.NoteKey(first)));
    }

    /// <summary>
    /// The selected notes without those the roll cannot change in time (tuplets and grace notes, D-skip), and the sentence that names what was left.
    /// <paramref name="extraReason"/> adds reasons of one operation (a drum track for Set pitch).
    /// </summary>
    public static ChosenNotes Choose(
        Score score, IReadOnlyCollection<SelectedItem> selection, RollModel model, Func<Beat, RollNote, SkipReason?>? extraReason = null, bool keepsWholeTuplets = false,
        bool keepsTupletNotes = false)
    {
        var selected = SelectedNotes(score, model, selection);
        if (selected.Count == 0)
        {
            return new ChosenNotes([], new SkipReport(), NoneSelected);
        }

        return SplitSkipped(score, selected, extraReason, keepsWholeTuplets, keepsTupletNotes);
    }

    /// <summary>
    /// <paramref name="keepsWholeTuplets"/> (the copy tools) keeps the notes of a tuplet group that are all among the candidates;
    /// <paramref name="keepsTupletNotes"/> (the tools that do not change the time) keeps every tuplet note.
    /// </summary>
    public static ChosenNotes SplitSkipped(
        Score score, IEnumerable<RollNote> candidates, Func<Beat, RollNote, SkipReason?>? extraReason = null, bool keepsWholeTuplets = false,
        bool keepsTupletNotes = false)
    {
        var items = keepsWholeTuplets ? candidates.Select(note => note.Item).ToHashSet() : [];
        var kept = new List<RollNote>();
        var report = new SkipReport();
        var reportedBeats = new HashSet<Beat>();
        var all = candidates.ToList();
        foreach (var note in all)
        {
            var beat = Selection.Find(score, note.Position);
            bool isInPartOfATuplet = note.InTuplet && !keepsTupletNotes && !(keepsWholeTuplets && beat is not null && RollTupletMoves.IsWholeGroupChosen(beat, items));
            var reason = note.IsGrace ? SkipReason.Grace : isInPartOfATuplet ? SkipReason.Tuplet : (SkipReason?)null;
            reason ??= beat is null ? null : extraReason?.Invoke(beat, note);
            if (reason is null)
            {
                kept.Add(note);
            }
            else if (beat is not null && reportedBeats.Add(beat))
            {
                report.Add(beat, reason.Value);
            }
        }

        string refusal = kept.Count == 0 ? $"Nothing was changed. {report.Sentence()}".Trim() : "";
        return new ChosenNotes(kept, report, refusal) { Selected = all };
    }

    /// <summary>
    /// Where moved notes are written, by their old written start: the notes of one beat take the same place, decided by the one with the smallest offset.
    /// </summary>
    public static Dictionary<long, long> MovedWrittenStarts(IReadOnlyList<RollNote> notes, long move)
    {
        var places = new Dictionary<long, long>();
        foreach (var beat in notes.GroupBy(note => note.WrittenStart))
        {
            var nearest = beat.MinBy(note => Math.Abs(note.Start - note.WrittenStart))!;
            places[beat.Key] = MovedWrittenStart(nearest, move);
        }

        return places;
    }

    /// <summary>
    /// A note that sounds a little early or late is written on the beat already: its written start stays when it is at least as near to the new sound as
    /// the moved one (rounded to a 64th, as the layout writes it).
    /// </summary>
    private static long MovedWrittenStart(RollNote note, long move)
    {
        long sound = note.Start + move;
        long moved = note.WrittenStart + move;
        bool isWrittenPlaceNearer = Math.Abs(sound - note.WrittenStart) <= Math.Abs(sound - RollOperations.On64th(moved));
        return isWrittenPlaceNearer ? note.WrittenStart : moved;
    }

    /// <summary>
    /// The mirror of <see cref="MovedWrittenStart"/> for notes of one written beat whose ends move: the written end stays when it is at least as near to
    /// the new sound's end as the moved one (rounded to a 64th). The note whose new end is nearest the written one decides for the beat.
    /// </summary>
    public static long MovedWrittenEnd(IEnumerable<RollNote> beat, long move)
    {
        var note = beat.MinBy(each => Math.Abs(each.Start + each.SoundTicks + move - (each.WrittenStart + each.WrittenTicks)))!;
        long oldEnd = note.WrittenStart + note.WrittenTicks;
        long sound = note.Start + note.SoundTicks + move;
        long moved = RollOperations.On64th(oldEnd + move);
        return Math.Abs(sound - oldEnd) <= Math.Abs(sound - moved) ? oldEnd : moved;
    }

    /// <summary>The first tick at or after the tick that lies on a grid line of its bar, never past the bar's end.</summary>
    public static long RoundUpToGrid(RollTimeMap time, long tick, double stepTicks)
    {
        if (stepTicks <= 0 || time.BarCount == 0)
        {
            return tick;
        }

        int bar = time.BarAt(tick);
        if (tick == time.BarStart(bar))
        {
            return tick;
        }

        long origin = time.GridOrigin(bar);
        // Half a tick of room: a line of an uneven step (7:4) is rounded to a whole tick and counts as that line.
        double line = Math.Ceiling((tick - origin - 0.5) / stepTicks);
        long rounded = origin + (long)Math.Round(line * stepTicks);
        return Math.Max(tick, Math.Min(rounded, time.BarEnd(bar)));
    }

    /// <summary>How long a note is drawn and counted: its written or its sound length, whichever is longer.</summary>
    public static int ReachTicks(int writtenTicks, int soundTicks) => Math.Max(writtenTicks, soundTicks);

    /// <summary>
    /// The note with a new sound and a new written value. The two have their own start and end, because a note can sound a little before or after
    /// its written place: the sound runs from <paramref name="start"/> to <paramref name="soundEnd"/>, the written note from
    /// <paramref name="writtenStart"/> to <paramref name="writtenEnd"/> (at least a 64th). The caller names a written end that can be written.
    /// </summary>
    public static RollNoteChange Resized(RollNote note, long start, long soundEnd, long writtenStart, long writtenEnd)
    {
        int writtenTicks = (int)Math.Max(LayoutPlanner.GridTicks, writtenEnd - writtenStart);
        int soundTicks = (int)Math.Max(1, soundEnd - start);
        return new RollNoteChange(start, writtenTicks, soundTicks, note.Pitch, note.Item, note.StringNumber, WrittenStart: writtenStart);
    }

    /// <summary>"The notes would last past the end of the song. Add 2 bars at the end first (GL17)."</summary>
    public static string PastSongEnd(RollModel model, long endTick)
    {
        var time = model.Time;
        long lastBarTicks = Math.Max(1, time.SongEnd - time.BarStart(time.BarCount - 1));
        long overTicks = endTick - time.SongEnd;
        long barsNeeded = (overTicks + lastBarTicks - 1) / lastBarTicks;
        string bars = Counts.Of((int)barsNeeded, "bar");
        return $"The notes would last past the end of the song. Add {bars} at the end of the song first, then try again.";
    }

    public static string Plural(int count, string noun) => Counts.Of(count, noun);

    /// <summary>The count with its noun and the verb that agrees with it: "1 note gets", "2 notes get".</summary>
    public static string Plural(int count, string noun, string verbForOne, string verbForMany) => $"{Plural(count, noun)} {Verb(count, verbForOne, verbForMany)}";

    /// <summary>The verb or word that agrees with the count: "gets" for 1, "get" for more.</summary>
    public static string Verb(int count, string forOne, string forMany) => count == 1 ? forOne : forMany;

    /// <summary>The word with "a" or "an" before it, by its first letter: "an Augmented", "a Major".</summary>
    public static string WithArticle(string word) => Counts.WithArticle(word);

    /// <summary>
    /// The command for the removals and additions, one undo step. Same-pitch notes that the change makes overlap are shortened first (D-overlap).
    /// </summary>
    public static RollOperationResult Make(
        RollModel model, ChosenNotes chosen, List<SelectedItem> removals, List<RollNoteChange> additions, string description, int stepTicks = 0, GridTuplet tripletGrid = default, bool addsBarsAtEnd = false)
    {
        int ownAdditions = additions.Count;
        ShortenEarlierOverlaps(model, removals, additions);
        var command = new RollChangeCommand(model.TrackIndex, model.StaffIndex, model.EditedVoice, removals, additions, description, stepTicks, tripletGrid, addsBarsAtEnd)
        {
            OwnAdditions = ownAdditions,
        };
        return new RollOperationResult(command, "", chosen.Skips.Sentence());
    }

    /// <summary>One note while overlaps are looked for: a note of the change (AdditionIndex 0 or more) or a note the change leaves alone (-1).</summary>
    private sealed class Span(long start, long writtenStart, int writtenTicks, int soundTicks, int pitch, RollNote? existing, int additionIndex)
    {
        public long Start { get; } = start;

        public long WrittenStart { get; } = writtenStart;

        public int WrittenTicks { get; set; } = writtenTicks;

        public int SoundTicks { get; set; } = soundTicks;

        public int Pitch { get; } = pitch;

        public RollNote? Existing { get; } = existing;

        public int AdditionIndex { get; } = additionIndex;

        public bool IsChanged { get; set; }
    }

    /// <summary>
    /// Where a changed or new note runs into a later note of the same pitch, the earlier of the two ends where the later starts. Notes with the same
    /// written start are not shortened (exact duplicates stay, GL60). An untouched note that is shortened joins the change as a resize; such notes come
    /// after the notes of the caller in the additions. A grace note takes no written time, so it shortens nothing.
    /// </summary>
    private static void ShortenEarlierOverlaps(RollModel model, List<SelectedItem> removals, List<RollNoteChange> additions)
    {
        var removed = removals.ToHashSet();
        var spans = additions.Select((change, index) => new Span(change.Start, change.WrittenStart ?? change.Start, change.WrittenTicks, change.SoundTicks, change.Pitch, null, index)).ToList();
        spans.AddRange(EditedNotes(model).Where(note => !note.IsGrace && !removed.Contains(note.Item))
            .Select(note => new Span(note.Start, note.WrittenStart, note.WrittenTicks, note.SoundTicks, note.Pitch, note, -1)));

        foreach (var samePitch in spans.GroupBy(span => span.Pitch))
        {
            var ordered = samePitch.OrderBy(span => span.WrittenStart).ThenBy(span => span.Start).ToList();
            for (int index = 0; index < ordered.Count; index++)
            {
                var later = ordered.Skip(index + 1).FirstOrDefault(span => span.WrittenStart > ordered[index].WrittenStart);
                ShortenIfOverlapping(ordered[index], later);
            }
        }

        foreach (var span in spans.Where(span => span.IsChanged))
        {
            if (span.Existing is null)
            {
                additions[span.AdditionIndex] = additions[span.AdditionIndex] with { WrittenTicks = span.WrittenTicks, SoundTicks = span.SoundTicks };
                continue;
            }

            removals.Add(span.Existing.Item);
            additions.Add(new RollNoteChange(span.Start, span.WrittenTicks, span.SoundTicks, span.Pitch, span.Existing.Item, span.Existing.StringNumber, WrittenStart: span.Existing.WrittenStart));
        }
    }

    private static void ShortenIfOverlapping(Span earlier, Span? later)
    {
        bool isInTheChange = earlier.AdditionIndex >= 0 || later?.AdditionIndex >= 0;
        if (later is null || !isInTheChange)
        {
            return;
        }

        // The written note ends where the later one is written, the sound where it starts to sound; neither gets longer.
        int writtenRoom = (int)(later.WrittenStart - earlier.WrittenStart);
        int soundRoom = (int)Math.Max(1, later.Start - earlier.Start);
        if (earlier.WrittenTicks <= writtenRoom && earlier.SoundTicks <= soundRoom)
        {
            return;
        }

        earlier.WrittenTicks = Math.Min(earlier.WrittenTicks, writtenRoom);
        earlier.SoundTicks = Math.Min(earlier.SoundTicks, soundRoom);
        earlier.IsChanged = true;
    }
}
