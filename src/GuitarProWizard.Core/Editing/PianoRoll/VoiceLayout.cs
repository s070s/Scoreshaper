using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The piano roll's view of one voice of one staff: its notes by time and pitch (<see cref="Notes"/>), read from the written beats and written back
/// as beats. The caller changes <see cref="Notes"/> (add, remove, move, resize) and calls <see cref="Write"/>, which lays the notes out again:
/// notes that start together (within two ticks, or on the same 64th) are one beat, and a note that did not change counts at its written start,
/// so a strummed chord keeps its timing offsets; a note ends where the next beat starts, so there is never a second voice; each beat
/// starts on the nearest 64th, keeping the exact start as a timing offset; its length runs to the next beat or its longest note, is cut at bar
/// lines into tied notes and into plain or dotted values (<see cref="LayoutPieces"/>), and the gaps become rests grouped by the bar's meter
/// (<see cref="RestGrouping"/>). On a tuplet grid, a group of its steps is written as that tuplet, with rests in its empty places. Only the bars whose notes changed are written; the beats of the other bars stay as they are, so reading and
/// writing without a change changes nothing. No undo here: the command that uses this takes the <see cref="BeatSnapshot"/>.
/// </summary>
public sealed class VoiceLayout
{
    private readonly int trackIndex;
    private readonly int staffIndex;
    private readonly int voiceIndex;
    private readonly List<PlacedNote> notesAsRead = [];
    // Two equal hits of one beat share their item, so an item can name several notes.
    private readonly Dictionary<SelectedItem, List<PlacedNote>> notesByItem = [];
    private readonly Dictionary<Beat, TupletCell> cellOf = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PlacedNote, Note> firstNoteOf = new(ReferenceEqualityComparer.Instance);

    // The bars with a grace note or a broken tuplet (by bar index, to the sentence that refuses to write them again).
    private readonly Dictionary<int, string> unwritableBars = [];

    // Bars that hold more music than their time signature: the notes read from them, those of them that reach past the end of their bar, and
    // the bars that must not be written again (by bar index, to the long bar to name; a tie carries its music into later bars).
    private readonly List<PlacedNote> notesOfLongBars = [];
    private readonly HashSet<PlacedNote> notesPastTheEnd = [];
    private readonly Dictionary<int, int> longBarBehind = [];
    private readonly Dictionary<PlacedNote, int> longBarOf = [];

    private bool staffIsPercussion;

    private VoiceLayout(int trackIndex, int staffIndex, int voiceIndex, int firstBar, int lastBar)
    {
        this.trackIndex = trackIndex;
        this.staffIndex = staffIndex;
        this.voiceIndex = voiceIndex;
        FirstBar = firstBar;
        LastBar = lastBar;
    }

    /// <summary>The first bar of the range (0-based), moved back to the start of a tie chain that reaches into the range.</summary>
    public int FirstBar { get; private set; }

    /// <summary>The last bar of the range (0-based), moved on to the end of a tie chain that starts in the range.</summary>
    public int LastBar { get; private set; }

    /// <summary>The notes of the range. A tie chain is one note, placed at its first note.</summary>
    public List<PlacedNote> Notes { get; } = [];

    /// <summary>The first tuplet or grace note in the range, whose bar cannot be written again (a time edit of it is refused). Null when there is none.</summary>
    public SkipReason? Refusal { get; private set; }

    /// <summary>Write every bar of the range again even when its notes did not change (for a caller that wants the beats made fresh).</summary>
    public bool RewriteEveryBar { get; set; }

    /// <summary>The grid step in ticks the notes were placed on (0 = none or free).</summary>
    public int GridStepTicks { get; set; }

    /// <summary>The written starts where a note stays, so the old loudness there still counts (<see cref="LayoutWriter.KeptPlaces"/>); null = everywhere.</summary>
    internal IReadOnlySet<long>? KeptPlaces { get; set; }

    /// <summary>The tuplet of the grid step (none for a straight step): a stretch of its places that the notes fill is written as a tuplet group, the places no note takes as rests (BR-GB5).</summary>
    public GridTuplet TripletGrid { get; set; }

    /// <summary>The tuplet groups the change knows it makes (<see cref="LayoutPlanner.AskedCells"/>).</summary>
    internal IReadOnlyList<TupletCell> AskedCells { get; set; } = [];

    /// <summary>After <see cref="Write"/>: "" or the one-line note about notes that stopped being harmonics.</summary>
    public string Notice { get; private set; } = "";

    /// <summary>After <see cref="Write"/>: how many hammer-ons and slides lost their mark; the caller says it in one line.</summary>
    public int DroppedJoins { get; private set; }

    private void NoteDropped(IEnumerable<(Note Note, bool IsHammer)> linkedBefore, HarmonicLosses harmonics)
    {
        DroppedJoins = RollTechniqueKeeper.Dropped(linkedBefore);
        Notice = harmonics.Sentence;
    }

    /// <summary>Reads the notes of the voice in the bars (0-based, ends included), widened to whole tie chains.</summary>
    public static VoiceLayout Read(Score score, int trackIndex, int staffIndex, int voiceIndex, int firstBar, int lastBar)
    {
        var staff = score.Tracks[trackIndex].Staves[staffIndex];
        if (firstBar < 0 || lastBar >= staff.Bars.Count || firstBar > lastBar)
        {
            throw new ArgumentOutOfRangeException(nameof(firstBar), "The bars are not in the song.");
        }

        var layout = new VoiceLayout(trackIndex, staffIndex, voiceIndex, firstBar, lastBar);
        layout.WidenOverTies(staff);
        layout.FindRefusal(staff);
        layout.ReadNotes(staff);
        layout.notesAsRead.AddRange(layout.Notes);
        return layout;
    }

    /// <summary>Why one of the <paramref name="barCount"/> bars from <paramref name="firstBar"/> on cannot be written again, or "" when all can.</summary>
    public static string WriteProblem(Score score, int trackIndex, int staffIndex, int voiceIndex, int firstBar, int barCount)
    {
        int bars = score.Tracks[trackIndex].Staves[staffIndex].Bars.Count;
        int first = Math.Max(firstBar, 0);
        int end = Math.Min(first + barCount, bars);
        if (first >= end)
        {
            return "";
        }

        var layout = Read(score, trackIndex, staffIndex, voiceIndex, first, end - 1);
        for (int bar = first; bar < end; bar++)
        {
            if (layout.longBarBehind.TryGetValue(bar, out int longBar))
            {
                return LongBarSentence(longBar);
            }

            if (layout.unwritableBars.TryGetValue(bar, out string? sentence))
            {
                return sentence;
            }
        }

        return "";
    }

    /// <summary>The note as read that the selection item addresses (a chain by its first note), or null when the range has no such note.</summary>
    public PlacedNote? NoteOf(SelectedItem item, IReadOnlySet<PlacedNote>? taken = null)
    {
        if (!notesByItem.TryGetValue(item, out var equal))
        {
            return null;
        }

        if (equal.Count == 1)
        {
            return equal[0];
        }

        // The note Remove duplicate notes would give up first comes first; when all are taken, the one it keeps.
        bool isDrum = staffIsPercussion;
        var worstFirst = equal.OrderBy(note => RollOperations.KeepRank(isDrum, note.SoundTicks, VelocityNotes.Of(note.Template), note.OffsetTicks)).ToList();
        return worstFirst.FirstOrDefault(note => taken?.Contains(note) != true) ?? worstFirst[^1];
    }

    /// <summary>
    /// Writes the notes back as beats in the bars of the range whose notes changed, finishes and checks those bars, and says where each note went.
    /// A failure puts the beats back as they were and says why in plain words.
    /// </summary>
    public LayoutWriteResult Write(Score score)
    {
        var notesNow = Notes.ToHashSet();
        var lost = notesOfLongBars.FirstOrDefault(note => !notesNow.Contains(note));
        if (lost is not null)
        {
            return Failure(LongBarSentence(longBarOf[lost]));
        }

        var staff = score.Tracks[trackIndex].Staves[staffIndex];
        var bars = Enumerable.Range(FirstBar, LastBar - FirstBar + 1).Select(index => SpanOf(staff.Bars[index])).ToList();
        var planner = new LayoutPlanner(staff, bars) { VoiceIndex = voiceIndex, GridStepTicks = GridStepTicks, GridTuplet = TripletGrid, SlapCells = SlapCellsOfRange(staff), AskedCells = AskedCells };
        // Music past the end of a long bar stays where it is written, so it is no part of the bars after it.
        var before = notesAsRead.Where(note => !notesPastTheEnd.Contains(note)).ToList();
        var now = Notes.Where(note => !notesPastTheEnd.Contains(note)).ToList();
        var laidOutBefore = before.Where(note => !note.IsGrace).ToList();
        string problem = planner.Plan(now.Where(note => !note.IsGrace), VoiceOf(staff.Bars[FirstBar])?.Beats.FirstOrDefault(), laidOutBefore);
        if (problem.Length > 0)
        {
            // Very short notes that nobody touched can be what meets on one place, so that is said instead of a chord nobody wrote.
            string shortNotes = ShortNoteProblem(bars, BarsOfChangedNotes(bars, before, now), before, now);
            return Failure(shortNotes.Length > 0 ? shortNotes : problem);
        }

        if (!RewriteEveryBar && RollRetune.IsRetune(before, now, planner.CutNotes))
        {
            var retuned = RollRetune.Added(before, now);
            // A bar that is too long only by rests at its end is written again, which trims them.
            var retunedBars = retuned.Select(note => staff.Bars[bars[BarSpan.PositionAt(bars, note.WrittenStart)].Index]);
            if (BarRules.Check(retunedBars).Length == 0)
            {
                return Retune(staff, planner, retuned);
            }
        }

        var graceBars = BarsOfChangedGraceNotes(bars, before, now);
        var changed = planner.ChangedBars(laidOutBefore, RewriteEveryBar).Union(graceBars).OrderBy(bar => bar.Index).ToList();
        var locked = changed.FirstOrDefault(bar => longBarBehind.ContainsKey(bar.Index));
        if (locked is not null)
        {
            return Failure(LongBarSentence(longBarBehind[locked.Index]));
        }

        var unwritable = changed.FirstOrDefault(bar => unwritableBars.ContainsKey(bar.Index));
        if (unwritable is not null)
        {
            return Failure(unwritableBars[unwritable.Index]);
        }

        string oddLength = LayoutPlanner.CheckBarLengths(changed);
        if (oddLength.Length > 0)
        {
            return Failure(oddLength);
        }

        string tooShort = ShortNoteProblem(bars, changed, before, now);
        if (tooShort.Length > 0)
        {
            return Failure(tooShort);
        }

        problem = changed.Count > 0 ? Rewrite(staff, planner, changed) : "";
        if (problem.Length > 0)
        {
            return Failure(problem);
        }

        var placed = new PlacedFinder(staff, voiceIndex, bars).Find(planner.Beats);
        return new LayoutWriteResult(true, "", changed.Select(bar => bar.Index).ToList(), placed);
    }

    private static LayoutWriteResult Failure(string problem) => new(false, problem, [], []);

    /// <summary>A grace note is not laid out, so a change that adds or takes one away is seen here: its bar would have to be written again.</summary>
    private static IEnumerable<BarSpan> BarsOfChangedGraceNotes(List<BarSpan> bars, List<PlacedNote> before, List<PlacedNote> now) =>
        before.Except(now).Concat(now.Except(before)).Where(note => note.IsGrace).Select(note => bars[BarSpan.PositionAt(bars, note.WrittenStart)]);

    /// <summary>Writes new pitches and strings into the written notes; no beat is made or removed.</summary>
    private LayoutWriteResult Retune(Staff staff, LayoutPlanner planner, List<PlacedNote> retuned)
    {
        var changes = retuned.Select(note => (Note: note, First: firstNoteOf[note.Source!])).ToList();
        var voices = changes.SelectMany(change => SkipRules.TieOf(change.First)).Select(part => part.Beat.Voice).Distinct().ToList();
        var barIndexes = voices.Select(voice => (int)voice.Bar.Index).Order().ToList();
        int locked = barIndexes.FindIndex(longBarBehind.ContainsKey);
        if (locked >= 0)
        {
            return Failure(LongBarSentence(longBarBehind[barIndexes[locked]]));
        }

        var linked = RollTechniqueKeeper.Linked(voices);
        var harmonics = new HarmonicLosses();
        string problem = RollRetune.Write(staff, changes, planner.Beats, harmonics);
        if (problem.Length > 0)
        {
            return Failure(problem);
        }

        var barsToFinish = voices.Select(voice => voice.Bar).ToList();
        BarRules.Finish(barsToFinish);
        NoteDropped(linked, harmonics);
        NoteCommand.RefreshBars(barsToFinish);
        var placed = changes.Select(change => new PlacedResult(change.Note, BeatPosition.Of(change.First.Beat), Selection.NoteKey(change.First))).ToList();
        return new LayoutWriteResult(true, "", barIndexes, placed);
    }

    private static string LongBarSentence(int barIndex) =>
        $"Bar {barIndex + 1} holds more music than its time signature, so its notes cannot be changed in the piano roll. "
        + "Give the bar a longer time signature, or take the extra notes out in the score first.";

    // ----- Read -----

    private Voice? VoiceOf(Bar bar) => bar.Voices.ElementAtOrDefault(voiceIndex);

    private List<TupletCell> SlapCellsOfRange(Staff staff) =>
        [.. VoicesOfRange(staff).SelectMany(voice => voice.Beats)
            .Where(beat => beat.DeadSlapped && beat.Notes.Count == 0 && cellOf.ContainsKey(beat))
            .Select(beat => cellOf[beat]).Distinct()];

    private IEnumerable<Voice> VoicesOfRange(Staff staff) =>
        staff.Bars.Skip(FirstBar).Take(LastBar - FirstBar + 1).Select(VoiceOf).OfType<Voice>();

    /// <summary>A tie chain that reaches outside the range makes the range reach to its ends, until no chain does.</summary>
    private void WidenOverTies(Staff staff)
    {
        bool grew = true;
        while (grew)
        {
            grew = false;
            var notes = VoicesOfRange(staff).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();
            foreach (var chain in notes.Select(SkipRules.TieOf))
            {
                int chainFirst = (int)chain[0].Beat.Voice.Bar.Index;
                int chainLast = (int)chain[^1].Beat.Voice.Bar.Index;
                grew |= chainFirst < FirstBar || chainLast > LastBar;
                FirstBar = Math.Min(FirstBar, chainFirst);
                LastBar = Math.Max(LastBar, chainLast);
            }
        }
    }

    /// <summary>
    /// Finds the bars that cannot be written again: a grace note, or a tuplet that is not whole groups of its ratio (the whole groups are read into
    /// <see cref="cellOf"/>, and the layout writes them again).
    /// </summary>
    private void FindRefusal(Staff staff)
    {
        foreach (var voice in VoicesOfRange(staff))
        {
            var starts = BeatStarts(voice, (long)Math.Round(voice.Bar.MasterBar.Start));
            var cells = TupletCells.Read(starts, out var brokenTuplet);
            foreach (var (beat, cell) in cells)
            {
                cellOf[beat] = cell;
            }

            var grace = voice.Beats.FirstOrDefault(beat => beat.GraceType != GraceType.None);
            var beatWithReason = grace ?? brokenTuplet;
            if (beatWithReason is null)
            {
                continue;
            }

            var reason = grace is not null ? SkipReason.Grace : SkipReason.Tuplet;
            Refusal ??= reason;
            string what = reason == SkipReason.Grace ? "a grace note" : "a tuplet";
            int barIndex = (int)beatWithReason.Voice.Bar.Index;
            unwritableBars[barIndex] = $"Bar {barIndex + 1} has {what}, so its notes cannot be moved or resized in time. {SkipRules.FixFor(reason)}";
        }
    }

    private void ReadNotes(Staff staff)
    {
        foreach (int barIndex in Enumerable.Range(FirstBar, LastBar - FirstBar + 1))
        {
            var bar = staff.Bars[barIndex];
            var voice = VoiceOf(bar);
            if (voice is null || voice.IsEmpty)
            {
                continue;
            }

            int notesBefore = Notes.Count;
            foreach (var (beat, beatStart) in BeatStarts(voice, (long)Math.Round(bar.MasterBar.Start)))
            {
                ReadBeatNotes(beat, beatStart);
            }

            if (HoldsMusicPastItsEnd(voice))
            {
                RememberLongBar(voice, Notes.Skip(notesBefore));
            }
        }
    }

    /// <summary>True when a beat with notes ends after its bar does; rests past the end are no music.</summary>
    private static bool HoldsMusicPastItsEnd(Voice voice)
    {
        double latestEnd = voice.Bar.MasterBar.CalculateDuration() + BarRules.TickTolerance;
        double end = 0;
        foreach (var beat in voice.Beats)
        {
            end += TupletTime.ExactDuration(beat);
            if (beat.Notes.Count > 0 && end > latestEnd)
            {
                return true;
            }
        }

        return false;
    }

    private void RememberLongBar(Voice voice, IEnumerable<PlacedNote> notes)
    {
        var bar = voice.Bar;
        int barIndex = (int)bar.Index;
        double barEnd = bar.MasterBar.Start + bar.MasterBar.CalculateDuration() + BarRules.TickTolerance;
        foreach (var note in notes)
        {
            notesOfLongBars.Add(note);
            longBarOf[note] = barIndex;
            if (note.WrittenStart + note.WrittenTicks > barEnd)
            {
                notesPastTheEnd.Add(note);
            }
        }

        longBarBehind[barIndex] = barIndex;
        var tiedOn = voice.Beats.SelectMany(beat => beat.Notes).Where(StartsChain).SelectMany(SkipRules.TieOf);
        foreach (var piece in tiedOn)
        {
            longBarBehind.TryAdd((int)piece.Beat.Voice.Bar.Index, barIndex);
        }
    }

    private void ReadBeatNotes(Beat beat, long beatStart)
    {
        var effects = BeatEffects.Of(beat);
        foreach (var note in beat.Notes.Where(StartsChain))
        {
            var placed = ReadNote(note, beatStart, effects) with { Cell = cellOf.GetValueOrDefault(beat), IsGrace = beat.GraceType != GraceType.None };
            Notes.Add(placed);
            firstNoteOf[placed] = note;
            staffIsPercussion = beat.Voice.Bar.Staff.IsPercussion;
            var item = new SelectedItem(BeatPosition.Of(beat), Selection.NoteKey(note));
            if (!notesByItem.TryGetValue(item, out var equal))
            {
                notesByItem[item] = equal = [];
            }

            equal.Add(placed);
        }
    }

    private static bool StartsChain(Note note) => !note.IsTieDestination || note.TieOrigin is null;

    private PlacedNote ReadNote(Note first, long beatStart, BeatEffects effects)
    {
        var chain = SkipRules.TieOf(first);
        int pitch = MusicReader.SoundingPitch(first);
        int? stringNumber = first.Beat.Voice.Bar.Staff.IsStringed ? (int)first.String : null;
        int offset = NotePerformances.Get(first)?.OffsetTicks ?? 0;
        var template = NoteCopies.Detach(chain);
        var pieces = chain.Select(piece => NoteCopies.Piece(piece, beatStart, cellOf.GetValueOrDefault(piece.Beat))).ToList();
        return new PlacedNote(beatStart + offset, NoteLength.WrittenTicks(first), NoteLength.SoundTicks(first), pitch, stringNumber, template)
        {
            TemplatePitch = pitch,
            OffsetTicks = offset,
            Pieces = pieces,
            GapStarts = GapStartsOf(chain, beatStart),
            BeatEffects = effects,
        };
    }

    /// <summary>Where the beats under a tie over other beats start, after the note's own start; null when its pieces follow each other.</summary>
    private static List<int>? GapStartsOf(List<Note> chain, long chainStart)
    {
        var starts = new List<int>();
        for (int index = 1; index < chain.Count; index++)
        {
            var earlier = chain[index - 1].Beat;
            var later = chain[index].Beat;
            if (NoteLength.StartsAfterGap(earlier, later))
            {
                starts.AddRange(BeatStartsBetween(earlier, later).Select(start => (int)(start - chainStart)));
            }
        }

        return starts.Count == 0 ? null : starts;
    }

    /// <summary>The starts of the beats of the voice after the earlier beat ends and before the later one starts.</summary>
    private static IEnumerable<long> BeatStartsBetween(Beat earlier, Beat later)
    {
        long from = NoteCopies.StartOf(earlier) + (long)Math.Round(TupletTime.ExactDuration(earlier));
        long to = NoteCopies.StartOf(later);
        int firstBar = (int)earlier.Voice.Bar.Index;
        int barCount = (int)later.Voice.Bar.Index - firstBar + 1;
        int voice = (int)earlier.Voice.Index;
        return earlier.Voice.Bar.Staff.Bars.Skip(firstBar).Take(barCount)
            .SelectMany(bar => bar.Voices.ElementAtOrDefault(voice)?.Beats ?? [])
            .Where(beat => beat.GraceType == GraceType.None)
            .Select(NoteCopies.StartOf)
            .Where(start => start >= from && start < to);
    }

    // ----- Notes shorter than the roll writes -----

    /// <summary>The bars a note that was added or taken away starts or ends in.</summary>
    private static List<BarSpan> BarsOfChangedNotes(List<BarSpan> bars, List<PlacedNote> before, List<PlacedNote> now)
    {
        var changedNotes = new HashSet<PlacedNote>(before, ReferenceEqualityComparer.Instance);
        changedNotes.SymmetricExceptWith(now);
        return changedNotes
            .SelectMany(note => new[] { note.WrittenStart, note.WrittenStart + Math.Max(note.WrittenTicks, 1) - 1 })
            .Select(tick => bars[BarSpan.PositionAt(bars, tick)])
            .ToList();
    }

    /// <summary>
    /// The sentence that refuses to write a bar again that holds an untouched note written as a 128th or shorter: the roll writes nothing shorter than
    /// a 64th, so such notes would be joined into chords (R1-C10-016). "" when none of the written bars has one.
    /// </summary>
    private static string ShortNoteProblem(List<BarSpan> bars, List<BarSpan> written, List<PlacedNote> before, List<PlacedNote> now)
    {
        var asRead = new HashSet<PlacedNote>(before, ReferenceEqualityComparer.Instance);
        var shortStarts = now.Where(asRead.Contains)
            .SelectMany(note => (note.Pieces ?? [])
                .Where(part => part.Duration is Duration.OneHundredTwentyEighth or Duration.TwoHundredFiftySixth)
                .Select(part => note.WrittenStart + part.RelativeStart));
        var writtenBars = written.Select(bar => bar.Index).ToHashSet();
        foreach (long tick in shortStarts)
        {
            int bar = bars[BarSpan.PositionAt(bars, tick)].Index;
            if (writtenBars.Contains(bar))
            {
                return $"Bar {bar + 1} has notes shorter than a 64th, which the piano roll cannot write again, so nothing was changed.";
            }
        }

        return "";
    }

    // ----- Write -----

    private static BarSpan SpanOf(Bar bar) =>
        new((int)bar.Index, (long)Math.Round(bar.MasterBar.Start), (int)bar.MasterBar.CalculateDuration(), bar.MasterBar);

    /// <summary>The beats of the bar's voice by the tick they start at (rests and empty space included; an unused voice's placeholder only when it holds marks, so writing the bar keeps them).</summary>
    internal static Dictionary<long, Beat> BeatsByStart(Voice voice, long barStart)
    {
        var starts = new Dictionary<long, Beat>();
        bool holdsSomething = voice.Beats.Any(beat => !beat.IsEmpty || LayoutWriter.HasTickMarks(beat));
        foreach (var (beat, start) in holdsSomething ? AllBeatStarts(voice, barStart) : [])
        {
            starts.TryAdd(start, beat);
        }

        return starts;
    }

    /// <summary>The beats of the voice with the tick each starts at; none for an unused voice (only empty beats, its placeholder).</summary>
    private static List<(Beat Beat, long Start)> BeatStarts(Voice voice, long barStart) =>
        voice.Beats.All(beat => beat.IsEmpty) ? [] : AllBeatStarts(voice, barStart);

    /// <summary>
    /// Every beat with the tick it starts at. Empty space has its time like a rest, so it counts too. The lengths are added up exactly before they are
    /// rounded (<see cref="TupletTime"/>), so a tuplet's places do not drift.
    /// </summary>
    private static List<(Beat Beat, long Start)> AllBeatStarts(Voice voice, long barStart)
    {
        var starts = new List<(Beat, long)>();
        double offset = 0;
        foreach (var beat in voice.Beats)
        {
            starts.Add((beat, barStart + (long)Math.Round(offset)));
            offset += TupletTime.ExactDuration(beat);
        }

        return starts;
    }

    /// <summary>Replaces the beats of the changed bars, finishes and checks them; "" or the sentence (the old beats are back then).</summary>
    private string Rewrite(Staff staff, LayoutPlanner planner, List<BarSpan> changed)
    {
        var found = changed.Select(bar => VoiceOf(staff.Bars[bar.Index])).ToList();
        int missing = found.FindIndex(voice => voice is null);
        if (missing >= 0)
        {
            return $"Bar {changed[missing].Index + 1} has no voice {voiceIndex + 1}, so notes cannot be written there.";
        }

        var voices = found.OfType<Voice>().ToList();
        var oldBeats = voices.Select(voice => voice.Beats.ToList()).ToList();
        var writer = new LayoutWriter(staff, planner.Beats, RhythmCommand.NextBeatId(voices[0])) { KeptPlaces = KeptPlaces };
        var newBeats = changed.Select((bar, index) => writer.BuildBar(bar, voices[index], BeatsByStart(voices[index], bar.Start))).ToList();
        var before = BarFaults.Of(voices.Select(voice => voice.Bar));
        PutBeats(voices, newBeats);
        NoteCommand.RenumberCopiedNotes(newBeats.SelectMany(beats => beats), new IdSource(staff.Track.Score));

        var barsToFinish = voices.Select(voice => voice.Bar).ToList();
        var linked = RollTechniqueKeeper.Linked(voices);
        BarRules.Finish(barsToFinish);
        string problem = BarRules.Check(barsToFinish, before: before);
        if (problem.Length > 0)
        {
            PutBeats(voices, oldBeats);
            BarRules.Finish(barsToFinish);
        }
        else
        {
            // Finishing took the mark off every hammer-on or slide that has no note after it on its string now (FR-Q33, BR-GB46).
            NoteDropped(linked, writer.Harmonics);
        }

        NoteCommand.RefreshBars(barsToFinish);
        return problem;
    }

    private static void PutBeats(List<Voice> voices, List<List<Beat>> beatsPerVoice)
    {
        for (int index = 0; index < voices.Count; index++)
        {
            var voice = voices[index];
            voice.Beats.Clear();
            foreach (var beat in beatsPerVoice[index])
            {
                beat.Voice = voice;
                voice.Beats.Add(beat);
            }

            RhythmCommand.Renumber(voice, 0);
        }
    }
}

/// <summary>After the write: finds the first written note of every placed note in the song.</summary>
internal sealed class PlacedFinder(Staff staff, int voiceIndex, IReadOnlyList<BarSpan> bars)
{
    private readonly Dictionary<int, Dictionary<long, Beat>> beatsByBar = [];

    public List<PlacedResult> Find(IEnumerable<LayoutBeat> layoutBeats)
    {
        var results = new List<PlacedResult>();
        foreach (var layoutBeat in layoutBeats)
        {
            var beat = BeatAt(layoutBeat.Start);
            foreach (var planned in layoutBeat.Notes.Where(planned => !planned.IsContinuation))
            {
                var note = beat is null ? null : NoteOf(beat, planned);
                if (note is not null)
                {
                    results.Add(new PlacedResult(planned.Note, BeatPosition.Of(beat!), Selection.NoteKey(note)));
                }
            }
        }

        return results;
    }

    /// <summary>The written note of a planned one: by its string on a stringed staff, by its drum sound on a drum staff, else by its pitch.</summary>
    private Note? NoteOf(Beat beat, BeatNote planned)
    {
        if (staff.IsStringed)
        {
            return Selection.NoteByKey(beat, planned.StringNumber);
        }

        return staff.IsPercussion
            ? beat.Notes.FirstOrDefault(note => MusicReader.SoundingPitch(note) == planned.Note.Pitch)
            : Selection.NoteByKey(beat, planned.Note.Pitch);
    }

    private Beat? BeatAt(long tick)
    {
        var bar = bars[BarSpan.PositionAt(bars, tick)];
        if (!beatsByBar.TryGetValue(bar.Index, out var starts))
        {
            var voice = staff.Bars[bar.Index].Voices.ElementAtOrDefault(voiceIndex);
            starts = voice is null ? [] : VoiceLayout.BeatsByStart(voice, bar.Start);
            beatsByBar[bar.Index] = starts;
        }

        return starts.GetValueOrDefault(tick);
    }
}
