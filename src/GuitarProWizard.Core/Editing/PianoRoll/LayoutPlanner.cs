using AlphaTab.Model;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>A bar of the range: its index in the staff, its absolute start and length in ticks, and its master bar.</summary>
internal sealed record BarSpan(int Index, long Start, int Length, MasterBar Master)
{
    public long End => Start + Length;

    /// <summary>The position in <paramref name="bars"/> (in time order) of the bar that holds the tick: the first for an earlier tick, the last for a later one.</summary>
    public static int PositionAt(IReadOnlyList<BarSpan> bars, long tick)
    {
        int low = 0;
        int high = bars.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (bars[middle].Start <= tick)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }
}

/// <summary>
/// A note as it will be written: its place on the staff (string and fret) and its MIDI values for the first piece and for the tied pieces after it.
/// <see cref="ChainStart"/> is where the note's first piece starts. A held note (one no later beat cuts) is also a <see cref="IsContinuation"/> note in
/// each later beat it spans; <see cref="Continues"/> says the note goes on in a later beat.
/// </summary>
internal sealed record BeatNote(PlacedNote Note, int StringNumber, int Fret, NotePerformance FirstPerformance, NotePerformance TiedPerformance)
{
    public long ChainStart { get; init; }

    public bool IsContinuation { get; init; }

    public bool Continues { get; init; }

    /// <summary>True for a note the edit left alone: it is written again with its old tied parts (<see cref="PlacedNote.Pieces"/>).</summary>
    public bool KeepsParts { get; init; }

    /// <summary>How long the note sounded when it was read; 0 for a note the change made or changed. A note the change only cut short is still as read.</summary>
    public int ReadSoundTicks { get; init; }

    public bool IsAsRead => ReadSoundTicks > 0;
}

/// <summary>A note that sounds on into a beat that starts after it: the note and the beat it started in.</summary>
internal sealed record HeldNote(PlacedNote Note, LayoutBeat Origin);

/// <summary>A beat to write: its written start, the whole written length (cut into tied pieces at bar lines and note values later), and its notes.</summary>
internal sealed class LayoutBeat(long start)
{
    public long Start { get; } = start;

    public int Span { get; set; }

    /// <summary>The tuplet group the beat is written in (null = a plain beat): it takes <see cref="Places"/> places of the group from place <see cref="FirstPlace"/>, and its <see cref="Span"/> is their sounding length.</summary>
    public TupletCell? Cell { get; set; }

    public int FirstPlace { get; set; }

    public int Places { get; set; }

    public long End => Start + Span;

    /// <summary>The notes that start in this beat, in time then pitch order, before their places are chosen.</summary>
    public List<PlacedNote> Placed { get; } = [];

    public List<BeatNote> Notes { get; } = [];

    /// <summary>Notes of earlier beats that no beat cut and that sound on in this beat (written as tied pieces), until their notes are placed.</summary>
    public List<HeldNote> Held { get; } = [];
}

/// <summary>
/// The thinking of <see cref="VoiceLayout.Write"/>, with no change to the song: cuts overlaps, groups the notes into beats on the 64th grid,
/// chooses strings, and says which bars changed. A problem is a plain sentence naming the note.
/// </summary>
internal sealed class LayoutPlanner(Staff staff, IReadOnlyList<BarSpan> bars)
{
    internal const int GridTicks = 60; // a 64th note

    /// <summary>The tuplet groups the change knows it makes, wherever in a bar they start.</summary>
    public IReadOnlyList<TupletCell> AskedCells { get; init; } = [];
    private const int SameStartTicks = 2;
    private const int NoHand = 0;
    private const int LegatoOverlapTicks = 240; // a recorded note played on for no more than a sixteenth after the next one starts is legato, not held
    internal const int OnPlaceTolerance = 2;

    /// <summary>The notes that start together: the first note's start, the 64th they are written on, and the notes.</summary>
    private sealed record StartGroup(long FirstKey, long Slot, List<PlacedNote> Notes);

    private HashSet<PlacedNote> unchangedNotes = [];

    // The unchanged notes by their template, which a cut keeps: how long each sounded when it was read.
    private Dictionary<Note, int> readSoundTicks = new(ReferenceEqualityComparer.Instance);

    // The changed notes that may stay held (by their template), and where a held note must end because a later note needs its string.
    private readonly HashSet<Note> heldChangedNotes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Note, long> forcedEnds = new(ReferenceEqualityComparer.Instance);
    private bool releasedHeldNote;
    private readonly Dictionary<Note, long> heldEnds = new(ReferenceEqualityComparer.Instance);
    private List<StartGroup> cutGroups = [];
    private List<TupletCell> tupletCells = [];

    /// <summary>The grid step in ticks the notes were placed on (0 = none or free), and its tuplet (none for a straight step) (BR-GB5).</summary>
    public int GridStepTicks { get; init; }

    public GridTuplet GridTuplet { get; init; }

    /// <summary>The voice the notes are written into: the notes of the other voices stay in the song as they are.</summary>
    public int VoiceIndex { get; init; }

    public List<PlacedNote> CutNotes { get; private set; } = [];

    public List<LayoutBeat> Beats { get; private set; } = [];

    /// <summary>The tuplet groups of the range that hold a dead slap: one no changed note touches is kept, also without a note.</summary>
    public IReadOnlyCollection<TupletCell> SlapCells { get; init; } = [];

    private long RangeStart => bars[0].Start;

    private long RangeEnd => bars[^1].End;

    /// <summary>
    /// "" when the notes can be written, else the refusal sentence. <paramref name="firstBeat"/> is the first beat of the range (for the hand position before it).
    /// <paramref name="notesAsRead"/> are the notes as they were read: a note still the same keeps its written start (and so its timing offset).
    /// </summary>
    public string Plan(IEnumerable<PlacedNote> notes, Beat? firstBeat, IEnumerable<PlacedNote>? notesAsRead = null)
    {
        unchangedNotes = [.. notesAsRead ?? []];
        readSoundTicks = unchangedNotes.ToDictionary(note => note.Template, note => note.SoundTicks, (IEqualityComparer<Note>)ReferenceEqualityComparer.Instance);
        // A hit of the song that did not change stays as it is written, also when it rings on into the next bar.
        var all = staff.IsPercussion ? notes.Select(note => unchangedNotes.Contains(note) ? note : CutAtBarEnd(note)).ToList() : notes.ToList();
        string problem = CheckNotes(all);
        if (problem.Length > 0)
        {
            return problem;
        }

        tupletCells = FindTupletCells(all);
        forcedEnds.Clear();
        do
        {
            releasedHeldNote = false;
            CutNotes = CutOverlaps(all);
            problem = BuildBeats();
            problem = problem.Length > 0 ? problem : ResolveNotes(firstBeat);
        }
        while (releasedHeldNote);

        if (problem.Length == 0)
        {
            AddHeldNotes();
            AddTupletRests();
        }

        return problem;
    }

    /// <summary>The bars whose notes differ between the notes as read and the notes now (or every bar when asked), in bar order.</summary>
    public List<BarSpan> ChangedBars(IReadOnlyList<PlacedNote> before, bool everyBar)
    {
        if (everyBar)
        {
            return [.. bars];
        }

        var notesBefore = NotesByBar(before);
        var notesNow = NotesByBar(CutNotes);
        return [.. bars.Where((bar, position) => !notesBefore[position].SequenceEqual(notesNow[position]))];
    }

    /// <summary>
    /// The notes that touch each bar (by position in the range), each bar's notes in time, then pitch, then string order; the notes are sorted once, not
    /// once per bar. A note counts in the bars its beat is written in, not where its own timing offset lets it sound (the last string of a slow strum).
    /// </summary>
    private List<PlacedNote>[] NotesByBar(IEnumerable<PlacedNote> notes)
    {
        var byBar = bars.Select(_ => new List<PlacedNote>()).ToArray();
        foreach (var note in notes.OrderBy(note => note.Start).ThenBy(note => note.Pitch).ThenBy(note => note.StringNumber))
        {
            long start = SlotOf(StartKeyOf(note));
            long end = start + note.WrittenTicks;
            for (int position = BarSpan.PositionAt(bars, start); position < bars.Count && bars[position].Start < end; position++)
            {
                if (bars[position].End > start)
                {
                    byBar[position].Add(note);
                }
            }
        }

        return byBar;
    }

    // ----- Checks -----

    /// <summary>"" when the bars that are written have a length the 64th grid fills, else the refusal sentence. The bars only read do not count.</summary>
    public static string CheckBarLengths(IEnumerable<BarSpan> written)
    {
        var odd = written.FirstOrDefault(bar => bar.Length % GridTicks != 0);
        return odd is null ? "" : $"Bar {odd.Index + 1} has a length that notes cannot be written in here.";
    }

    private string CheckNotes(List<PlacedNote> notes)
    {
        foreach (var note in notes)
        {
            if (note.Pitch < MusicLimits.LowestMidiNumber || note.Pitch > MusicLimits.HighestMidiNumber)
            {
                return $"A note must be between {MusicLimits.LowestMidiNumber} and {MusicLimits.HighestMidiNumber}: {note.Pitch} in bar {BarNumberAt(note.Start)} is not.";
            }

            if (note.WrittenTicks < 1 || note.SoundTicks < 1)
            {
                return $"The note {Describe(note)} has no length.";
            }
        }

        return "";
    }

    /// <summary>
    /// A new or changed drum hit is never tied over a bar line: it ends with the bar it is written in (FR-R05, the hit's length does not matter). A hit
    /// that sounds a little early belongs to the bar of its written start, not to the one before.
    /// </summary>
    private PlacedNote CutAtBarEnd(PlacedNote note)
    {
        var bar = note.WrittenStart < bars[0].Start ? null : bars[BarSpan.PositionAt(bars, note.WrittenStart)];
        if (bar is null || (note.WrittenStart + note.WrittenTicks <= bar.End && note.Start + note.SoundTicks <= bar.End))
        {
            return note;
        }

        int writtenRoom = (int)Math.Max(bar.End - note.WrittenStart, 1);
        int soundRoom = (int)Math.Max(bar.End - note.Start, 1);
        return note with { WrittenTicks = Math.Min(note.WrittenTicks, writtenRoom), SoundTicks = Math.Min(note.SoundTicks, soundRoom) };
    }

    // ----- Overlaps -----

    /// <summary>
    /// One voice never holds two overlapping notes, but only a new, drawn onto or lengthened note cuts others (D-overlap): such a note ends where the next
    /// beat starts. A note that did not change, that only changed its pitch or string, that moved or was pasted with others, or that was held in a take, is
    /// cut only by a later beat that holds a note it clashes with (one of its pitch or string), or a note that is new to it and starts where none of its own
    /// written pieces start (the note would sound under it) unless it goes on a chord mate. A tuplet group whose places the note does not end on cuts it
    /// too. Otherwise it is never cut: it is written on as tied pieces in each later beat it spans.
    /// </summary>
    private List<PlacedNote> CutOverlaps(List<PlacedNote> notes)
    {
        var groups = GroupByStart(notes);
        var cuttingGroups = Enumerable.Range(0, groups.Count).Where(index => HasChangedNote(groups[index]) || TupletCellAt(groups[index].Slot) is not null).ToList();
        var allGroups = Enumerable.Range(0, groups.Count).ToList();
        cutGroups = [];
        heldChangedNotes.Clear();
        for (int index = 0; index < groups.Count; index++)
        {
            long nextStart = index + 1 < groups.Count ? groups[index + 1].Slot : long.MaxValue;
            var cutNotes = new List<PlacedNote>();
            foreach (var note in groups[index].Notes)
            {
                bool isUnchanged = unchangedNotes.Contains(note);
                if (!isUnchanged && CanStayHeld(note, nextStart))
                {
                    heldChangedNotes.Add(note.Template);
                }

                var cutting = isUnchanged ? NextCutOf(note, index, groups, cuttingGroups) : CutOfChangedNote(note, index, groups, allGroups);
                long forcedEnd = forcedEnds.GetValueOrDefault(note.Template, long.MaxValue);
                long writtenEnd = Math.Min(cutting?.Slot ?? long.MaxValue, forcedEnd);
                long soundEnd = Math.Min(SoundStartOf(cutting), forcedEnd);
                cutNotes.Add(CutAt(note, StartKeyOf(note), writtenEnd, soundEnd));
            }

            cutGroups.Add(groups[index] with { Notes = cutNotes });
        }

        return [.. cutGroups.SelectMany(group => group.Notes)];
    }

    /// <summary>The group a changed note ends at: the next one, unless the note may stay held over it; null when nothing cuts it.</summary>
    private StartGroup? CutOfChangedNote(PlacedNote note, int index, List<StartGroup> groups, List<int> allGroups)
    {
        var next = index + 1 < groups.Count ? groups[index + 1] : null;
        return CanStayHeld(note, next?.Slot ?? long.MaxValue) ? NextCutOf(note, index, groups, allGroups) : next;
    }

    /// <summary>
    /// The notes with the changed ones ending where <see cref="CutOverlaps"/> will end them, at the written start of the note that cuts them. Asked
    /// before the tuplet groups are known, so that a note made longer than its room does not take the group behind it apart (R18-X08-001).
    /// </summary>
    private List<PlacedNote> WithTheirRealEnds(List<PlacedNote> notes)
    {
        var groups = GroupByStart(notes);
        var allGroups = Enumerable.Range(0, groups.Count).ToList();
        var ended = new List<PlacedNote>();
        for (int index = 0; index < groups.Count; index++)
        {
            foreach (var note in groups[index].Notes)
            {
                var cutting = unchangedNotes.Contains(note) ? null : CutOfChangedNote(note, index, groups, allGroups);
                ended.Add(cutting is null ? note : CutAt(note, StartKeyOf(note), cutting.FirstKey, SoundStartOf(cutting)));
            }
        }

        return ended;
    }

    private bool HasChangedNote(StartGroup group) => group.Notes.Any(note => !unchangedNotes.Contains(note));

    /// <summary>True for a changed note that may be written past the next beat. A drum hit is never tied, so nothing is held on a drum staff.</summary>
    private bool CanStayHeld(PlacedNote note, long nextStart)
    {
        if (staff.IsPercussion)
        {
            return false;
        }

        if (note.PlayedEnd is { } playedEnd)
        {
            return nextStart != long.MaxValue && playedEnd - nextStart > LegatoOverlapTicks;
        }

        return KeptItsTime(note) || ShiftOf(note) is not null;
    }

    /// <summary>True for a changed note that starts where it did and reaches no further (only its pitch or string changed, or it was shortened or joined).</summary>
    private bool KeptItsTime(PlacedNote note) =>
        !staff.IsPercussion
        && (note.MayStayHeld || (note.Source is { } source && note.WrittenStart == source.WrittenStart && note.WrittenTicks <= source.WrittenTicks));

    /// <summary>How far a note moved with its length kept, so notes moved together have the same value; pasted notes share one of their own; null for any other note.</summary>
    private long? ShiftOf(PlacedNote note)
    {
        if (staff.IsPercussion)
        {
            return null;
        }

        if (note.IsPasted)
        {
            return long.MaxValue;
        }

        return note.Source is { } source && note.WrittenTicks == source.WrittenTicks ? note.WrittenStart - source.WrittenStart : null;
    }

    /// <summary>True when the other note is new to the held note: it was not there before, or did not move or play along with it.</summary>
    private bool IsNewTo(PlacedNote other, PlacedNote held)
    {
        if (unchangedNotes.Contains(held) || KeptItsTime(held))
        {
            return !unchangedNotes.Contains(other) && !KeptItsTime(other);
        }

        return held.PlayedEnd is not null ? other.PlayedEnd is null : ShiftOf(other) != ShiftOf(held);
    }

    /// <summary>The first later group of <paramref name="cuttingGroups"/> that cuts the held note; null when none does.</summary>
    private StartGroup? NextCutOf(PlacedNote note, int index, List<StartGroup> groups, List<int> cuttingGroups)
    {
        int found = cuttingGroups.BinarySearch(index);
        long noteEnd = SlotOf(StartKeyOf(note) + Math.Max(note.WrittenTicks, note.SoundTicks));
        for (int position = found >= 0 ? found + 1 : ~found; position < cuttingGroups.Count; position++)
        {
            var group = groups[cuttingGroups[position]];
            if (group.Slot >= noteEnd)
            {
                break;
            }

            if (CutsHeldNote(note, groups[index], group))
            {
                return group;
            }
        }

        return null;
    }

    /// <summary>
    /// A group cuts a held note when it is in a tuplet the note does not fit, or holds a note of the same pitch (or the same string), or a new note that starts in the
    /// middle of the note and is not the next piece of a chord mate. A new note on another pitch and string that starts at one of the note's pieces, or at a beat
    /// the note was held over, lets it go on.
    /// A group that holds the next piece of a changed note that began with this note (the cut of one note of a chord) lets it go on too, as tied pieces
    /// across the new beat, so cutting one note of a chord keeps the others held.
    /// </summary>
    private bool CutsHeldNote(PlacedNote note, StartGroup noteGroup, StartGroup group)
    {
        if (TupletCellAt(group.Slot) is { } cell && !SitsOnPlaces(note, cell))
        {
            return true;
        }

        bool isUnchanged = unchangedNotes.Contains(note);
        bool clashes = group.Notes.Any(other => (!isUnchanged || !unchangedNotes.Contains(other))
            && (other.Pitch == note.Pitch || (note.StringNumber is not null && other.StringNumber == note.StringNumber)));
        // Past its written end a note is only heard (let ring on): nothing but a note of its pitch or string stops that.
        if (clashes || group.Slot >= EndSlotOf(note) || !group.Notes.Any(other => IsNewTo(other, note)))
        {
            return clashes;
        }

        // Only a note that stays where it was goes on under a new note at one of its own tied pieces, or at a beat it was held over.
        bool staysPut = isUnchanged || KeptItsTime(note);
        bool startsAtOldPlace = staysPut && StartsAtOldPlace(note, group.Slot);
        return !startsAtOldPlace && !ContinuesChordMate(note, noteGroup, group);
    }

    private bool StartsAtOldPlace(PlacedNote note, long slot) =>
        (note.Pieces ?? []).Select(piece => piece.RelativeStart).Concat(note.GapStarts ?? [])
            .Any(start => SlotOf(note.WrittenStart + start) == slot);

    /// <summary>
    /// True when a changed note of the group is the next piece (same pitch) of a changed note that started with the held note and ends where the group starts.
    /// Notes that start with the held note (the same start key) are always in its own group, so only that group is looked at, not every earlier one.
    /// </summary>
    private bool ContinuesChordMate(PlacedNote held, StartGroup heldGroup, StartGroup group) =>
        heldGroup.Slot < group.Slot
        && group.Notes.Where(next => !unchangedNotes.Contains(next)).Any(next => heldGroup.Notes
            .Any(mate => !unchangedNotes.Contains(mate) && mate.Pitch == next.Pitch && StartKeyOf(mate) == StartKeyOf(held)
                && EndSlotOf(mate) == group.Slot));

    /// <summary>When the first note of the group is heard: a moved or humanized note sounds beside its written place. Never, without a group.</summary>
    private static long SoundStartOf(StartGroup? group) => group?.Notes.Min(note => note.Start) ?? long.MaxValue;

    /// <summary>
    /// Cuts the note at the next beat: the written length counts from the written start to the next written place (<paramref name="nextPlace"/>),
    /// the sound from the exact start to where the next note is heard (<paramref name="nextSound"/>). A note whose marks decide how long it sounds is
    /// only cut as written: an exact length would win over its palm mute, dead note, staccato or let ring.
    /// </summary>
    private static PlacedNote CutAt(PlacedNote note, long writtenStart, long nextPlace, long nextSound)
    {
        long writtenRoom = Math.Max(nextPlace - writtenStart, 1);
        if (note.SoundTicks == note.WrittenTicks && NoteLength.SoundsByItsMarks(note.Template))
        {
            int ticks = (int)Math.Min(note.WrittenTicks, writtenRoom);
            return ticks == note.WrittenTicks ? note : note with { WrittenTicks = ticks, SoundTicks = ticks };
        }

        long soundRoom = Math.Max(nextSound - note.Start, 1);
        if (writtenRoom >= note.WrittenTicks && soundRoom >= note.SoundTicks)
        {
            return note;
        }

        return note with { WrittenTicks = (int)Math.Min(note.WrittenTicks, writtenRoom), SoundTicks = (int)Math.Min(note.SoundTicks, soundRoom) };
    }

    /// <summary>
    /// Notes whose starts differ from the first of their group by at most two ticks start together (a chord), and so do notes written on the
    /// same 64th. A note counts at its written start (its start without its own timing offset), so a strummed chord stays one beat.
    /// </summary>
    private List<StartGroup> GroupByStart(IEnumerable<PlacedNote> notes)
    {
        var groups = new List<StartGroup>();
        foreach (var note in notes.OrderBy(StartKeyOf).ThenBy(note => note.Pitch))
        {
            long key = StartKeyOf(note);
            bool joinsLast = groups.Count > 0 && (key - groups[^1].FirstKey <= SameStartTicks || SlotOf(key) == groups[^1].Slot);
            if (joinsLast)
            {
                groups[^1].Notes.Add(note);
                continue;
            }

            groups.Add(new StartGroup(key, SlotOf(key), [note]));
        }

        return groups;
    }

    /// <summary>Where the note is written: its start without its own timing offset, so a strummed chord stays one beat.</summary>
    private static long StartKeyOf(PlacedNote note) => note.WrittenStart;

    // ----- Beats -----

    /// <summary>
    /// The nearest 64th from the start of the bar that holds the tick, at most that bar's end: after a pickup of an odd length the next bars still start
    /// on their bar line. A tick before or past the range counts from the nearest bar's start and keeps its distance.
    /// </summary>
    private long OnGrid(long tick)
    {
        var bar = bars[BarSpan.PositionAt(bars, tick)];
        long place = bar.Start + (long)Math.Floor((tick - bar.Start) / (double)GridTicks + 0.5) * GridTicks;
        return tick < bar.End ? Math.Min(place, bar.End) : place;
    }

    /// <summary>Where a beat starting at this start key is written: on the nearest place inside a tuplet group, else on the nearest 64th.</summary>
    private long SlotOf(long key) => TupletCellAt(key) is { } cell ? cell.PlaceStart(cell.PlaceAt(key)) : OnGrid(key);

    private TupletCell? TupletCellAt(long tick) => tupletCells.FirstOrDefault(cell => tick >= cell.Start && tick < cell.End);

    /// <summary>Where the written note ends: on a place when it ends inside a tuplet group, else on the nearest 64th.</summary>
    private long EndSlotOf(PlacedNote note) => SlotOf(StartKeyOf(note) + note.WrittenTicks);

    /// <summary>The start of the first tuplet group after the tick (the longest tick when there is none): a plain beat ends there at the latest.</summary>
    private long NextCellStart(long tick) => tupletCells.Where(cell => cell.Start > tick).Select(cell => cell.Start).DefaultIfEmpty(long.MaxValue).Min();

    private string BuildBeats()
    {
        Beats = [];
        foreach (var group in cutGroups)
        {
            long start = group.Slot;
            if (start < RangeStart || start >= RangeEnd)
            {
                return $"The note {Describe(group.Notes[0])} starts outside bars {bars[0].Index + 1} to {bars[^1].Index + 1}, so it cannot be written there.";
            }

            Beats.Add(new LayoutBeat(start));
            Beats[^1].Placed.AddRange(group.Notes);
        }

        string problem = SetSpans();
        return problem.Length > 0 ? problem : CarryHeldNotes();
    }

    /// <summary>A beat lasts to the next beat or to the end of its longest note (to a 64th), whichever comes first; at least a 64th.</summary>
    private string SetSpans()
    {
        // The ends of the notes that sound on past their own beat, the earliest first.
        var heldNoteEnds = new PriorityQueue<long, long>();
        for (int index = 0; index < Beats.Count; index++)
        {
            var beat = Beats[index];
            long nextStart = index + 1 < Beats.Count ? Beats[index + 1].Start : long.MaxValue;
            if (TupletCellAt(beat.Start) is { } cell)
            {
                SetTupletSpan(beat, nextStart, cell);
                RememberHeldEnds(beat, heldNoteEnds);
                continue;
            }

            // A note held in from before ends the beat where it ends, or it would be written as long as this beat.
            long beatEnd = Math.Min(Math.Min(BeatEndOf(beat), NextCellStart(beat.Start)), FirstHeldEndAfter(beat.Start, heldNoteEnds));
            beat.Span = (int)Math.Max(GridTicks, Math.Min(nextStart, beatEnd) - beat.Start);
            if (beat.End > RangeEnd)
            {
                return $"The note {Describe(beat.Placed[0])} lasts past bar {bars[^1].Index + 1}, so it cannot be written there: make it shorter.";
            }

            RememberHeldEnds(beat, heldNoteEnds);
        }

        return "";
    }

    private void RememberHeldEnds(LayoutBeat beat, PriorityQueue<long, long> ends)
    {
        foreach (long end in beat.Placed.Select(EndSlotOf).Where(end => end > beat.End))
        {
            ends.Enqueue(end, end);
        }
    }

    /// <summary>The first remembered end after the start; the ends up to it are done with, because later beats start later.</summary>
    private static long FirstHeldEndAfter(long start, PriorityQueue<long, long> ends)
    {
        while (ends.Count > 0 && ends.Peek() <= start)
        {
            ends.Dequeue();
        }

        return ends.Count > 0 ? ends.Peek() : long.MaxValue;
    }

    /// <summary>
    /// Where the notes of the beat end it: at its shortest unchanged or held note (a longer one is held on in the beats after), but never before the end of
    /// another changed note, whose length the caller chose; a beat of such notes only lasts to its longest.
    /// </summary>
    private long BeatEndOf(LayoutBeat beat)
    {
        bool hasUnchanged = beat.Placed.Any(unchangedNotes.Contains);
        var unchanged = beat.Placed.Where(note => unchangedNotes.Contains(note) || IsHeldInBeat(note, hasUnchanged)).ToList();
        var changed = beat.Placed.Except(unchanged).ToList();
        long shortestUnchanged = unchanged.Count > 0 ? unchanged.Min(EndSlotOf) : long.MinValue;
        long longestChanged = changed.Count > 0 ? changed.Max(EndSlotOf) : long.MinValue;
        return Math.Max(shortestUnchanged, longestChanged);
    }

    /// <summary>A held changed note counts like an unchanged one; a note moved onto an unchanged one of the same start still becomes part of its chord.</summary>
    private bool IsHeldInBeat(PlacedNote note, bool beatHasUnchanged)
    {
        if (!heldChangedNotes.Contains(note.Template))
        {
            return false;
        }

        long? shift = ShiftOf(note);
        // Joined notes of one strummed chord end a few ticks apart, so among themselves the longest still decides.
        return note.PlayedEnd is not null || shift == 0 || (note.MayStayHeld ? beatHasUnchanged : shift is not null && !beatHasUnchanged);
    }

    // ----- Held notes -----

    /// <summary>
    /// A note no later beat cut can reach past the end of its own beat: it goes on in every later beat it spans, and where no beat starts it gets a
    /// beat of its own that holds it (written as tied pieces). The shortest notes come first, so a beat made for one is long enough for the next.
    /// </summary>
    private string CarryHeldNotes()
    {
        heldEnds.Clear();
        var held = new List<(LayoutBeat Origin, PlacedNote Note, long End)>();
        foreach (var beat in Beats)
        {
            held.AddRange(beat.Placed.Select(note => (beat, note, EndSlotOf(note))).Where(entry => entry.Item3 > beat.End));
        }

        foreach (var (origin, note, end) in held.OrderBy(entry => entry.End))
        {
            if (end > RangeEnd)
            {
                return $"The note {Describe(note)} lasts past bar {bars[^1].Index + 1}, so it cannot be written there: make it shorter.";
            }

            heldEnds[note.Template] = CarryAcross(origin, note, end);
        }

        return "";
    }

    /// <summary>Puts the note into each beat from the end of its own beat to <paramref name="end"/>; returns where its last piece ends.</summary>
    private long CarryAcross(LayoutBeat origin, PlacedNote note, long end)
    {
        long cursor = origin.End;
        while (cursor < end)
        {
            int index = Beats.FindIndex(beat => beat.Start >= cursor);
            var next = index < 0 ? null : Beats[index];
            if (next is null || next.Start != cursor)
            {
                long gapEnd = Math.Min(end, next?.Start ?? end);
                next = HoldingBeat(cursor, gapEnd);
                Beats.Insert(index < 0 ? Beats.Count : index, next);
            }

            next.Held.Add(new HeldNote(note, origin));
            cursor = next.End;
        }

        return cursor;
    }

    /// <summary>A beat without notes of its own that only holds earlier ones: whole places inside a tuplet group, else plain up to the next group.</summary>
    private LayoutBeat HoldingBeat(long start, long wantedEnd)
    {
        var beat = new LayoutBeat(start);
        if (TupletCellAt(start) is { } cell)
        {
            SetPlaces(beat, cell, wantedEnd);
        }
        else
        {
            beat.Span = (int)(Math.Min(wantedEnd, NextCellStart(start)) - start);
        }

        return beat;
    }

    /// <summary>Gives each beat a tied piece of every note it holds, after the places of the notes are chosen.</summary>
    private void AddHeldNotes()
    {
        foreach (var beat in Beats.Where(beat => beat.Held.Count > 0))
        {
            foreach (var held in beat.Held)
            {
                var origin = held.Origin.Notes.FindIndex(entry => ReferenceEquals(entry.Note.Template, held.Note.Template));
                var placed = held.Origin.Notes[origin];
                held.Origin.Notes[origin] = placed with { Continues = true };
                bool goesOn = heldEnds[held.Note.Template] > beat.End;
                beat.Notes.Add(placed with { IsContinuation = true, Continues = goesOn, FirstPerformance = placed.TiedPerformance });
            }

            beat.Notes.Sort((first, second) => first.Note.Pitch.CompareTo(second.Note.Pitch));
        }
    }

    // ----- Tuplets (BR-GB5) -----

    /// <summary>
    /// The tuplet groups the notes are written in: the groups of notes that still sit in a group they were read from, and the groups of the grid's tuplet that
    /// the notes fill. Groups never overlap: a note that is not in a group and touches it (a note moved or resized to another grid) takes the group's notes
    /// out of their group, so the notes follow the grid they were last placed on.
    /// </summary>
    private List<TupletCell> FindTupletCells(List<PlacedNote> notes)
    {
        var cells = KeptCells(WithTheirRealEnds(notes), SlapCells);
        AddAskedCells(notes, cells);
        cells.AddRange(GridCells(notes, cells));
        return [.. cells.OrderBy(cell => cell.Start)];
    }

    /// <summary>Adds the groups the caller asks for (Chop notes knows where each begins) that lie inside one bar, overlap no other group and are filled.</summary>
    private void AddAskedCells(List<PlacedNote> notes, List<TupletCell> cells)
    {
        if (AskedCells.Count == 0)
        {
            return;
        }

        var keyed = new KeyedNotes(notes.Select(note => (Note: note, Key: StartKeyOf(note))).OrderBy(entry => entry.Key).ToList());
        foreach (var cell in AskedCells)
        {
            var bar = bars[BarSpan.PositionAt(bars, cell.Start)];
            bool isInsideTheBar = cell.Start >= bar.Start && cell.End <= bar.End;
            bool overlaps = cells.Any(other => other.Start < cell.End && other.End > cell.Start);
            if (isInsideTheBar && !overlaps && NotesFillExactly(cell, keyed))
            {
                cells.Add(cell);
            }
        }
    }

    /// <summary>The tuplet groups the note was read from: that of its first beat and those of its tied pieces.</summary>
    private static IEnumerable<TupletCell> CellsReadFor(PlacedNote note) =>
        (note.Pieces ?? []).Select(piece => piece.Cell).Append(note.Cell).OfType<TupletCell>().Distinct();

    /// <summary>
    /// True when the note still sits in a group it was read from: it lies on whole places inside it (a note that only changed pitch, or moved to another
    /// place of its group, does), or it enters or leaves the group by a tie and every piece it had in the group is still on its places.
    /// </summary>
    private static bool StaysInCell(PlacedNote note, TupletCell cell)
    {
        if (note.Cell == cell && cell.Holds(StartKeyOf(note), note.WrittenTicks))
        {
            return true;
        }

        var inCell = (note.Pieces ?? []).Where(piece => piece.Cell == cell).ToList();
        bool piecesOnPlaces = inCell.Count > 0 && inCell.All(piece => cell.Holds(StartKeyOf(note) + piece.RelativeStart, piece.SoundingTicks));
        // The note covers no more of the group than those pieces: it was not moved or lengthened over other places.
        return piecesOnPlaces && Math.Abs(TicksInside(note, cell) - inCell.Sum(piece => piece.SoundingTicks)) <= OnPlaceTolerance;
    }

    private static long TicksInside(PlacedNote note, TupletCell cell) =>
        Math.Min(StartKeyOf(note) + note.WrittenTicks, cell.End) - Math.Max(StartKeyOf(note), cell.Start);

    /// <summary>True when the part of the note inside the group starts on a place and lasts whole places, so it can be written there.</summary>
    private static bool SitsOnPlaces(PlacedNote note, TupletCell cell)
    {
        long from = Math.Max(StartKeyOf(note), cell.Start);
        long ticks = TicksInside(note, cell);
        return ticks <= 0 || cell.Holds(from, ticks);
    }

    /// <summary>True when a note starts or ends inside the group. A note that only passes through needs no tuplet (and one value alone could not show it).</summary>
    private static bool IsDivided(TupletCell cell, List<PlacedNote> notes)
    {
        bool IsInside(long tick) => tick > cell.Start + OnPlaceTolerance && tick < cell.End - OnPlaceTolerance;
        return notes.Any(note => IsInside(StartKeyOf(note)) || IsInside(StartKeyOf(note) + note.WrittenTicks));
    }

    /// <summary>
    /// The groups the notes were read from that they still sit in, and the groups with a dead slap, without the groups another note touches or
    /// that overlap an earlier group.
    /// </summary>
    private static List<TupletCell> KeptCells(List<PlacedNote> notes, IReadOnlyCollection<TupletCell> slapCells)
    {
        var kept = new List<TupletCell>();
        var candidates = notes.SelectMany(note => CellsReadFor(note).Where(cell => StaysInCell(note, cell))).Concat(slapCells).Distinct().OrderBy(cell => cell.Start);
        foreach (var cell in candidates)
        {
            bool isTouched = notes.Any(note => !StaysInCell(note, cell) && StartKeyOf(note) < cell.End && StartKeyOf(note) + note.WrittenTicks > cell.Start);
            bool overlaps = kept.Count > 0 && kept[^1].End > cell.Start;
            if (!isTouched && !overlaps && (slapCells.Contains(cell) || IsDivided(cell, notes)))
            {
                kept.Add(cell);
            }
        }

        return kept;
    }

    /// <summary>The grid's tuplet can be written when its place is a plain note value (no dot) and the step is at least a tick.</summary>
    private bool GridTupletIsWritable(int placeTicks) =>
        !GridTuplet.IsNone && GridStepTicks > 0 && MeterGrid.LengthOf(placeTicks) is { Dots: 0 } && placeTicks * GridTuplet.InTimeOf >= GridTuplet.Notes;

    /// <summary>The groups of the grid's tuplet (counted from their bar's start, inside the bar) that the notes fill, not overlapping the groups already kept.</summary>
    private List<TupletCell> GridCells(List<PlacedNote> notes, List<TupletCell> kept)
    {
        var cells = new List<TupletCell>();
        int placeTicks = GridTuplet.PlaceTicksOf(GridStepTicks);
        if (!GridTupletIsWritable(placeTicks))
        {
            return cells;
        }

        int cellLength = GridTuplet.InTimeOf * placeTicks;
        var keyed = new KeyedNotes(notes.Select(note => (Note: note, Key: StartKeyOf(note))).OrderBy(entry => entry.Key).ToList());
        foreach (var bar in bars)
        {
            // The groups of a pickup bar are counted from where its full bar would start, and only those wholly inside it are taken.
            long origin = bar.Start - (long)Math.Round(TupletTime.MissingBeforeBar(bar.Master));
            for (long start = origin; start + cellLength <= bar.End; start += cellLength)
            {
                if (start < bar.Start)
                {
                    continue;
                }

                var cell = new TupletCell(start, GridTuplet.Notes, GridTuplet.InTimeOf, placeTicks);
                bool overlapsKept = kept.Any(other => other.Start < cell.End && other.End > cell.Start);
                if (!overlapsKept && NotesFillExactly(cell, keyed))
                {
                    cells.Add(cell);
                }
            }
        }

        return cells;
    }

    /// <summary>The notes in start order with their start keys, and the latest end of the notes before each one, so a stretch looks at only its own notes.</summary>
    private sealed class KeyedNotes
    {
        private readonly List<(PlacedNote Note, long Key)> entries;
        private readonly long[] latestEndBefore;

        public KeyedNotes(List<(PlacedNote Note, long Key)> sorted)
        {
            entries = sorted;
            latestEndBefore = new long[sorted.Count + 1];
            latestEndBefore[0] = long.MinValue;
            for (int index = 0; index < sorted.Count; index++)
            {
                latestEndBefore[index + 1] = Math.Max(latestEndBefore[index], sorted[index].Key + sorted[index].Note.WrittenTicks);
            }
        }

        /// <summary>The position of the first note whose key is at or after the tick.</summary>
        public int FirstAtOrAfter(long key)
        {
            int low = 0;
            int high = entries.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (entries[middle].Key < key)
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

        public (PlacedNote Note, long Key) this[int position] => entries[position];

        public int Count => entries.Count;

        public long LatestEndBefore(int position) => latestEndBefore[position];
    }

    /// <summary>
    /// A stretch is a tuplet when a note starts on one of its places after the first, or a note has a length of whole places no plain or dotted note shows
    /// (one triplet eighth alone, written with rests in the other places); every note starting in it starts on a place, no note from before
    /// runs into it unless a note starts at its first place (that note cuts it), and the last note of the stretch does not run past its end.
    /// </summary>
    private static bool NotesFillExactly(TupletCell cell, KeyedNotes keyed)
    {
        int firstInside = keyed.FirstAtOrAfter(cell.Start);
        int firstAfter = keyed.FirstAtOrAfter(cell.End);
        var inside = Enumerable.Range(firstInside, firstAfter - firstInside).Select(position => keyed[position]).ToList();
        bool onPlaces = inside.All(entry => cell.IsOnPlace(entry.Key));
        bool usesLaterPlace = inside.Any(entry => cell.PlaceAt(entry.Key) > 0);
        bool hasTupletLength = inside.Any(entry => cell.PlacesOf(entry.Note.WrittenTicks) is > 0 and var places && places < cell.Notes && MeterGrid.LengthOf(entry.Note.WrittenTicks) is null);
        if (!onPlaces || !(usesLaterPlace || hasTupletLength))
        {
            return false;
        }

        bool startsAtFirstPlace = inside.Any(entry => cell.PlaceAt(entry.Key) == 0);
        bool runsIn = keyed.LatestEndBefore(firstInside) > cell.Start + OnPlaceTolerance;
        if (runsIn && !startsAtFirstPlace)
        {
            return false;
        }

        long lastKey = inside.Max(entry => entry.Key);
        long lastEnd = inside.Where(entry => entry.Key == lastKey).Max(entry => entry.Key + entry.Note.WrittenTicks);
        long nextKey = firstAfter < keyed.Count ? keyed[firstAfter].Key : long.MaxValue;
        return Math.Min(lastEnd, nextKey) <= cell.End + OnPlaceTolerance;
    }

    /// <summary>A beat in a tuplet lasts whole places, to the next beat or to where its notes end it (to a place), and never past the group.</summary>
    private void SetTupletSpan(LayoutBeat beat, long nextStart, TupletCell cell) =>
        SetPlaces(beat, cell, Math.Min(Math.Min(nextStart, cell.End), BeatEndOf(beat)));

    private static void SetPlaces(LayoutBeat beat, TupletCell cell, long wantedEnd)
    {
        int first = cell.PlaceAt(beat.Start);
        int end = Math.Clamp(cell.PlaceAt(wantedEnd), first + 1, cell.Places);
        beat.Cell = cell;
        beat.FirstPlace = first;
        beat.Places = end - first;
        beat.Span = (int)(cell.PlaceStart(end) - cell.PlaceStart(first));
    }

    /// <summary>The places of a tuplet group that no note holds become tuplet rests, so the group is whole.</summary>
    private void AddTupletRests()
    {
        var rests = new List<LayoutBeat>();
        foreach (var cell in tupletCells)
        {
            int cursor = 0;
            var inCell = Beats.Where(beat => beat.Cell == cell).OrderBy(beat => beat.FirstPlace).ToList();
            foreach (var beat in inCell)
            {
                AddTupletRest(rests, cell, cursor, beat.FirstPlace);
                cursor = beat.FirstPlace + beat.Places;
            }

            AddTupletRest(rests, cell, cursor, cell.Places);
        }

        Beats = [.. Beats.Concat(rests).OrderBy(beat => beat.Start)];
    }

    private static void AddTupletRest(List<LayoutBeat> rests, TupletCell cell, int fromPlace, int toPlace)
    {
        if (toPlace > fromPlace)
        {
            rests.Add(new LayoutBeat(cell.PlaceStart(fromPlace))
            {
                Span = (int)(cell.PlaceStart(toPlace) - cell.PlaceStart(fromPlace)),
                Cell = cell,
                FirstPlace = fromPlace,
                Places = toPlace - fromPlace,
            });
        }
    }

    // ----- Places and MIDI values -----

    private string ResolveNotes(Beat? firstBeat)
    {
        bool needsHand = staff.IsStringed && CutNotes.Any(note => note.StringNumber is null);
        int hand = needsHand && firstBeat is not null ? StaffPitch.HandPositionBefore(firstBeat) : NoHand;
        foreach (var beat in Beats)
        {
            string problem = staff.IsStringed ? ResolveStringed(beat, hand) : ResolveUnstringed(beat);
            if (problem.Length > 0)
            {
                return problem;
            }

            hand = beat.Notes.Count > 0 ? HandAfter(beat, hand) : hand;
        }

        return "";
    }

    private int HandAfter(LayoutBeat beat, int before)
    {
        if (!staff.IsStringed)
        {
            return before;
        }

        var places = beat.Notes.Select(note => new FretPlace(StaffPitch.Label(staff, note.StringNumber), note.Fret));
        return TabPlanner.HandPositionAfter(places, before);
    }

    private string ResolveStringed(LayoutBeat beat, int hand)
    {
        int count = beat.Placed.Count;
        var strings = new int?[count];
        var frets = new int[count];
        // The sounding notes choose first: a muted note has no pitch, so it can give up its string.
        string problem = UseGivenStrings(beat, strings, frets, muted: false);
        if (problem.Length > 0)
        {
            return problem;
        }

        LeaveTakenStrings(beat, strings);
        string clash = FindSharedString(beat, strings);
        problem = clash.Length > 0 ? "" : UseGivenStrings(beat, strings, frets, muted: true);
        if (problem.Length > 0)
        {
            return problem;
        }

        if (clash.Length == 0 && ReleaseHeld(beat, number => number is not null && strings.Contains(number)))
        {
            clash = "A held note is on a string that a later note needs.";
        }

        string chosen = clash.Length > 0 ? clash : ChooseFreeStrings(beat, strings, frets, hand);
        chosen = chosen.Length > 0 ? chosen : PlaceMutedNotes(beat, strings, frets);
        return chosen.Length > 0 ? chosen : AddBeatNotes(beat, strings, frets);
    }

    private static bool IsMuted(PlacedNote note) => note.Template.IsDead && note.StringNumber is not null;

    /// <summary>The given strings of the sounding or of the muted notes; a muted note whose string is taken is left for <see cref="PlaceMutedNotes"/>.</summary>
    private string UseGivenStrings(LayoutBeat beat, int?[] strings, int[] frets, bool muted)
    {
        for (int index = 0; index < strings.Length; index++)
        {
            var note = beat.Placed[index];
            if (IsMuted(note) != muted || (muted && strings.Contains(note.StringNumber)))
            {
                continue;
            }

            string problem = UseGivenString(note, index, strings, frets);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    /// <summary>
    /// A moved, copied or pasted note keeps its own string when no other note of the beat has it; else it lets it go, and the fret choice gives it
    /// another one. A harmonic stays, because its sign depends on the string, and so does a note that lands on the same note (that pitch on that
    /// string): both are refused as a shared string.
    /// </summary>
    private static void LeaveTakenStrings(LayoutBeat beat, int?[] strings)
    {
        var mayLeave = Enumerable.Range(0, strings.Length).Where(index => strings[index] is not null && MayLeaveString(beat.Placed[index])).ToList();
        var taken = Enumerable.Range(0, strings.Length).Except(mayLeave)
            .Where(index => strings[index] is not null)
            .Select(index => (String: strings[index]!.Value, beat.Placed[index].Pitch))
            .ToList();
        // A muted note that stays where it was has its string too, though it is only given out after the sounding notes.
        taken.AddRange(beat.Placed.Where(note => IsMuted(note) && !note.IsStringKept).Select(note => (note.StringNumber!.Value, -1)));

        foreach (int index in mayLeave)
        {
            var place = (String: strings[index]!.Value, beat.Placed[index].Pitch);
            if (taken.Contains(place) || taken.All(other => other.String != place.String))
            {
                taken.Add(place);
                continue;
            }

            strings[index] = null;
        }
    }

    private static bool MayLeaveString(PlacedNote note) => note.IsStringKept && note.Template.HarmonicType == HarmonicType.None;

    /// <summary>A muted note that lost its string goes to the nearest free one, on the open string.</summary>
    private string PlaceMutedNotes(LayoutBeat beat, int?[] strings, int[] frets)
    {
        for (int index = 0; index < strings.Length; index++)
        {
            var note = beat.Placed[index];
            if (strings[index] is not null || !IsMuted(note))
            {
                continue;
            }

            int own = note.StringNumber!.Value;
            var taken = strings.OfType<int>().Concat(HeldStrings(beat)).ToHashSet();
            var free = Enumerable.Range(1, staff.Tuning.Count).Where(number => !taken.Contains(number)).OrderBy(number => Math.Abs(number - own)).ToList();
            if (free.Count == 0)
            {
                return NoStringSentence(note);
            }

            strings[index] = free[0];
            frets[index] = 0;
            beat.Placed[index] = note with { StringNumber = free[0], Pitch = StaffPitch.OpenPitch(staff, free[0]) - (int)staff.TranspositionPitch };
        }

        return "";
    }

    /// <summary>A note that has a string keeps it (and its fret when it did not move); a moved note gets the fret that string needs.</summary>
    private string UseGivenString(PlacedNote note, int index, int?[] strings, int[] frets)
    {
        if (note.StringNumber is not { } stringNumber)
        {
            return "";
        }

        if (stringNumber < 1 || stringNumber > staff.Tuning.Count)
        {
            return $"The note {Describe(note)} is on a string this track does not have.";
        }

        bool staysPut = note.TemplatePitch == note.Pitch && (int)note.Template.String == stringNumber;
        int fret = staysPut ? (int)note.Template.Fret : StaffPitch.FretFor(staff, stringNumber, note.Pitch);
        // A note that stays keeps what the song has, also a fret above the limit; only a moved note must fit.
        if (!staysPut && !StaffPitch.FretFits(staff, fret))
        {
            return $"The note {Describe(note)} cannot be played on string {StaffPitch.Label(staff, stringNumber)}.";
        }

        if (!staysPut && !SecondNoteFits(note, stringNumber))
        {
            return $"The note {Describe(note)} cannot be played on string {StaffPitch.Label(staff, stringNumber)}: the second note of its trill would have no fret there.";
        }

        strings[index] = stringNumber;
        frets[index] = fret;
        return "";
    }

    private string FindSharedString(LayoutBeat beat, int?[] strings)
    {
        var shared = strings.Select((stringNumber, index) => (stringNumber, index))
            .Where(entry => entry.stringNumber is not null)
            .GroupBy(entry => entry.stringNumber)
            .FirstOrDefault(group => group.Count() > 1);
        if (shared is null)
        {
            return "";
        }

        var note = beat.Placed[shared.Last().index];
        return $"Two notes of one chord would be on string {StaffPitch.Label(staff, shared.Key!.Value)} (the note {Describe(note)}): move one to another string.";
    }

    /// <summary>Why a note found no string: out of the strings' reach, or every string that plays it is taken.</summary>
    private string NoStringSentence(PlacedNote note)
    {
        var view = RollStrings.ViewOf(staff);
        string why = view is null ? "" : RollStrings.WhyUnplayable(view, note.Pitch, Describe(note));
        string sentence = why.Length > 0 ? why : $"The note {Describe(note)} cannot be played on a free string of this track.";
        // A piano or strings part that a Guitar Pro file keeps on strings is not played on them: advice about strings would not help there.
        return InstrumentFamilies.PlaysOnStrings(staff.Track) ? $"{sentence} {SkipRules.FixFor(SkipReason.NoPlayablePlace)}" : EnterPlayedKeysCommand.StoredOnStringsSentence(staff.Track, [Describe(note)]);
    }

    /// <summary>The notes without a string get free strings chosen by the fret choice, the hand staying near its place.</summary>
    private string ChooseFreeStrings(LayoutBeat beat, int?[] strings, int[] frets, int hand)
    {
        var freeIndexes = Enumerable.Range(0, strings.Length).Where(index => strings[index] is null && !IsMuted(beat.Placed[index])).ToList();
        if (freeIndexes.Count == 0)
        {
            return "";
        }

        var taken = strings.OfType<int>().Concat(HeldStrings(beat)).ToHashSet();
        var pitches = freeIndexes.Select(index => beat.Placed[index].Pitch).ToList();
        // First without the strings the other voices sound on; when a note then finds none, as if this voice were alone.
        var takenByAll = taken.Concat(OtherVoiceStrings(beat)).ToHashSet();
        bool CanTake(int position, int number) => SecondNoteFits(beat.Placed[freeIndexes[position]], number);
        var chosen = StaffPitch.ChooseStrings(staff, pitches, takenByAll, hand, CanTake);
        chosen = chosen.Contains(null) ? StaffPitch.ChooseStrings(staff, pitches, taken, hand, CanTake) : chosen;
        if (chosen.Contains(null) && GiveUpKeptStrings(beat, strings))
        {
            return ChooseFreeStrings(beat, strings, frets, hand);
        }

        for (int position = 0; position < freeIndexes.Count; position++)
        {
            if (chosen[position] is not { } stringNumber)
            {
                var note = beat.Placed[freeIndexes[position]];
                ReleaseHeld(beat, number => number is { } held && StaffPitch.FretFits(staff, StaffPitch.FretFor(staff, held, note.Pitch)));
                return NoStringSentence(note);
            }

            strings[freeIndexes[position]] = stringNumber;
            frets[freeIndexes[position]] = StaffPitch.FretFor(staff, stringNumber, pitches[position]);
        }

        return "";
    }

    /// <summary>The strings the other voices of the staff sound on while the notes of the beat do.</summary>
    private IEnumerable<int> OtherVoiceStrings(LayoutBeat beat)
    {
        long end = Math.Max(beat.End, beat.Placed.Max(note => note.WrittenStart + note.WrittenTicks));
        return bars.Where(bar => bar.Start < end && beat.Start < bar.End).SelectMany(bar => OtherVoiceStrings(bar, beat.Start, end));
    }

    private IEnumerable<int> OtherVoiceStrings(BarSpan bar, long start, long end)
    {
        var otherVoices = staff.Bars[bar.Index].Voices.Where(voice => (int)voice.Index != VoiceIndex && !voice.IsEmpty);
        var soundingBeats = otherVoices.SelectMany(voice => voice.Beats)
            .Where(other => bar.Start + other.PlaybackStart < end && start < bar.Start + other.PlaybackStart + other.PlaybackDuration);
        return soundingBeats.SelectMany(other => other.Notes).Where(note => !note.IsDead).Select(note => (int)note.String);
    }

    /// <summary>
    /// Frees the strings that copied notes only kept from their old track, and those of muted notes: one of them can be the only one left for another
    /// note (a guitar chord on a ukulele). False when there is none.
    /// </summary>
    private bool GiveUpKeptStrings(LayoutBeat beat, int?[] strings)
    {
        var kept = Enumerable.Range(0, strings.Length).Where(index => strings[index] is not null && MayGiveUpString(beat.Placed[index])).ToList();
        kept.ForEach(index => strings[index] = null);
        return kept.Count > 0;
    }

    /// <summary>A harmonic that stays on its own track keeps its string, because its sign depends on it; on another track the chord comes first.</summary>
    private bool MayGiveUpString(PlacedNote note)
    {
        if (IsMuted(note))
        {
            return true;
        }

        bool isFromAnotherTrack = note.IsPasted && !ReferenceEquals(note.CopiedFrom?.Source?.Beat.Voice.Bar.Staff, staff);
        return note.IsStringKept && (isFromAnotherTrack || note.Template.HarmonicType == HarmonicType.None);
    }

    /// <summary>The second note of a trill is a pitch of its own that moves with the note: it needs a fret on the note's string too.</summary>
    private bool SecondNoteFits(PlacedNote note, int stringNumber)
    {
        if (!note.Template.IsTrill)
        {
            return true;
        }

        int second = (int)note.Template.TrillValue + note.Pitch - (note.TemplatePitch ?? note.Pitch);
        return StaffPitch.FretFits(staff, second - StaffPitch.OpenPitch(staff, stringNumber));
    }

    /// <summary>The strings of the notes held on into the beat (they sound there, so no other note of the beat may take their strings).</summary>
    private static IEnumerable<int> HeldStrings(LayoutBeat beat) => beat.Held.Select(HeldStringOf).OfType<int>();

    private static int? HeldStringOf(HeldNote held) =>
        held.Origin.Notes.FirstOrDefault(entry => ReferenceEquals(entry.Note.Template, held.Note.Template))?.StringNumber;

    /// <summary>Ends the first note held into the beat whose string is needed where the beat starts, so the notes are laid out again; false when none is.</summary>
    private bool ReleaseHeld(LayoutBeat beat, Func<int?, bool> isNeeded)
    {
        var blocking = beat.Held.FirstOrDefault(held => isNeeded(HeldStringOf(held)));
        if (blocking is null)
        {
            return false;
        }

        forcedEnds[blocking.Note.Template] = beat.Start;
        releasedHeldNote = true;
        return true;
    }

    private string AddBeatNotes(LayoutBeat beat, int?[] strings, int[] frets)
    {
        for (int index = 0; index < strings.Length; index++)
        {
            var resolved = beat.Placed[index] with { StringNumber = strings[index] };
            string problem = AddBeatNote(beat, resolved, strings[index]!.Value, frets[index]);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    /// <summary>A track without strings: the note is written from its pitch; a change never puts two notes of one pitch into a beat.</summary>
    private string ResolveUnstringed(LayoutBeat beat)
    {
        var shared = beat.Placed.GroupBy(note => note.Pitch).FirstOrDefault(group => group.Count() > 1 && !group.All(StandsAsItDid));
        if (shared is not null)
        {
            return SamePitchSentence(shared.First());
        }

        foreach (var note in beat.Placed)
        {
            bool needsDrum = note.TemplatePitch != note.Pitch || note.CopiedFrom is not null;
            if (needsDrum && staff.IsPercussion && LayoutWriter.DrumPlace(staff, note) < 0)
            {
                return $"The hit {Describe(note)} (drum number {note.Pitch}) is on a drum this track's drum list does not have, so it cannot be written there.";
            }

            string problem = AddBeatNote(beat, note, 0, 0);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    /// <summary>
    /// A note that was in the song on this place: one that did not change, or one only shortened or lengthened where it stands. Two such notes of
    /// one pitch (a kick on two strings) are kept as they are (R6-U05-002).
    /// </summary>
    private bool StandsAsItDid(PlacedNote note) =>
        readSoundTicks.ContainsKey(note.Template) || (note.Source is { } source && source.Pitch == note.Pitch && source.WrittenStart == note.WrittenStart);

    private string SamePitchSentence(PlacedNote note) => staff.IsPercussion
        ? $"Two hits of the same drum would stand in one beat (the hit {Describe(note)}): remove one, or use Remove duplicate notes."
        : $"Two notes of one chord would have the same pitch (the note {Describe(note)}): remove one, or use Remove duplicate notes.";

    /// <summary>Works out the MIDI values of the first piece (offset and own sound length) and of the tied pieces after it, and checks them.</summary>
    private string AddBeatNote(LayoutBeat beat, PlacedNote note, int stringNumber, int fret)
    {
        // The sound length is stored only when it differs from the written chain: the beat's whole length, or to where a held note's last piece ends.
        // A note on a tuplet place is written on the place, so a rounding of a tick or two (a 7:4 place is not whole ticks) is no offset and no own sound length.
        long chainEnd = heldEnds.GetValueOrDefault(note.Template, beat.End);
        int tolerance = beat.Cell is null ? 0 : OnPlaceTolerance;
        int? soundLength = Math.Abs(note.SoundTicks - (chainEnd - beat.Start)) <= tolerance ? null : note.SoundTicks;
        int offset = note.OffsetTicks == 0 && Math.Abs(note.Start - beat.Start) <= tolerance ? 0 : (int)(note.Start - beat.Start);
        var values = NotePerformances.Get(note.Template) ?? new NotePerformance();
        int readTicks = readSoundTicks.GetValueOrDefault(note.Template);
        if (note.SoundTicks < readTicks && values.PitchWheel is { } curve)
        {
            values = values with { PitchWheel = RollCurves.Part(curve, 0, note.SoundTicks) };
        }

        var first = values.WithOffset(offset) with { LengthTicks = soundLength };
        var tied = first with { OffsetTicks = 0, SwingTicks = 0, LengthTicks = null, PitchWheel = null, Keyswitch = null };
        string problem = first.Problem();
        if (problem.Length > 0)
        {
            return $"The note {Describe(note)}: {problem}";
        }

        bool keepsParts = KeepsWrittenParts(beat, note, chainEnd);
        beat.Notes.Add(new BeatNote(note, stringNumber, fret, first, tied) { ChainStart = beat.Start, KeepsParts = keepsParts, ReadSoundTicks = readTicks });
        return "";
    }

    /// <summary>True when the note did not change and was neither cut nor moved here: it still starts and ends where it was read.</summary>
    private bool KeepsWrittenParts(LayoutBeat beat, PlacedNote note, long chainEnd)
    {
        bool isUnchanged = unchangedNotes.Contains(note) && note.Pieces is not null;
        bool staysPut = Math.Abs(beat.Start - note.WrittenStart) <= OnPlaceTolerance && Math.Abs(chainEnd - (note.WrittenStart + note.WrittenTicks)) <= OnPlaceTolerance;
        // A plain part off the 64th grid would leave stretches around it that cannot be written.
        return isUnchanged && staysPut && note.Pieces!.All(part => part.Cell is not null || part.SoundingTicks % GridTicks == 0);
    }

    // ----- Names -----

    private int BarNumberAt(long tick)
    {
        var bar = bars.LastOrDefault(span => span.Start <= tick) ?? bars[0];
        return bar.Index + 1;
    }

    private string Describe(PlacedNote note)
    {
        int barNumber = BarNumberAt(note.Start);
        string name = staff.IsPercussion ? DrumKit.NameOf(note.Pitch) : KeySpelling.NameWithOctave(note.Pitch, staff.Bars[Math.Min(barNumber, staff.Bars.Count) - 1]); // a new bar takes the last key
        return $"{name} in bar {barNumber}";
    }
}
