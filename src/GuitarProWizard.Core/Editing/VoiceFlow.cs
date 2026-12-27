using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The push: lays one voice of one staff out again from a bar on, after the caller changed the beats of that bar
/// (<see cref="Start"/>: a beat put in, a beat made longer). What no longer fits a bar moves on to the next bar, until
/// only rests are left and the next bar of the voice is silent (an empty voice counts as silent); bars are added at the
/// song's end when the music runs past it, filled up with rests. A note that no longer fits its bar is cut at the bar line
/// into tied pieces; a tuplet group moves as one piece (never split by a bar line) and a tied note stays next to the note
/// it is tied to. Other voices and tracks stay where they are. The undo
/// record holds the beats each pushed voice had; the added bars are the flow's own InsertBarsCommand.
/// </summary>
internal sealed class VoiceFlow
{
    internal const string NotPushable = "Insert mode cannot push an empty beat here: switch it off.";
    private const string MissingVoice = "This voice cannot be pushed into a bar that does not have it.";
    private const int TooLongForBar = -1;
    private const int TieDoesNotFitBar = -2;

    private readonly int voiceIndex;
    private readonly List<Bar> from;
    private readonly IReadOnlyDictionary<Beat, (Duration Duration, int Dots)> newLengths;
    private readonly bool cutsNotes;
    private readonly IReadOnlyDictionary<Beat, RestRun> restRuns;
    private readonly List<(Voice Voice, List<Beat> Beats)> saved = [];
    private List<List<Slot>> layout = [];
    private List<Bar> bars = [];
    private List<(Automation Mark, double Ratio)> automationPlaces = [];
    private InsertBarsCommand? addedBars;
    private BeatSnapshot? changedBeats;
    private HeldChanges? heldChanges;
    private HeldFermatas? heldFermatas;
    private KeptSwing? keptSwing;
    private readonly WrittenRepeats repeats = new();

    /// <summary>What to tell the musician about the bars with a percent sign the music was pushed into; "" for none.</summary>
    public string WrittenOutMessage => repeats.Message;

    /// <summary>
    /// A beat of the new layout: a beat that stays in the song (<see cref="Old"/>, maybe with a new length), a copy of a beat
    /// that goes on tied over a bar line (<see cref="CopyOf"/>), or a rest to make (neither). Slots of one tuplet share a group.
    /// </summary>
    internal sealed record Slot(Beat? Old, Duration Duration, int Dots, int Ticks, object? Group = null, Beat? CopyOf = null)
    {
        /// <summary>The beat whose notes this slot holds, or null for a rest to make.</summary>
        public Beat? Source => Old ?? CopyOf;

        public bool IsRest => Source is null || LengthenIntoGapsCommand.HasNothingToPlay(Source);

        public bool IsTieDestination => CopyOf is not null || (Old is not null && Old.Notes.Any(note => note.IsTieDestination));

        /// <summary>A piece of the beat that was put in for a note: it is kept where the music runs on, and the caller asks for its beat.</summary>
        public bool IsPutIn { get; init; }

        /// <summary>A new rest of the length, to make when the layout is written.</summary>
        public static Slot NewRest(Duration length, int dots = 0) => new(null, length, dots, RhythmCommand.Ticks(length, dots));
    }

    /// <summary>
    /// A run of rests that gets a new length as a whole: it is <see cref="Count"/> beats long and becomes rests of these lengths. When they last
    /// longer than the run did, the last one takes the time from the plain rests after it.
    /// </summary>
    internal sealed record RestRun(int Count, IReadOnlyList<(Duration Duration, int Dots)> Pieces);

    private VoiceFlow(Voice voice, IReadOnlyDictionary<Beat, (Duration Duration, int Dots)> newLengths, bool cutsNotes,
        IReadOnlyDictionary<Beat, RestRun>? restRuns = null)
    {
        this.restRuns = restRuns ?? new Dictionary<Beat, RestRun>();
        voiceIndex = (int)voice.Index;
        from = voice.Bar.Staff.Bars.Skip((int)voice.Bar.Index).ToList();
        this.newLengths = newLengths;
        this.cutsNotes = cutsNotes;
    }

    /// <summary>The beats of the first bar, in order: the caller changes them before <see cref="Plan"/>.</summary>
    public List<Slot> Start { get; } = [];

    /// <summary>After Apply: the beats of the slot that was put in for a note, in the order they play.</summary>
    public List<Beat> PutIn { get; } = [];

    /// <summary>A flow of the beat's voice from the beat's bar on, or null (with the sentence in <paramref name="problem"/>) when that bar's voice is empty.</summary>
    public static VoiceFlow? For(Beat beat, out string problem)
    {
        var flow = new VoiceFlow(beat.Voice, new Dictionary<Beat, (Duration, int)>(), cutsNotes: false);
        problem = flow.AddBar(flow.Start, flow.from[0], isFirst: true);
        return problem.Length == 0 ? flow : null;
    }

    /// <summary>
    /// A flow that gives beats of one voice new lengths (none of them in a tuplet): a shorter beat leaves rests after it, a
    /// longer one first takes the rests right after it in its bar, then pushes the music after it. A note that no longer
    /// fits its bar is cut into tied pieces. Null (with the sentence in <paramref name="problem"/>) when a bar cannot be laid out.
    /// </summary>
    public static VoiceFlow? ForLengths(IReadOnlyDictionary<Beat, (Duration Duration, int Dots)> lengths, IReadOnlyDictionary<Beat, RestRun> restRuns,
        out string problem)
    {
        var first = lengths.Keys.OrderBy(beat => beat.Voice.Bar.Index).ThenBy(beat => beat.Index).First();
        var flow = new VoiceFlow(first.Voice, lengths, cutsNotes: true, restRuns);
        problem = flow.AddBar(flow.Start, flow.from[0], isFirst: true);
        return problem.Length == 0 ? flow : null;
    }

    /// <summary>
    /// Lays the beats out over the bars: "" when they fit, else the refusal sentence. The only change in the song: a bar with a percent sign
    /// that the music goes into is written out (given back by <see cref="Undo"/>, and at once when this refuses).
    /// </summary>
    public string Plan()
    {
        string problem = PlanBars();
        if (problem.Length > 0)
        {
            repeats.Undo();
        }

        return problem;
    }

    private string PlanBars()
    {
        layout = [];
        var queue = Start.ToList();
        // Found once: asking "is there a changed bar after this one" bar by bar read every later bar each time (a 1,000-bar push took 200 ms for it).
        int lastBarWithNewLength = from.FindLastIndex(HasNewLength);
        for (int number = 0; queue.Count > 0; number++)
        {
            int capacity = BarRules.LengthOfBarAt(from[0].MasterBar.Score, (int)from[0].Index + number);
            var placed = new List<Slot>();
            var masterBars = from[0].MasterBar.Score.MasterBars;
            var masterBar = masterBars[Math.Min((int)from[0].Index + number, masterBars.Count - 1)];
            int used = Place(queue, placed, capacity, cutsNotes, masterBar);
            if (used < 0)
            {
                return DoesNotFitSentence(used, queue[0], from[Math.Min(number, from.Count - 1)]);
            }

            if (number >= from.Count && used < capacity)
            {
                // A bar added at the end is filled up with rests; one that got nothing is the rest of a whole bar.
                placed.AddRange(used == 0 ? RestSlots(capacity) : EndRests(masterBar, placed, used, capacity));
            }

            layout.Add(placed);
            var next = number + 1 < from.Count ? from[number + 1] : null;
            bool changesLeft = lastBarWithNewLength > number;
            // A length push ends in the first silent bar it reaches: what is left of that bar's silence is dropped.
            bool endsInSilentBar = cutsNotes && number > 0 && number < from.Count && IsSilent(from[number]);
            bool onlyRestsLeft = queue.All(slot => slot.IsRest && !slot.IsPutIn) && !changesLeft && (next is null || IsSilent(next) || endsInSilentBar);
            if (onlyRestsLeft)
            {
                break;
            }

            if (next is not null)
            {
                // Pushed music would not be heard under a percent sign; what the bar plays is pushed along with it.
                repeats.Write([next]);
            }

            string problem = next is null ? "" : AddBar(queue, next, isFirst: false);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    /// <summary>Why the slot at the front of the queue cannot go into the bar; a length change (<see cref="cutsNotes"/>) has nothing to do with insert mode.</summary>
    private string DoesNotFitSentence(int problem, Slot first, Bar bar)
    {
        if (problem == TieDoesNotFitBar)
        {
            return cutsNotes
                ? $"{BarName(bar)}: the note is tied into a tuplet that no longer fits the bar. Untie it first (L)."
                : $"{BarName(bar)}: a tied note cannot be pushed here without a tie over the bar line: switch insert mode off.";
        }

        return first.Group is null
            ? $"{BarName(bar)}: a note is longer than this bar, so it cannot be pushed here: switch insert mode off."
            : $"{BarName(bar)}: a tuplet is longer than its bar, so it cannot be pushed here.";
    }

    /// <summary>Writes the planned layout into the song (adding bars at the end when it needs them) and checks the bars.</summary>
    public EditResult Apply(Score score)
    {
        saved.Clear();
        saved.AddRange(from.Take(layout.Count).Select(bar => (bar.Voices[voiceIndex], bar.Voices[voiceIndex].Beats.ToList())));
        // Another flow of the same command may have added bars at the end already.
        int missingBars = (int)from[0].Index + layout.Count - from[0].Staff.Bars.Count;
        addedBars = missingBars > 0 ? new InsertBarsCommand(score.MasterBars.Count, missingBars) : null;
        var added = addedBars?.Apply(score);
        if (added is { Success: false })
        {
            repeats.Undo();
            return added;
        }

        var staffBars = from[0].Staff.Bars;
        bars = staffBars.Skip((int)from[0].Index).Take(layout.Count).ToList();
        automationPlaces = saved.SelectMany(entry => entry.Beats).SelectMany(oldBeat => oldBeat.Automations).Select(mark => (mark, mark.RatioPosition)).ToList();
        changedBeats = BeatSnapshot.Take(ChangedOldBeats());
        heldChanges = HeldChanges.Take(bars);
        heldFermatas = HeldFermatas.Take(bars);
        var faults = BarFaults.Of(bars);
        keptSwing = KeptSwing.Take(bars);
        Write();
        heldChanges.Place(isBehindLongNotes: true);
        heldFermatas.Place();
        BarRules.Finish(bars);
        string barProblem = BarRules.Check(bars, before: faults);
        if (barProblem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(barProblem);
        }

        keptSwing.Settle(bars);
        NoteCommand.RefreshBars(bars);
        return repeats.AddTo(EditResult.Done(bars.Select(bar => (int)bar.Index).ToList()));
    }

    public void Undo(Score score)
    {
        keptSwing?.Undo();
        keptSwing = null;
        heldChanges?.Undo();
        heldChanges = null;
        foreach (var (voice, beats) in saved)
        {
            Fill(voice, beats);
        }

        changedBeats?.Restore();
        addedBars?.Undo(score);
        var oldBars = saved.Select(entry => entry.Voice.Bar).ToList();
        heldFermatas?.Undo();
        heldFermatas = null;
        BarRules.Finish(oldBars);
        foreach (var (mark, ratio) in automationPlaces)
        {
            mark.RatioPosition = ratio; // a sound or tempo mark on a pushed beat goes back to its place in the bar
        }

        NoteCommand.RefreshBars(oldBars);
        repeats.Undo();
    }

    /// <summary>
    /// Moves slots from the queue into the bar until it is full; returns the ticks used, or <see cref="TooLongForBar"/> when
    /// a piece is longer than the whole bar, or <see cref="TieDoesNotFitBar"/> when a tie cannot stay next to its note.
    /// A piece is one slot, or the slots of one tuplet: it moves whole, and the bar is padded with rests when it does not fit.
    /// </summary>
    private static int Place(List<Slot> queue, List<Slot> placed, int capacity, bool cutsNotes, MasterBar masterBar)
    {
        int used = 0;
        while (queue.Count > 0 && used < capacity)
        {
            var slot = queue[0];
            int pieceCount = PieceLength(queue);
            var piece = queue.GetRange(0, pieceCount);
            int pieceTicks = piece.Sum(part => part.Ticks);
            if (used + pieceTicks <= capacity)
            {
                placed.AddRange(piece);
                used += pieceTicks;
                queue.RemoveRange(0, pieceCount);
            }
            else if (slot.IsRest && slot.Group is null)
            {
                // A rest is cut at the bar end; its rest of the time goes on to the next bar.
                queue.RemoveAt(0);
                queue.InsertRange(0, RestSlots(slot.Ticks - (capacity - used)).Select(part => part with { IsPutIn = slot.IsPutIn }));
                placed.AddRange(FrontRests(slot, EndRests(masterBar, placed, used, capacity)).Select(part => part with { IsPutIn = slot.IsPutIn }));
                used = capacity;
            }
            else if (cutsNotes && slot.Group is null && BeatChunker.RestPieces(capacity - used).Count > 0)
            {
                // With less time left than the shortest length, the note is not cut: it moves on whole, as a piece that does not fit.
                // A note is cut at the bar end into tied pieces; the rest of its time goes on to the next bar, tied to it.
                queue.RemoveAt(0);
                queue.InsertRange(0, NotePieces(slot, slot.Ticks - (capacity - used), keepsOld: false));
                placed.AddRange(NotePieces(slot, capacity - used, keepsOld: true));
                used = capacity;
            }
            else if (used == 0)
            {
                return TooLongForBar;
            }
            else
            {
                used = TakeBackTiedNotes(queue, placed, used);
                if (placed.Count == 0)
                {
                    return TieDoesNotFitBar;
                }

                placed.AddRange(EndRests(masterBar, placed, used, capacity));
                used = capacity;
            }
        }

        return used;
    }

    /// <summary>The rests before the bar line. A rest with a text, chord name or lyrics stays as the first of them, so its marks stay where it begins.</summary>
    private static List<Slot> FrontRests(Slot rest, List<Slot> front)
    {
        if (front.Count > 0 && rest.Old is not null && HeldRestMarks.HasMarks(rest.Old))
        {
            front[0] = front[0] with { Old = rest.Old };
        }

        return front;
    }

    /// <summary>The rests from <paramref name="used"/> ticks to the end of the bar, grouped by its beats.</summary>
    private static List<Slot> EndRests(MasterBar masterBar, List<Slot> placed, int used, int capacity) =>
        RestGrouping.Fill(masterBar, used, capacity - used, capacity, placed.Any(slot => slot.Group is not null))
            .Select(piece => new Slot(null, piece.Duration, piece.Dots, RhythmCommand.Ticks(piece.Duration, piece.Dots)))
            .ToList();

    /// <summary>How many slots at the front of the queue move together: a tuplet's slots, else one.</summary>
    private static int PieceLength(List<Slot> queue)
    {
        var group = queue[0].Group;
        return group is null ? 1 : queue.TakeWhile(slot => slot.Group == group).Count();
    }

    /// <summary>
    /// A tied note must stay right after the note it is tied to: when the front of the queue is one, the piece before it
    /// goes back to the queue so both move on together (a longer tie chain goes back whole). Grace beats at the end of the bar
    /// go back too: they belong to the note that moves on. Returns the ticks still used.
    /// </summary>
    private static int TakeBackTiedNotes(List<Slot> queue, List<Slot> placed, int used)
    {
        while (placed.Count > 0 && (queue[0].IsTieDestination || IsGrace(placed[^1])))
        {
            var group = placed[^1].Group;
            int count = group is null ? 1 : placed.AsEnumerable().Reverse().TakeWhile(slot => slot.Group == group).Count();
            var back = placed.GetRange(placed.Count - count, count);
            placed.RemoveRange(placed.Count - count, count);
            queue.InsertRange(0, back);
            used -= back.Sum(slot => slot.Ticks);
        }

        return used;
    }

    private static bool IsGrace(Slot slot) => slot.Old is not null && slot.Old.GraceType != GraceType.None;

    /// <summary>
    /// Adds the voice's beats of the bar to the queue (the beats of one tuplet share a group): "" or the refusal sentence.
    /// An empty voice is refused in the first bar; a later bar gives it as a whole-bar rest, so the push can go into it.
    /// </summary>
    private string AddBar(List<Slot> queue, Bar bar, bool isFirst)
    {
        if (voiceIndex >= bar.Voices.Count)
        {
            return MissingVoice;
        }

        var beats = bar.Voices[voiceIndex].Beats;
        if (beats.Count > 0 && beats.All(beat => beat.IsEmpty))
        {
            queue.AddRange(RestSlots((int)BarRules.LengthOf(bar.MasterBar)));
            return isFirst ? NotPushable : "";
        }

        if (cutsNotes && (int)Math.Round(BarRules.WrittenLength(bar.Voices[voiceIndex])) != (int)BarRules.LengthOf(bar.MasterBar))
        {
            return $"{BarName(bar)} does not fill its bar exactly: use Fill with rests or fix that bar first.";
        }

        int firstOfBar = queue.Count;
        var groups = TupletGroups.Of(beats);
        foreach (var beat in beats)
        {
            var group = groups.FirstOrDefault(members => members.Contains(beat));
            int ticks = (int)beat.DisplayDuration + (group is not null && beat == group[^1] ? MissingTicks(group) : 0);
            queue.Add(new Slot(beat, beat.Duration, (int)beat.Dots, ticks, group));
        }

        GiveNewLengths(queue, firstOfBar);
        JoinAcrossOddPlaces(queue, firstOfBar);
        return "";
    }

    /// <summary>
    /// The ticks a complete tuplet group lacks: alphaTab cuts each beat of a 7:4, 9:8, 11:8 or 13:8 group to whole ticks, so the group ends a little
    /// before its time. Its last slot takes them, so the bar counts as full.
    /// </summary>
    private static int MissingTicks(List<Beat> group) =>
        TupletGroups.IsComplete([.. group.Where(beat => beat.GraceType == GraceType.None)])
            ? (int)Math.Round(group.Sum(BarRules.WrittenLength)) - group.Sum(beat => (int)beat.DisplayDuration)
            : 0;

    /// <summary>
    /// Triplet beats that stand apart leave places in the bar where the time left cannot be written. The slots around such places
    /// become one group, so a bar line never falls there. A tuplet group that is there already is never split.
    /// </summary>
    private static void JoinAcrossOddPlaces(List<Slot> queue, int firstOfBar)
    {
        int place = 0;
        int start = firstOfBar;
        bool hasOddPlace = false;
        for (int index = firstOfBar; index < queue.Count; index++)
        {
            place += queue[index].Ticks;
            bool isOdd = BeatChunker.RestPieces(place).Sum(piece => piece.Ticks) != place;
            hasOddPlace |= isOdd;
            var group = queue[index].Group;
            bool isInsideGroup = group is not null && index + 1 < queue.Count && queue[index + 1].Group == group;
            if (isOdd || isInsideGroup)
            {
                continue;
            }

            if (hasOddPlace)
            {
                Join(queue, start, index);
            }

            start = index + 1;
            hasOddPlace = false;
        }
    }

    private static void Join(List<Slot> queue, int first, int last)
    {
        var joined = new object();
        for (int index = first; index <= last; index++)
        {
            queue[index] = queue[index] with { Group = joined };
        }
    }

    /// <summary>
    /// The beats of the bar (from <paramref name="firstOfBar"/> in the queue) that get a new length: a shorter beat is followed
    /// by rests for its lost time, a longer one takes its extra time from the plain rests right after it in the bar.
    /// </summary>
    private void GiveNewLengths(List<Slot> queue, int firstOfBar)
    {
        for (int index = firstOfBar; index < queue.Count; index++)
        {
            var slot = queue[index];
            if (slot.Old is not null && restRuns.TryGetValue(slot.Old, out var run))
            {
                index = GiveRunPieces(queue, index, run);
                continue;
            }

            if (slot.Old is null || !newLengths.TryGetValue(slot.Old, out var length))
            {
                continue;
            }

            int ticks = RhythmCommand.Ticks(length.Duration, length.Dots);
            queue[index] = slot with { Duration = length.Duration, Dots = length.Dots, Ticks = ticks };
            int extra = ticks - slot.Ticks;
            if (extra < 0)
            {
                queue.InsertRange(index + 1, RestSlots(-extra));
            }

            TakeFromRestsAfter(queue, index, extra);
        }
    }

    /// <summary>Puts the new rests of a run in its place (the first rest stays, with its marks) and returns the place of the last one.</summary>
    private int GiveRunPieces(List<Slot> queue, int index, RestRun run)
    {
        var old = queue.GetRange(index, run.Count);
        queue.RemoveRange(index, run.Count);
        var pieces = run.Pieces.Select((piece, number) =>
            new Slot(number == 0 ? old[0].Old : null, piece.Duration, piece.Dots, RhythmCommand.Ticks(piece.Duration, piece.Dots))).ToList();
        queue.InsertRange(index, pieces);
        int last = index + pieces.Count - 1;
        TakeFromRestsAfter(queue, last, pieces.Sum(piece => piece.Ticks) - old.Sum(rest => rest.Ticks));
        return last;
    }

    private void TakeFromRestsAfter(List<Slot> queue, int index, int extra)
    {
        while (extra > 0 && index + 1 < queue.Count && IsFreeRest(queue[index + 1]))
        {
            var rest = queue[index + 1];
            queue.RemoveAt(index + 1);
            int taken = Math.Min(rest.Ticks, extra);
            extra -= taken;
            queue.InsertRange(index + 1, RestSlots(rest.Ticks - taken));
        }
    }

    /// <summary>A rest a longer beat may take time from: a plain rest that is not itself getting a new length.</summary>
    private bool IsFreeRest(Slot slot) => slot.IsRest && slot.Group is null && (slot.Old is null || !newLengths.ContainsKey(slot.Old));

    private bool HasNewLength(Bar bar) => voiceIndex < bar.Voices.Count && bar.Voices[voiceIndex].Beats.Any(newLengths.ContainsKey);

    /// <summary>"Bar 3 of Guitar": names the place in a refusal.</summary>
    private static string BarName(Bar bar)
    {
        var track = bar.Staff.Track;
        string trackName = string.IsNullOrWhiteSpace(track.Name) ? $"track {track.Index + 1}" : track.Name;
        return $"Bar {bar.Index + 1} of {trackName}";
    }

    /// <summary>The voice of the bar has no notes (or is an empty voice).</summary>
    private bool IsSilent(Bar bar) => voiceIndex >= bar.Voices.Count || bar.Voices[voiceIndex].Beats.All(LengthenIntoGapsCommand.HasNothingToPlay);

    internal static bool IsTuplet(Beat beat) => beat.TupletNumerator > 1 || beat.TupletDenominator > 1;

    internal static bool IsSameTuplet(Beat first, Beat second) =>
        first.TupletNumerator == second.TupletNumerator && first.TupletDenominator == second.TupletDenominator;

    private static IEnumerable<Slot> RestSlots(int ticks) =>
        BeatChunker.RestPieces(ticks).Select(piece => new Slot(null, piece.Duration, piece.Dots, piece.Ticks));

    /// <summary>
    /// The pieces of a note's time (lengths as for rests): with <paramref name="keepsOld"/> the first piece keeps the song's
    /// own beat (with a new length), every other piece is a copy of it, tied to the piece before.
    /// </summary>
    private static List<Slot> NotePieces(Slot slot, int ticks, bool keepsOld)
    {
        var pieces = BeatChunker.RestPieces(ticks).Select(piece => new Slot(null, piece.Duration, piece.Dots, piece.Ticks, CopyOf: slot.Source)).ToList();
        if (keepsOld && slot.Old is not null && pieces.Count > 0)
        {
            pieces[0] = pieces[0] with { Old = slot.Old, CopyOf = null };
        }

        return pieces;
    }

    /// <summary>The song's own beats the layout changes (a new length, or cut into tied pieces), taken before the change for the undo.</summary>
    private List<Beat> ChangedOldBeats()
    {
        var slots = layout.SelectMany(slotsOfBar => slotsOfBar).ToList();
        return slots.Where((slot, index) => slot.Old is not null
                && (slot.Old.Duration != slot.Duration || (int)slot.Old.Dots != slot.Dots || GoesOnIn(slot, slots.ElementAtOrDefault(index + 1))
                    // A join to the next beat goes when that one becomes a quarter.
                    || slot.Old.BeamingMode == BeatBeamingMode.ForceMergeWithNext))
            .Select(slot => slot.Old!).ToList();
    }

    /// <summary>A slot goes on in the next slot: the note is cut there and its pieces are tied.</summary>
    private static bool GoesOnIn(Slot slot, Slot? next) => next?.CopyOf is not null && next.CopyOf == slot.Source;

    private void Write()
    {
        var ids = new IdSource(bars[0].Staff.Track.Score);
        var slots = layout.SelectMany(slotsOfBar => slotsOfBar).ToList();
        var copies = new List<Beat>();
        var made = new List<Beat>();
        var relengthened = new List<Beat>();
        // A new rest is as loud as the last note before it (the note typed on it in insert mode, too).
        var loudness = RestLoudness.At(bars[0].Voices[voiceIndex], 0);
        foreach (var slot in slots)
        {
            var beat = slot.Old ?? (slot.CopyOf is null ? new Beat { Dynamics = loudness } : TiedCopy(slot.CopyOf, copies));
            loudness = beat.Notes.Count > 0 ? beat.Dynamics : loudness;
            if (slot.Old is null || beat.Duration != slot.Duration)
            {
                relengthened.Add(beat);
            }

            beat.Duration = slot.Duration;
            beat.Dots = slot.Dots;
            if (slot.Old is null)
            {
                beat.Id = ids.TakeBeatId();
            }

            made.Add(beat);
        }

        int at = 0;
        for (int number = 0; number < layout.Count; number++)
        {
            Fill(bars[number].Voices[voiceIndex], made.GetRange(at, layout[number].Count));
            at += layout[number].Count;
        }

        PutIn.Clear();
        PutIn.AddRange(made.Where((_, index) => slots[index].IsPutIn));

        // The pieces of a cut note all name the same source beat; new rests have none.
        CutPieces.ShareBySource(slots.Zip(made, (slot, beat) => (slot.Source, beat)));
        relengthened.ForEach(BeamTool.AfterNewLength);

        // The new rests (the beat of insert mode, too) join the hairpin or octave line that runs on both sides of them.
        RhythmCommand.GiveRunningMarks(made.Where((_, index) => slots[index].Source is null).ToHashSet());

        NoteCommand.RenumberCopiedNotes(copies, ids);
    }

    /// <summary>A copy of the beat whose notes are tied from the piece before; <see cref="CutPieces"/> takes off what stays on the first piece.</summary>
    private static Beat TiedCopy(Beat source, List<Beat> copies)
    {
        var copy = BeatSnapshot.Copy(source);
        copy.Automations.Clear(); // a sound, volume or pan change stays at its time, on the first piece
        foreach (var note in copy.Notes)
        {
            note.IsTieDestination = true;
            note.TieOrigin = null;
            note.TieDestination = null;
            NoteLength.ForgetExactLength(note);
        }

        copies.Add(copy);
        return copy;
    }

    private static void Fill(Voice voice, List<Beat> beats)
    {
        voice.Beats.Clear();
        foreach (var beat in beats)
        {
            beat.Voice = voice;
            voice.Beats.Add(beat);
        }

        RhythmCommand.Renumber(voice, 0);
    }
}
