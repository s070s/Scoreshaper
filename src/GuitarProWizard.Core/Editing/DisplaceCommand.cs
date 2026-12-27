using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>What happens to the music that is pushed past the end (later shift) or the start (earlier shift) of the selection.</summary>
public enum DisplaceEdge
{
    /// <summary>It comes round on the other side, as if the selection were a circle.</summary>
    Wrap,

    /// <summary>It is cut off; the opened space is filled with rests.</summary>
    Cut,
}

/// <summary>
/// Rhythmic displacement: the selected music moves later (positive shift) or earlier (negative) by a number of ticks inside its own range. Each voice
/// of each staff is moved on its own, from its first to its last selected beat (the beats between them move too); music outside the range, and the bar lines,
/// stay. The space that opens (the start for a later shift, the end for an earlier one) is filled with rests. What passes the edge wraps round to the
/// other side (a note that crosses the edge is split there into two notes) or is cut off, as the edge choice says. A beat that crosses a bar line is cut
/// at it into tied pieces. Pitch, string and fret never change, so no beat can be skipped. A tuplet group moves as one piece and a grace note goes with
/// the start of its note; a bar line or edge exactly in the middle of a group writes it as two groups of half the note value. Refused: a selection with
/// only part of a tuplet, a tuplet that is not complete, a bar line or edge anywhere else in one, a tie that
/// reaches out of the range (the tools built on this one keep the first beat first, so they allow a tie over either edge, <see cref="KeepsFirstBeat"/>), a shift that leaves nothing (cut) or turns the range all the way round (wrap), a length that cannot be written.
/// A slide, hammer-on or pull-off whose next note is no longer the next note is dropped and counted in the message. Undo puts every beat back.
/// </summary>
public class DisplaceCommand(IReadOnlyList<SelectedItem> items, int shiftTicks, DisplaceEdge edge) : IEditCommand, ICarriesMarks
{
    /// <summary>The displaced music of one voice: its bars, and its beats in their original order.</summary>
    private sealed record VoiceRange(List<Bar> Bars, int VoiceIndex, List<Beat> Beats, Follow? Follow = null);

    /// <summary>A voice that goes along with a selected one: its music from <paramref name="At"/> on moves by <paramref name="By"/> ticks.</summary>
    private sealed record Follow(int At, int By);

    private sealed record VoicePlan(VoiceRange Range, List<List<Piece>> PerBar, int MovedBy);

    /// <summary>A note that is held from <paramref name="Origin"/> over an edge of the changed bars.</summary>
    private sealed record HeldOn(Note Held, Note Origin, HeldSound Sound);

    private readonly List<string> stayedVoices = [];

    private HeldChanges? heldChanges;
    private HeldFermatas? heldFermatas;
    private HeldRestMarks? restMarks;
    private KeptSwing? keptSwing;
    private readonly FilledRestVoices restVoices = new();
    private readonly WrittenRepeats repeats = new();
    // The selected items with every beat of a bar that was written out; null until then.
    private List<SelectedItem>? wholeItems;

    /// <summary>
    /// A stretch of the new music: the beat it comes from (null = a new rest), where it starts in the range and how long it is, in ticks. <paramref name="Whole"/>
    /// holds the pieces that are written as they are (a tuplet group, grace notes). <paramref name="IsRemainder"/> marks the second part of a note
    /// that wraps round: the tail of the note, not its start. <paramref name="GoesOn"/> marks a further piece of the note before, tied to it.
    /// <paramref name="StaysInOneBar"/> marks a stretch that no bar line may cut.
    /// </summary>
    protected sealed record Span(Beat? Source, int Start, int Length, IReadOnlyList<Piece>? Whole = null, bool IsRemainder = false, bool GoesOn = false, bool StaysInOneBar = false);

    /// <summary>A beat of the new order: the beat it comes from (null = a new rest), its written length, and whether it continues a beat cut at a bar line (tied to the piece before).</summary>
    protected sealed record Piece(Beat? Source, Duration Duration, int Dots, bool IsContinuation, bool IsRemainder = false);

    private BeatSnapshot? snapshot;
    private List<(Voice Voice, int BeatCount)> voiceSizes = [];
    private List<Bar> bars = [];
    private int droppedLinks;

    /// <summary>After Apply: "" or how many slides and hammer-ons were taken off.</summary>
    internal string LostLinksSentence => LooseJoins.Sentence(droppedLinks);

    public virtual string Description => "Rhythmic displacement";

    /// <summary>True for a tool that leaves the first beat of its range where it is: a note held over an edge of the range does not refuse it.</summary>
    protected virtual bool KeepsFirstBeat => false;

    /// <summary>True for a tool that moves the later music of a voice that only rests in the selection along with the selected voice.</summary>
    protected virtual bool TakesRestingVoices => false;

    /// <summary>Set while one voice is laid out: by how many ticks its later music moves (negative: earlier).</summary>
    protected int MovedBy { get; set; }

    /// <summary>
    /// Notes behind bars that a command added before them, each with the note it was held from: read before the bars went in (linking them then loses the tie).
    /// </summary>
    protected List<(Note Held, Note Origin)> HeldOverAddedBars { get; } = [];

    /// <summary>After Apply: "" or how many held notes are struck again.</summary>
    internal string StruckSentence { get; private set; } = "";

    /// <summary>The selected items, for a command that builds on this one.</summary>
    protected IReadOnlyList<SelectedItem> Items => wholeItems ?? items;

    /// <summary>What a command that builds on this one says after it succeeded (added to the sentence about dropped links).</summary>
    protected string Note { get; set; } = "";

    /// <summary>Set while the music is laid out: the sentence that refuses the change, "" when all is well.</summary>
    protected string SpanProblem { get; set; } = "";

    /// <summary>Set while one voice is laid out: why it has nothing to do. Such a voice is left out; the change is refused only when every voice has nothing to do.</summary>
    protected string NothingToDo { get; set; } = "";

    /// <summary>"" or what to say when the music has its places already, for a tool that then changes nothing.</summary>
    protected virtual string UnchangedSentence => "";

    /// <summary>The word the refusals use for what happens to the music.</summary>
    protected virtual string Verb => "displaced";

    /// <summary>True for a command that lays a tuplet group, and a grace note with its main note, as one piece; the others refuse them.</summary>
    protected virtual bool MovesGroupsWhole => true;

    /// <summary>True for a command that may write a group as two when a bar line or an edge lies exactly in its middle (and cut a note after a grace note).</summary>
    protected virtual bool SplitsGroups => true;

    /// <summary>True for a command that uses up rests: their text, chord name and lyrics are handed on.</summary>
    protected virtual bool HandsOverRestMarks => false;

    /// <summary>True for a command that moves the music after a rest up to it.</summary>
    protected virtual bool ClosesGaps => false;

    private const string MarksStayed = "Tempo changes, sections, repeat signs and time signatures stayed on their bars.";

    /// <summary>True for a tool that moves the later music of the whole band over the bars: it says so when marks of those bars did not go along.</summary>
    protected virtual bool SaysWhenMarksStay => false;

    /// <summary>"" or why the groups of these beats cannot move whole into these bars. Changes nothing.</summary>
    protected virtual string GroupProblem(List<Beat> beats, List<Bar> rangeBars) => "";

    public virtual EditResult Apply(Score score)
    {
        FillSilentBars(score);
        var result = Move(score);
        if (result.Success)
        {
            restVoices.GiveBack();
        }
        else
        {
            restVoices.Undo();
            repeats.Undo();
        }

        return repeats.AddTo(result);
    }

    /// <summary>Gives every selected voice rests in the bars of its range that do not use it. A command that counts the music before it moves it calls this first.</summary>
    protected void FillSilentBars(Score score)
    {
        foreach (var voice in items.Select(item => item.Position).GroupBy(position => (position.Track, position.Staff, position.Voice)))
        {
            var staff = score.Tracks.ElementAtOrDefault(voice.Key.Track)?.Staves.ElementAtOrDefault(voice.Key.Staff);
            if (staff is null)
            {
                continue;
            }

            var (first, last) = BarsToFill(staff, voice.Key.Voice, voice.Min(position => position.Bar), voice.Max(position => position.Bar));
            // A bar with a percent sign among them would get the moved music and not play it.
            repeats.Write(staff.Bars.Skip(first).Take(last - first + 1));
            restVoices.Fill(staff, voice.Key.Voice, first, last);
        }

        wholeItems = repeats.WholeBars(score, items);
    }

    /// <summary>The voices of the staff that have notes in these bars and are not selected.</summary>
    protected List<int> UnselectedVoices(Staff staff, int firstBar, int lastBar)
    {
        var selected = items.Select(item => item.Position)
            .Where(position => position.Track == (int)staff.Track.Index && position.Staff == (int)staff.Index)
            .Select(position => position.Voice).ToHashSet();
        return [.. staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1).SelectMany(bar => bar.Voices)
            .Where(voice => !selected.Contains((int)voice.Index) && voice.Beats.Any(beat => beat.Notes.Count > 0))
            .Select(voice => (int)voice.Index).Distinct().Order()];
    }

    /// <summary>Whether a note of the beat, which starts at <paramref name="start"/>, sounds between the two times.</summary>
    protected static bool SoundsWithin(Beat beat, double start, double from, double to)
    {
        if (beat.Notes.Count == 0)
        {
            return false;
        }

        bool startsInside = start >= from - BarRules.TickTolerance && start < to - BarRules.TickTolerance;
        bool reachesIn = start < from && start + BarRules.WrittenLength(beat) > from + BarRules.TickTolerance;
        return startsInside || reachesIn;
    }

    /// <summary>The time each beat of the voice starts at, in ticks from the first of these bars, in one pass.</summary>
    protected static Dictionary<Beat, double> TimesOf(List<Bar> rangeBars, int voiceIndex, Func<Bar, double> lengthOf)
    {
        var times = new Dictionary<Beat, double>(ReferenceEqualityComparer.Instance);
        double barStart = 0;
        foreach (var bar in rangeBars)
        {
            double time = barStart;
            foreach (var beat in bar.Voices.ElementAtOrDefault(voiceIndex)?.Beats ?? [])
            {
                times[beat] = time;
                time += BarRules.WrittenLength(beat);
            }

            barStart += lengthOf(bar);
        }

        return times;
    }

    /// <summary>
    /// Whether a voice that goes along has to stay after all: it sounds between <paramref name="from"/> and <paramref name="to"/>, or a tuplet with
    /// notes lies across the place where its music would be parted, or its last note would be moved past <paramref name="end"/>.
    /// </summary>
    protected static bool MustStay(Dictionary<Beat, double> times, double from, double to, int movedBy, double end)
    {
        double keptTo = to + Math.Min(movedBy, 0);
        bool IsAcross(List<Beat> block) => MovedBlocks.IsTupletGroup(block) && block.Any(beat => beat.Notes.Count > 0)
            && times[block[0]] < to - BarRules.TickTolerance && times[block[0]] + MovedBlocks.LengthOf(block) > keptTo + BarRules.TickTolerance;
        bool IsPushedOut(Beat beat) => beat.Notes.Count > 0 && times[beat] >= to - BarRules.TickTolerance
            && times[beat] + BarRules.WrittenLength(beat) + movedBy > end + BarRules.TickTolerance;
        return times.Keys.Any(beat => SoundsWithin(beat, times[beat], from, to) || IsPushedOut(beat))
            || MovedBlocks.Of(times.Keys.OrderBy(beat => times[beat]).ThenBy(beat => beat.Voice.Bar.Index).ThenBy(beat => beat.Index)).Any(IsAcross);
    }

    /// <summary>True for a bar that a voice takes as room for longer notes: it has nothing in it.</summary>
    protected virtual bool IsRoomFor(Bar bar, int voiceIndex) => false;

    /// <summary>Takes the rests of <see cref="FillSilentBars"/> away again, for a command that stops before the music moves.</summary>
    protected void TakeBackSilentBars()
    {
        restVoices.Undo();
        repeats.Undo();
    }

    /// <summary>The bars the range of a voice takes in: the selected ones here; a command that reaches further says so.</summary>
    protected virtual (int First, int Last) BarsToFill(Staff staff, int voiceIndex, int firstSelectedBar, int lastSelectedBar) =>
        (firstSelectedBar, lastSelectedBar);

    private EditResult Move(Score score)
    {
        Note = "";
        SpanProblem = "";
        StruckSentence = "";
        stayedVoices.Clear();
        string settingsProblem = CheckSettings();
        if (settingsProblem.Length > 0)
        {
            return EditResult.Refused(settingsProblem);
        }

        var ranges = new List<VoiceRange>();
        string problem = FindRanges(score, ranges);
        // Asked for every voice first: a group that cannot move refuses the change, whatever else a voice would refuse.
        for (int index = 0; index < ranges.Count && problem.Length == 0; index++)
        {
            problem = GroupProblem(ranges[index].Beats, ranges[index].Bars);
        }

        var plans = new List<VoicePlan>();
        string idleSentence = "";
        for (int index = 0; index < ranges.Count && problem.Length == 0; index++)
        {
            var perBar = new List<List<Piece>>();
            NothingToDo = "";
            MovedBy = 0;
            problem = CheckRange(ranges[index]);
            problem = problem.Length > 0 ? problem : Layout(ranges[index], perBar);
            if (NothingToDo.Length > 0)
            {
                idleSentence = NothingToDo;
            }
            else
            {
                plans.Add(new VoicePlan(ranges[index], perBar, MovedBy));
            }
        }

        var resting = problem.Length == 0 && TakesRestingVoices ? RestingRanges(plans, ranges) : [];
        for (int index = 0; index < resting.Count && problem.Length == 0; index++)
        {
            var perBar = new List<List<Piece>>();
            problem = GroupProblem(resting[index].Beats, resting[index].Bars);
            problem = problem.Length > 0 ? problem : CheckRange(resting[index]);
            problem = problem.Length > 0 ? problem : Layout(resting[index], perBar);
            plans.Add(new VoicePlan(resting[index], perBar, 0));
        }

        if (problem.Length == 0 && plans.Count == 0)
        {
            problem = idleSentence;
        }

        if (problem.Length == 0 && UnchangedSentence.Length > 0 && plans.All(IsAsItIs))
        {
            problem = UnchangedSentence;
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var changedRanges = plans.Select(plan => plan.Range).ToList();
        var heldOn = HeldOverAddedBars.Select(tie => new HeldOn(tie.Held, tie.Origin, HeldBend.Read(tie.Held))).Concat(changedRanges.SelectMany(HeldOutOf)).DistinctBy(tie => tie.Held).ToList();
        // The note before a range may stand bars back, behind rests: a mark on it can go too, so it is saved for the undo.
        var neighbours = changedRanges.SelectMany(range => new[] { BarRules.BeatBefore(range.Beats[0]), LastWithNotes(BarRules.BeatBefore(range.Beats[0])), range.Beats[^1].NextBeat })
            .Concat(heldOn.Select(tie => tie.Held.Beat)).OfType<Beat>().ToList();
        var leading = NotesLeadingIn(changedRanges);
        neighbours.AddRange(leading.Select(note => note.Beat));
        var voices = changedRanges.SelectMany(range => range.Bars.Select(bar => bar.Voices[range.VoiceIndex])).Distinct().ToList();
        snapshot = BeatSnapshot.Take(voices.SelectMany(voice => voice.Beats).Concat(neighbours).Distinct());
        voiceSizes = voices.Select(voice => (voice, voice.Beats.Count)).ToList();
        bars = snapshot.Bars.Concat(voices.Select(voice => voice.Bar)).Distinct().ToList();
        droppedLinks = 0;
        // A note in the bar before must keep its second note; the others only have to stay near enough.
        var links = KeptLinks.Take(voices.SelectMany(voice => voice.Beats).Concat(neighbours).Distinct(), (note, _) => leading.Contains(note));
        heldChanges = KeepsChangesAtTheirTime ? HeldChanges.Take(voices.Select(voice => voice.Bar)) : null;
        heldFermatas = HeldFermatas.Take(bars);
        restMarks = HandsOverRestMarks ? HeldRestMarks.Take(voices) : null;

        keptSwing = KeptSwing.Take(bars);
        ChangeExactValues();
        var lengths = WrittenLengths.Of(voices.SelectMany(voice => voice.Beats));
        var copiedFrom = new List<(Beat Copy, Beat Source)>();
        var copies = new List<Beat>();
        double nextBeatId = RhythmCommand.NextBeatId(voices[0]);
        foreach (var plan in plans)
        {
            Commit(plan.Range, plan.PerBar, copies, copiedFrom, ref nextBeatId);
        }

        HoldOrStrike(heldOn, plans);

        NoteCommand.RenumberCopiedNotes(copies, new IdSource(score));
        if (heldChanges is not null)
        {
            // A sound, volume or pan change stays with the first piece of a beat; the copies of Repeat selected keep theirs.
            copies.ForEach(copy => copy.Automations.Clear());
            heldChanges.Place(isBehindLongNotes: IsBehindLongNotes);
        }

        heldFermatas.Place();
        links.LeaveOutTakenOff();
        BarRules.Finish(bars);
        var parted = links.TakeOffParted();
        droppedLinks += parted.Count;
        if (parted.Count > 0)
        {
            BarRules.Finish(bars);
        }

        string barProblem = BarRules.Check(bars, before: snapshot.Faults);
        if (barProblem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(barProblem);
        }

        keptSwing.Settle(bars, KeepsTheirSwing);
        StruckSentence = Struck(heldOn);
        lengths.ForgetWhereChanged();
        lengths.ForgetOnCopies(copiedFrom);
        var saidOfMarks = restMarks?.Place(ClosesGaps) ?? [];
        NoteCommand.RefreshBars(bars);
        var result = EditResult.Done(bars.Select(bar => (int)bar.Index).ToList());
        string dropped = LooseJoins.Sentence(droppedLinks);
        var sentences = new[] { dropped, StruckSentence, Note, StayedMarks(score) }.Concat(stayedVoices).Concat(saidOfMarks);
        string message = string.Join(" ", sentences.Where(sentence => sentence.Length > 0));
        return message.Length == 0 ? result : result with { Message = message };
    }

    /// <summary>The notes in the bar before a range, in its voice, that slide or hammer on to a note of the range.</summary>
    private static HashSet<Note> NotesLeadingIn(List<VoiceRange> ranges)
    {
        var found = new HashSet<Note>();
        foreach (var range in ranges)
        {
            var inRange = range.Beats.ToHashSet();
            var barBefore = range.Bars[0].PreviousBar;
            var beatsBefore = barBefore?.Voices.ElementAtOrDefault(range.VoiceIndex)?.Beats ?? [];
            found.UnionWith(beatsBefore.SelectMany(beat => beat.Notes)
                .Where(note => LooseJoins.TargetOf(note) is { } target && inRange.Contains(target.Beat)));
        }

        return found;
    }

    /// <summary>Whether every bar would hold the beats it holds now, with their lengths.</summary>
    private static bool IsAsItIs(VoicePlan plan)
    {
        var beatsByBar = plan.Range.Beats.ToLookup(beat => beat.Voice.Bar, ReferenceEqualityComparer.Instance);
        return plan.Range.Bars.Select((bar, index) => IsAsItIs(plan.PerBar[index], beatsByBar[bar].ToList())).All(isSame => isSame);
    }

    private static bool IsAsItIs(List<Piece> pieces, List<Beat> beats) =>
        pieces.Count == beats.Count && pieces.Zip(beats).All(pair => IsAsItIs(pair.First, pair.Second));

    private static bool IsAsItIs(Piece piece, Beat beat)
    {
        bool isSameBeat = piece.Source is null ? beat.Notes.Count == 0 && !beat.IsEmpty : piece.Source == beat;
        return isSameBeat && !piece.IsContinuation && piece.Duration == beat.Duration && piece.Dots == (int)beat.Dots;
    }

    private string StayedMarks(Score score)
    {
        // With only some tracks selected the others stay too, so the marks still fit them.
        bool isEveryTrack = Items.Select(item => item.Position.Track).Distinct().Count() == score.Tracks.Count;
        if (!SaysWhenMarksStay || !isEveryTrack)
        {
            return "";
        }

        int lastSelected = Items.Max(item => item.Position.Bar);
        // Marks further on than the changed bars stand beside music that did not move.
        int lastChanged = bars.Max(bar => (int)bar.Index);
        bool hasRepeatEnd = score.MasterBars[lastSelected].RepeatCount > 0;
        bool hasMarkBehind = score.MasterBars.Skip(lastSelected + 1).Take(lastChanged - lastSelected).Any(HasMark);
        return hasRepeatEnd || hasMarkBehind ? MarksStayed : "";
    }

    private static bool HasMark(MasterBar masterBar)
    {
        var before = masterBar.PreviousMasterBar!;
        bool changesTime = masterBar.TimeSignatureNumerator != before.TimeSignatureNumerator || masterBar.TimeSignatureDenominator != before.TimeSignatureDenominator;
        bool hasRepeatSign = masterBar.IsRepeatStart || masterBar.RepeatCount > 0;
        return changesTime || hasRepeatSign || masterBar.TempoAutomations.Count > 0 || SectionMarker.Of(masterBar).HasSection;
    }

    /// <summary>The notes of the range that are held on into a beat behind it.</summary>
    private static List<HeldOn> HeldOutOf(VoiceRange range)
    {
        var inside = range.Beats.ToHashSet();
        return [.. range.Beats.SelectMany(beat => beat.Notes)
            .Where(note => note.TieDestination is { } held && !inside.Contains(held.Beat))
            .Select(note => new HeldOn(note.TieDestination!, note, HeldBend.Read(note.TieDestination!)))];
    }

    /// <summary>A note stays held only when the note it is held from still ends right before it, as the last beat of its new range.</summary>
    private static void HoldOrStrike(List<HeldOn> heldOn, List<VoicePlan> plans)
    {
        var lastBeats = plans.Select(plan => plan.PerBar.SelectMany(pieces => pieces).LastOrDefault()?.Source).OfType<Beat>().ToHashSet();
        foreach (var (held, origin, sound) in heldOn)
        {
            bool stays = lastBeats.Contains(origin.Beat);
            held.IsTieDestination = stays;
            held.TieOrigin = null;
            if (!stays)
            {
                origin.TieDestination = null;
                HeldBend.Strike(held, sound);
            }
        }
    }

    private static string Struck(List<HeldOn> heldOn)
    {
        var struck = heldOn.Where(tie => !tie.Held.IsTieDestination).ToList();
        if (struck.Count == 0)
        {
            return "";
        }

        var names = struck.Select(tie => ArrangeIntoBarsCommand.NameOf(tie.Held.Beat.Voice.Bar.Staff.Track)).Distinct();
        string notes = struck.Count == 1 ? "held note is" : "held notes are";
        return $"{struck.Count} {notes} struck again after the changed bars ({string.Join(", ", names)}).";
    }

    /// <summary>
    /// For each staff: the other voices that rest from the first to the last selected beat and have notes behind it go along with the lowest selected voice.
    /// A voice that sounds there stays, and is named.
    /// </summary>
    private List<VoiceRange> RestingRanges(List<VoicePlan> plans, List<VoiceRange> selected)
    {
        var resting = new List<VoiceRange>();
        foreach (var staffPlans in plans.GroupBy(plan => plan.Range.Bars[0].Staff))
        {
            var lead = staffPlans.MinBy(plan => plan.Range.VoiceIndex)!;
            if (lead.MovedBy == 0)
            {
                continue;
            }

            var bars = lead.Range.Bars;
            foreach (int voiceIndex in UnselectedVoices(staffPlans.Key, (int)bars[0].Index, (int)bars[^1].Index))
            {
                var range = RestingRange(lead, voiceIndex);
                if (range is not null)
                {
                    resting.Add(range);
                }
            }
        }

        return resting;
    }

    /// <summary>The range with which this voice goes along, or null when it stays.</summary>
    private VoiceRange? RestingRange(VoicePlan lead, int voiceIndex)
    {
        var bars = lead.Range.Bars;
        // The voice may not use some of the bars: they get rests, which are taken away again where nothing else lands.
        restVoices.Fill(bars[0].Staff, voiceIndex, (int)bars[0].Index, (int)bars[^1].Index);
        var beats = bars.SelectMany(bar => bar.Voices[voiceIndex].Beats).ToList();
        double LengthOf(Bar bar) => CapacityOf(bar, bar.Voices[voiceIndex].Beats);
        var times = TimesOf(bars, voiceIndex, LengthOf);
        var leadTimes = TimesOf(bars, lead.Range.VoiceIndex, LengthOf);
        var selected = SelectedIn(lead.Range.Beats);
        double from = leadTimes[selected[0]];
        double to = leadTimes[selected[^1]] + BarRules.WrittenLength(selected[^1]);
        // Notes in a bar the selected voice only takes as room are in time with the music behind it, which does not move.
        bool playsInRoom = bars.Any(bar => IsRoomFor(bar, lead.Range.VoiceIndex) && bar.Voices[voiceIndex].Beats.Any(beat => beat.Notes.Count > 0));
        if (playsInRoom || MustStay(times, from, to, lead.MovedBy, bars.Sum(LengthOf)))
        {
            var track = bars[0].Staff.Track;
            stayedVoices.Add($"Voice {voiceIndex + 1} of {ArrangeIntoBarsCommand.NameOf(track)} was not selected and stayed where it was.");
            return null;
        }

        bool hasNotesBehind = beats.Any(beat => beat.Notes.Count > 0 && times[beat] >= to - BarRules.TickTolerance);
        return hasNotesBehind ? new VoiceRange(bars, voiceIndex, beats, new Follow((int)Math.Round(to), lead.MovedBy)) : null;
    }

    /// <summary>The music of a voice that goes along: one change at <see cref="Follow.At"/>, where rests go in or are taken out.</summary>
    private List<Span> FollowSpans(List<Beat> beats, int total, Follow follow)
    {
        var unmoved = new List<Span>();
        int start = 0;
        foreach (var block in MovedBlocks.Of(beats))
        {
            start = AddBlock(unmoved, block, start);
        }

        // Rests taken out are those right before the place.
        int keptTo = follow.At + Math.Min(follow.By, 0);
        var filled = new List<Span>();
        int cursor = 0;
        foreach (var span in unmoved)
        {
            int end = span.Start + span.Length;
            int from = span.Start >= follow.At ? span.Start + follow.By : Math.Min(span.Start, keptTo);
            int to = span.Length == 0 ? from : end > follow.At ? end + follow.By : Math.Min(end, keptTo);
            // Only rests can reach past the end or lie across the place: a voice with notes there stays (MustStay).
            to = Math.Min(to, total);
            bool isGone = span.Length > 0 && (to <= from || (span.Whole is not null && to - from != span.Length));
            if (!isGone)
            {
                AddRest(filled, cursor, from);
                filled.Add(span with { Start = from, Length = to - from });
                cursor = to;
            }
        }

        AddRest(filled, cursor, total);
        return filled;
    }

    /// <summary>The notes whose swing a tool has set itself, so it stays as it is; null for none.</summary>
    protected virtual IReadOnlySet<Note>? KeepsTheirSwing => null;

    /// <summary>
    /// For a tool that changes how long beats are: it changes the exact values of their notes here, after the old ones are saved for Undo and before
    /// beats cut at a bar line are copied.
    /// </summary>
    protected virtual void ChangeExactValues()
    {
    }

    public virtual void Undo(Score score)
    {
        restVoices.Reopen();
        keptSwing?.Undo();
        keptSwing = null;
        restMarks?.Undo();
        restMarks = null;
        heldChanges?.Undo();
        heldChanges = null;
        foreach (var (voice, beatCount) in voiceSizes)
        {
            while (voice.Beats.Count > beatCount)
            {
                voice.Beats.RemoveAt(voice.Beats.Count - 1);
            }

            while (voice.Beats.Count < beatCount)
            {
                voice.Beats.Add(new Beat());
            }
        }

        snapshot!.Restore();
        heldFermatas?.Undo();
        heldFermatas = null;
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);

        restVoices.Undo();
        repeats.Undo();
    }

    /// <summary>One range per voice: the beats from its first to its last selected beat, over the bars between.</summary>
    private string FindRanges(Score score, List<VoiceRange> ranges)
    {
        if (items.Count == 0)
        {
            return "Select notes or rests first.";
        }

        var voices = Items.Select(item => item.Position).Distinct().GroupBy(position => (position.Track, position.Staff, position.Voice));
        foreach (var voice in voices)
        {
            var ordered = voice.OrderBy(position => position.Bar).ThenBy(position => position.Beat).ToList();
            var first = Selection.Find(score, ordered[0]);
            var last = Selection.Find(score, ordered[^1]);
            if (first is null || last is null)
            {
                return "A selected beat is no longer in the song.";
            }

            string problem = CollectRange(first, last, voice.Key.Voice, ranges);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    /// <summary>A sound, volume or pan change stays at its time in the bar; the tools that move bar lines or the marks themselves leave it on its beat.</summary>
    protected virtual bool KeepsChangesAtTheirTime => true;

    /// <summary>True for a tool that repeats music: a copy of a beat is played again, so it keeps the marks of the beat.</summary>
    protected virtual bool RepeatsMusic => false;

    /// <summary>For a tool that makes notes longer: a change under a longer note goes behind it.</summary>
    protected virtual bool IsBehindLongNotes => false;

    /// <summary>The first beat of the range for the first selected beat: itself here; a command that works on whole bars starts at the bar start.</summary>
    protected virtual Beat FirstBeatOf(Beat firstSelected) => firstSelected;

    /// <summary>How many ticks a bar of the range holds: the music of the range in it here; a command that fills the bars to their time signature says that.</summary>
    protected virtual int CapacityOf(Bar bar, IEnumerable<Beat> rangeBeatsInBar) => (int)Math.Round(rangeBeatsInBar.Sum(beat => BarRules.WrittenLength(beat)));

    /// <summary>The last beat of the range for the last selected beat: itself here; a command that moves the music after the selection too reaches further.</summary>
    protected virtual Beat LastBeatOf(Beat lastSelected) => lastSelected;

    /// <summary>"" when the settings can work, else the refusal sentence.</summary>
    protected virtual string CheckSettings() => shiftTicks == 0 ? "Give a shift of one step or more, later or earlier." : "";

    /// <summary>"" when the shift can work on a range of this many ticks, else the refusal sentence.</summary>
    protected virtual string CheckShift(int total)
    {
        if (edge == DisplaceEdge.Cut && Math.Abs(shiftTicks) >= total)
        {
            return "The shift is as long as the selection or longer, so nothing would be left. Use a shorter shift, or wrap round.";
        }

        return edge == DisplaceEdge.Wrap && shiftTicks % total == 0 ? "The shift turns the selection all the way round, so nothing changes." : "";
    }

    private string CollectRange(Beat selectedFirst, Beat selectedLast, int voiceIndex, List<VoiceRange> ranges)
    {
        var first = FirstBeatOf(selectedFirst);
        var last = LastBeatOf(selectedLast);
        var staffBars = first.Voice.Bar.Staff.Bars;
        var rangeBars = new List<Bar>();
        var beats = new List<Beat>();
        for (int barIndex = (int)first.Voice.Bar.Index; barIndex <= last.Voice.Bar.Index; barIndex++)
        {
            var voice = staffBars[barIndex].Voices.ElementAtOrDefault(voiceIndex);
            if (voice is null || voice.IsEmpty)
            {
                return $"Bar {barIndex + 1} has no notes or rests in voice {voiceIndex + 1}, so it cannot be displaced.";
            }

            int from = barIndex == first.Voice.Bar.Index ? (int)first.Index : 0;
            int to = barIndex == last.Voice.Bar.Index ? (int)last.Index : voice.Beats.Count - 1;
            beats.AddRange(voice.Beats.Skip(from).Take(to - from + 1));
            rangeBars.Add(staffBars[barIndex]);
        }

        ranges.Add(new VoiceRange(rangeBars, voiceIndex, beats));
        return "";
    }

    /// <summary>Refuses what cannot move whole: tuplets, grace notes, and a tie to a note outside the range.</summary>
    private string CheckRange(VoiceRange range)
    {
        if (shiftTicks != 0 && GraceNotesBefore.BeatsBefore(range.Beats[0]).Any())
        {
            return GraceNotesBefore.FirstNoteHasOne;
        }

        string groupProblem = MovesGroupsWhole ? CutGroupProblem(range.Beats) : PlainBeatsProblem(range);
        if (groupProblem.Length > 0)
        {
            return groupProblem;
        }

        var inside = range.Beats.ToHashSet();
        bool IsOutside(Note? partner) => partner is not null && !inside.Contains(partner.Beat);
        // The first beat stays first, so a tie into it stays true; a tie out of the range is judged once the music has its new place.
        bool Refuses(Note note) => KeepsFirstBeat
            ? IsOutside(note.TieOrigin) && note.Beat != range.Beats[0]
            : IsOutside(note.TieOrigin) || IsOutside(note.TieDestination);
        var reaching = range.Beats.SelectMany(beat => beat.Notes).FirstOrDefault(Refuses);
        if (reaching is null)
        {
            return "";
        }

        string place = $"in bar {reaching.Beat.Voice.Bar.Index + 1}";
        string untie = $"untie them first ({EditorKeys.ShortcutOf(EditorAction.Tie)})";
        return IsSelected(reaching.Beat)
            ? $"A tied note {place} reaches out of the selection, so nothing was changed: select the note it is tied to as well, or {untie}."
            : $"The music after the selection has to move, and a tied note {place} is in the way, so nothing was changed: {untie}.";
    }

    private bool IsSelected(Beat beat)
    {
        var position = BeatPosition.Of(beat);
        return Items.Any(item => item.Position == position);
    }

    /// <summary>The beats of the range that are selected, in their order.</summary>
    protected List<Beat> SelectedIn(List<Beat> rangeBeats)
    {
        var positions = Items.Select(item => item.Position).ToHashSet();
        return rangeBeats.Where(beat => positions.Contains(BeatPosition.Of(beat))).ToList();
    }

    /// <summary>"" or why a group of the range cannot move whole: the selection has only part of it, or it is not complete.</summary>
    protected virtual string CutGroupProblem(List<Beat> rangeBeats)
    {
        var selected = SelectedIn(rangeBeats);
        string selectionProblem = selected.Count == 0 ? "" : SelectionEndsProblem(selected[0], selected[^1]);
        if (selectionProblem.Length > 0)
        {
            return selectionProblem;
        }

        var incomplete = MovedBlocks.Of(rangeBeats).FirstOrDefault(MovedBlocks.IsIncompleteTuplet);
        return incomplete is null ? "" : $"A tuplet {PlaceOf(incomplete[0])} is incomplete, so nothing was changed: complete it or make its notes plain first.";
    }

    /// <summary>"" or why the selection begins or ends inside a tuplet, or between a grace note and its note.</summary>
    private string SelectionEndsProblem(Beat first, Beat last)
    {
        var cut = IsInsideTuplet(first, isStart: true) ? first : IsInsideTuplet(last, isStart: false) ? last : null;
        if (cut is not null)
        {
            return $"The selection has only part of a tuplet {PlaceOf(cut)}, so nothing was changed: select the whole tuplet.";
        }

        // A copy made from the note on would lack its grace note.
        bool leavesGraceBehind = RepeatsMusic && GraceNotesBefore.BeatsBefore(first).Any();
        var alone = last.GraceType != GraceType.None ? last : leavesGraceBehind ? first : null;
        return alone is null ? "" : $"The selection has only one of a grace note and its note {PlaceOf(alone)}, so nothing was changed: select both.";
    }

    private static bool IsInsideTuplet(Beat beat, bool isStart)
    {
        var group = TupletGroups.Of(beat.Voice.Beats).FirstOrDefault(members => members.Contains(beat));
        return group is not null && (isStart ? group[0] : group[^1]) != beat;
    }

    private static string PlaceOf(Beat beat) => $"in bar {beat.Voice.Bar.Index + 1} of {ArrangeIntoBarsCommand.NameOf(beat.Voice.Bar.Staff.Track)}";

    private string CutByBarLine(Beat beat)
    {
        bool isTuplet = VoiceFlow.IsTuplet(beat);
        string what = isTuplet ? "tuplet" : "grace note";
        if (IsSelected(beat))
        {
            return $"A {what} {PlaceOf(beat)} would be cut by a new bar line, so nothing was changed: move or delete it first.";
        }

        string advice = isTuplet ? "make its notes plain first" : "delete it first";
        return $"The music after the selection has to move, and a {what} {PlaceOf(beat)} is in the way of a new bar line, so nothing was changed: {advice}.";
    }

    /// <summary>"" or the refusal of the first tuplet or grace note of the range.</summary>
    private string PlainBeatsProblem(VoiceRange range)
    {
        if (range.Beats.FirstOrDefault(beat => beat.TupletNumerator > 1 || beat.TupletDenominator > 1) is { } tuplet)
        {
            return $"A tuplet in bar {tuplet.Voice.Bar.Index + 1} cannot be {Verb}, so nothing was changed: leave it out of the selection, or make its notes plain first.";
        }

        return range.Beats.FirstOrDefault(beat => beat.GraceType != GraceType.None) is { } grace
            ? $"A grace note in bar {grace.Voice.Bar.Index + 1} cannot be {Verb}, so nothing was changed: leave it out of the selection, or delete the grace note first."
            : "";
    }

    /// <summary>
    /// Lays the moved music into the bars of the range: fills <paramref name="perBar"/> (one list of pieces per bar). "" or the refusal sentence.
    /// Changes nothing.
    /// </summary>
    private string Layout(VoiceRange range, List<List<Piece>> perBar)
    {
        // The beats of each bar, grouped once (a pass over all the beats for each bar is slow for a whole song).
        var beatsByBar = range.Beats.ToLookup(beat => beat.Voice.Bar, ReferenceEqualityComparer.Instance);
        var capacities = range.Bars.Select(bar => CapacityOf(bar, beatsByBar[bar])).ToList();
        int total = capacities.Sum();
        string shiftProblem = CheckShift(total);
        if (shiftProblem.Length > 0)
        {
            return shiftProblem;
        }

        var allSpans = range.Follow is { } follow ? FollowSpans(range.Beats, total, follow) : Spans(range.Beats, total);
        if (SpanProblem.Length > 0 || NothingToDo.Length > 0)
        {
            return SpanProblem;
        }

        perBar.AddRange(capacities.Select(_ => new List<Piece>()));
        int barIndex = 0;
        int left = capacities[0];
        foreach (var span in allSpans)
        {
            while (left == 0 && barIndex < capacities.Count - 1)
            {
                left = capacities[++barIndex];
            }

            if (span.Whole is not null && span.Length <= left)
            {
                perBar[barIndex].AddRange(span.Whole);
                left -= span.Length;
                continue;
            }

            if (span.Whole is not null)
            {
                bool isLineInTheMiddle = left * 2 == span.Length && barIndex < capacities.Count - 1 && left <= capacities[barIndex + 1];
                var halves = SplitsGroups && !span.StaysInOneBar && isLineInTheMiddle ? Halves(span.Whole, isTied: true) : null;
                if (halves is null)
                {
                    return CutByBarLine(span.Source!);
                }

                var (firstHalf, secondHalf) = halves.Value;

                perBar[barIndex].AddRange(firstHalf);
                left = capacities[++barIndex] - span.Length / 2;
                perBar[barIndex].AddRange(secondHalf);
                continue;
            }

            if (span.StaysInOneBar && span.Length > left)
            {
                return CutByBarLine(span.Source!);
            }

            bool isFirst = !span.GoesOn;
            for (int remaining = span.Length; remaining > 0;)
            {
                while (left == 0 && barIndex < capacities.Count - 1)
                {
                    left = capacities[++barIndex];
                }

                int take = Math.Min(remaining, left);
                var lengths = BeatChunker.RestPieces(take);
                if (take == 0 || lengths.Sum(length => length.Ticks) != take)
                {
                    return "A note would land on a length that cannot be written, so nothing was changed.";
                }

                foreach (var length in lengths)
                {
                    perBar[barIndex].Add(new Piece(span.Source, length.Duration, length.Dots, !isFirst, span.IsRemainder));
                    isFirst = false;
                }

                remaining -= take;
                left -= take;
            }
        }

        return "";
    }

    /// <summary>The moved music in time order with rests in every gap, from 0 to <paramref name="total"/> ticks.</summary>
    protected virtual List<Span> Spans(List<Beat> beats, int total)
    {
        var unmoved = new List<Span>();
        int start = 0;
        foreach (var block in MovedBlocks.Of(beats))
        {
            start = AddBlock(unmoved, block, start);
        }

        var moved = new List<Span>();
        foreach (var span in unmoved)
        {
            AddMoved(moved, span with { Start = span.Start + shiftTicks }, total);
        }

        var filled = new List<Span>();
        int cursor = 0;
        foreach (var span in moved.OrderBy(span => span.Start))
        {
            AddRest(filled, cursor, span.Start);
            filled.Add(span);
            cursor = span.Start + span.Length;
        }

        AddRest(filled, cursor, total);
        return filled;
    }

    /// <summary>
    /// Adds the spans of one block from <paramref name="start"/> on and gives where the next block begins: a tuplet group as one piece; grace notes, which
    /// take no time, before their note. <paramref name="lengthOf"/> gives a plain note or rest another length.
    /// </summary>
    protected int AddBlock(List<Span> spans, List<Beat> block, int start, Func<Beat, int>? lengthOf = null)
    {
        if (MovedBlocks.IsTupletGroup(block))
        {
            int groupLength = MovedBlocks.LengthOf(block);
            spans.Add(new Span(block.First(beat => beat.GraceType == GraceType.None), start, groupLength, AsPieces(block)));
            return start + groupLength;
        }

        var graces = block.Where(beat => beat.GraceType != GraceType.None).ToList();
        if (graces.Count > 0)
        {
            spans.Add(new Span(graces[0], start, 0, AsPieces(graces)));
        }

        foreach (var beat in block.Where(beat => beat.GraceType == GraceType.None))
        {
            int length = lengthOf?.Invoke(beat) ?? (int)Math.Round(beat.DisplayDuration);
            spans.Add(new Span(beat, start, length, StaysInOneBar: graces.Count > 0 && !SplitsGroups));
            start += length;
        }

        return start;
    }

    protected static List<Piece> AsPieces(IEnumerable<Beat> beats) => [.. beats.Select(beat => new Piece(beat, beat.Duration, (int)beat.Dots, false))];

    /// <summary>Adds the span at its new place: wrapped round (split at the end of the range when it crosses it) or cut off at the edges.</summary>
    private void AddMoved(List<Span> moved, Span span, int total)
    {
        if (edge == DisplaceEdge.Cut)
        {
            AddCut(moved, span, total);
            return;
        }

        int wrapped = ((span.Start % total) + total) % total;
        int firstPart = Math.Min(span.Length, total - wrapped);
        if (firstPart == span.Length)
        {
            moved.Add(span with { Start = wrapped });
            return;
        }

        var first = span with { Start = wrapped, Length = firstPart };
        var rest = span with { Start = 0, Length = span.Length - firstPart, IsRemainder = true };
        if (span.Whole is not null)
        {
            // The two parts of the middle note are struck again, as a plain note that wraps is.
            var halves = firstPart * 2 == span.Length ? Halves(span.Whole, isTied: false) : null;
            if (halves is null)
            {
                SpanProblem = CutAtTheEdge(span.Source!);
                return;
            }

            first = first with { Whole = halves.Value.First, StaysInOneBar = true };
            rest = rest with { Whole = halves.Value.Second, StaysInOneBar = true };
        }

        moved.Add(first);
        moved.Add(rest);
    }

    /// <summary>Keeps what lies inside the range: a grace note goes with the start of its note, a group goes, stays or is halved.</summary>
    private void AddCut(List<Span> moved, Span span, int total)
    {
        int from = Math.Max(span.Start, 0);
        int to = Math.Min(span.Start + span.Length, total);
        if (span.Length == 0)
        {
            if (span.Start >= 0 && span.Start < total)
            {
                moved.Add(span);
            }

            return;
        }

        if (to <= from)
        {
            return;
        }

        var kept = span with { Start = from, Length = to - from };
        if (span.Whole is not null && to - from < span.Length)
        {
            var halves = (to - from) * 2 == span.Length ? Halves(span.Whole, isTied: false) : null;
            if (halves is null)
            {
                SpanProblem = CutAtTheEdge(span.Source!);
                return;
            }

            var keptHalf = span.Start < 0 ? halves.Value.Second : halves.Value.First;
            kept = kept with { Whole = keptHalf, StaysInOneBar = true };
        }

        moved.Add(kept);
    }

    private static string CutAtTheEdge(Beat beat) =>
        $"A tuplet {PlaceOf(beat)} would be cut at the edge of the selection, so nothing was changed: use another shift, or select more music.";

    /// <summary>
    /// The group as two groups of half its length, the note in the middle in two parts (<paramref name="isTied"/>: the second is tied to the first);
    /// null when the parts cannot be written or do not make two complete groups.
    /// </summary>
    private static (List<Piece> First, List<Piece> Second)? Halves(IReadOnlyList<Piece> group, bool isTied)
    {
        double middle = group.Sum(piece => BarRules.WrittenLength(piece.Source!)) / 2;
        var first = new List<Piece>();
        var second = new List<Piece>();
        double start = 0;
        foreach (var piece in group)
        {
            double length = BarRules.WrittenLength(piece.Source!);
            // Lengths in a tuplet are fractions of a tick, so the middle is met within one tick.
            if (start >= middle - 1)
            {
                second.Add(piece);
            }
            else if (start + length <= middle + 1)
            {
                first.Add(piece);
            }
            else
            {
                var head = PartOf(piece, (middle - start) / length);
                var tail = PartOf(piece, (start + length - middle) / length);
                if (head is null || tail is null)
                {
                    return null;
                }

                first.Add(head);
                second.Add(tail with { IsContinuation = isTied, IsRemainder = true });
            }

            start += length;
        }

        return IsCompleteGroup(first) && IsCompleteGroup(second) ? (first, second) : null;
    }

    /// <summary>The piece with this share of its written value; null when that is not one written value.</summary>
    private static Piece? PartOf(Piece piece, double share)
    {
        double written = RhythmCommand.Ticks(piece.Duration, piece.Dots) * share;
        int ticks = (int)Math.Round(written);
        var lengths = BeatChunker.RestPieces(ticks);
        bool isOneValue = Math.Abs(written - ticks) < 0.01 && lengths.Count == 1 && lengths[0].Ticks == ticks && lengths[0].Duration <= Duration.SixtyFourth;
        return isOneValue ? piece with { Duration = lengths[0].Duration, Dots = lengths[0].Dots } : null;
    }

    private static bool IsCompleteGroup(List<Piece> pieces)
    {
        var notes = pieces.Where(piece => piece.Source!.GraceType == GraceType.None).ToList();
        int written = notes.Sum(piece => RhythmCommand.Ticks(piece.Duration, piece.Dots));
        return notes.Count > 0 && TupletGroups.IsPlainPlaces(written, (int)notes[0].Source!.TupletNumerator);
    }

    protected static void AddRest(List<Span> spans, int from, int to)
    {
        if (to > from)
        {
            spans.Add(new Span(null, from, to - from));
        }
    }

    private void Commit(VoiceRange range, List<List<Piece>> perBar, List<Beat> copies, List<(Beat Copy, Beat Source)> copiedFrom, ref double nextBeatId)
    {
        var firstVoice = range.Bars[0].Voices[range.VoiceIndex];
        var lastVoice = range.Bars[^1].Voices[range.VoiceIndex];
        var before = firstVoice.Beats.Take((int)range.Beats[0].Index).ToList();
        var after = lastVoice.Beats.Skip((int)range.Beats[^1].Index + 1).ToList();
        var beforeRange = BarRules.BeatBefore(range.Beats[0]);
        var afterRange = range.Beats[^1].NextBeat;
        var pieces = perBar.SelectMany(list => list).ToList();
        var followers = range.Beats.Zip(range.Beats.Skip(1).Append(afterRange)).ToDictionary(pair => pair.First, pair => pair.Second);
        // A slide or hammer-on leads to the next note, over the rests between: those may be closed up or put in.
        var noteBehind = FirstWithNotes(afterRange);
        var noteFollowers = new Dictionary<Beat, Beat?>();
        var following = noteBehind;
        foreach (var beat in Enumerable.Reverse(range.Beats))
        {
            noteFollowers[beat] = following;
            following = HasNotes(beat) ? beat : following;
        }

        var ties = range.Beats.SelectMany(beat => beat.Notes).ToDictionary(note => note, note => note.IsTieDestination ? note.TieOrigin?.Beat : null);
        // Read while the links stand: a held note that is struck afterwards keeps its height.
        var sounds = ties.Keys.Where(note => ties[note] is not null).ToDictionary(note => note, HeldBend.Read);
        var ids = new Queue<double>(range.Beats.Select(beat => beat.Id));
        var inside = range.Beats.ToHashSet();
        var slurred = range.Beats.Where(beat => beat.IsLegatoOrigin).ToHashSet();
        // The first beat may be held from before the range: that mark stays on it.
        var heldIntoFirst = range.Beats[0].Notes.Where(note => ties[note] is { } origin && !inside.Contains(origin)).ToHashSet();

        var noteNowFirst = pieces.Select(piece => piece.Source).OfType<Beat>().FirstOrDefault(HasNotes) ?? noteBehind;
        DropOutsideLinks(LastWithNotes(beforeRange), noteNowFirst, range.Beats.FirstOrDefault(HasNotes) ?? noteBehind);
        foreach (var note in afterRange?.Notes ?? [])
        {
            RetrogradeCommand.ClearLinks(note);
        }

        var used = new HashSet<Beat>();
        var placed = new List<(Piece Piece, Beat Beat)>();
        var loudness = RestLoudness.At(firstVoice, (int)range.Beats[0].Index);
        foreach (var piece in pieces)
        {
            var beat = MakeBeat(piece, used, copies, loudness);
            loudness = beat.Notes.Count > 0 ? beat.Dynamics : loudness;
            placed.Add((piece, beat));
        }

        copiedFrom.AddRange(placed.Where(entry => entry.Piece.Source is not null && entry.Beat != entry.Piece.Source).Select(entry => (entry.Beat, entry.Piece.Source!)));

        for (int index = 0; index < placed.Count; index++)
        {
            var (piece, beat) = placed[index];
            var previous = index > 0 ? placed[index - 1].Piece.Source : null;
            var next = index + 1 < placed.Count ? placed[index + 1].Piece.Source : afterRange;
            SetLinks(piece, beat, ties, previous, index == 0 ? heldIntoFirst : []);
            StrikeParted(piece, beat, sounds);
            var nextPiece = placed.Skip(index + 1).Select(entry => entry.Piece).FirstOrDefault(later => later.Source is { } source && HasNotes(source));
            DropLostLinks(piece, beat, nextPiece, noteBehind, noteFollowers);
        }

        DropLostSlurs(placed, followers, slurred, beforeRange, range.Beats[0], afterRange);

        int placedIndex = 0;
        for (int index = 0; index < range.Bars.Count; index++)
        {
            var voice = range.Bars[index].Voices[range.VoiceIndex];
            var inBar = perBar[index].Select(_ => placed[placedIndex++].Beat).ToList();
            var all = (index == 0 ? before : []).Concat(inBar).Concat(index == range.Bars.Count - 1 ? after : []).ToList();
            voice.Beats.Clear();
            foreach (var beat in all)
            {
                voice.Beats.Add(beat);
                beat.Voice = voice;
            }

            foreach (var beat in inBar)
            {
                beat.Id = ids.Count > 0 ? ids.Dequeue() : nextBeatId++;
            }

            RhythmCommand.Renumber(voice, 0);
        }

        placed.ForEach(entry => BeamTool.AfterNewLength(entry.Beat));

        // A wrapped note's marks go with its attack: the remainder stands first in the range but is the note's tail.
        if (!RepeatsMusic)
        {
            CutPieces.ShareBySource(placed.OrderBy(entry => entry.Piece.IsRemainder).Select(entry => (entry.Piece.Source, entry.Beat)));
            return;
        }

        ShareEachCut(placed);
    }

    /// <summary>Only the pieces of one cut share their marks: each repeat of a beat has its own.</summary>
    private static void ShareEachCut(List<(Piece Piece, Beat Beat)> placed)
    {
        var pieces = new List<Beat>();
        foreach (var (piece, beat) in placed)
        {
            if (!piece.IsContinuation)
            {
                CutPieces.Share(pieces);
                pieces = [];
            }

            pieces.Add(beat);
        }

        CutPieces.Share(pieces);
    }

    /// <summary>The beat of a piece: the original for the first piece of a beat, a copy for every other, a new rest for a gap.</summary>
    private static Beat MakeBeat(Piece piece, HashSet<Beat> used, List<Beat> copies, DynamicValue restLoudness)
    {
        if (piece.Source is null)
        {
            return new Beat { Duration = piece.Duration, Dots = piece.Dots, Dynamics = restLoudness };
        }

        bool isCopy = !used.Add(piece.Source);
        var beat = isCopy ? BeatSnapshot.Copy(piece.Source) : piece.Source;
        beat.Duration = piece.Duration;
        beat.Dots = piece.Dots;
        if (isCopy)
        {
            copies.Add(beat);
        }

        return beat;
    }

    /// <summary>A note is tied when its piece continues a beat cut at a bar line, or when the note it was tied to is still the beat before it. Links are rebuilt when the bars are finished.</summary>
    private static void SetLinks(Piece piece, Beat beat, Dictionary<Note, Beat?> ties, Beat? previous, HashSet<Note> heldFromBefore)
    {
        for (int index = 0; index < beat.Notes.Count && piece.Source is not null; index++)
        {
            var note = beat.Notes[index];
            var source = piece.Source.Notes[index];
            bool wasTiedToPrevious = heldFromBefore.Contains(source) || (ties[source] is { } origin && origin == previous);
            note.IsTieDestination = piece.IsContinuation || wasTiedToPrevious;
            note.TieOrigin = null;
            note.TieDestination = null;
        }
    }

    /// <summary>A held note whose tie went, so it is struck now, keeps the height and loudness it had.</summary>
    private static void StrikeParted(Piece piece, Beat beat, Dictionary<Note, HeldSound> sounds)
    {
        for (int index = 0; index < beat.Notes.Count && piece.Source is not null; index++)
        {
            var note = beat.Notes[index];
            if (!note.IsTieDestination && sounds.TryGetValue(piece.Source.Notes[index], out var sound))
            {
                HeldBend.Strike(note, sound);
            }
        }
    }

    private static bool HasNotes(Beat beat) => beat.Notes.Count > 0;

    private static Beat? FirstWithNotes(Beat? beat)
    {
        while (beat is not null && !HasNotes(beat))
        {
            beat = beat.NextBeat;
        }

        return beat;
    }

    private static Beat? LastWithNotes(Beat? beat)
    {
        while (beat is not null && !HasNotes(beat))
        {
            beat = BarRules.BeatBefore(beat);
        }

        return beat;
    }

    /// <summary>A slide, hammer-on or pull-off goes when the next note is no longer the one it led to.</summary>
    private void DropLostLinks(Piece piece, Beat beat, Piece? nextPiece, Beat? noteBehind, Dictionary<Beat, Beat?> followers)
    {
        // The same beat again goes on as the same note only when it is the rest of a cut one; a repeated copy is struck anew.
        bool isSameBeatContinuing = piece.Source is null || (nextPiece is { IsContinuation: true } && nextPiece.Source == piece.Source);
        var next = nextPiece?.Source ?? noteBehind;
        if (isSameBeatContinuing || next == followers[piece.Source!])
        {
            return;
        }

        foreach (var note in beat.Notes)
        {
            // Only a shift or legato slide goes into the next note; a fall or a pick slide leads nowhere and stays.
            bool slidesIntoNext = SlideCommand.LeadsToNextNote(note);
            droppedLinks += slidesIntoNext || note.IsHammerPullOrigin ? 1 : 0;
            note.SlideOutType = slidesIntoNext ? SlideOutType.None : note.SlideOutType;
            note.IsHammerPullOrigin = false;
            RetrogradeCommand.ClearLinks(note);
        }
    }

    /// <summary>
    /// A slur mark stays only where the beat after it is still the one it led to; the pieces of one cut beat inside a slur stay joined by it.
    /// <paramref name="followers"/> names the beat after each beat before the change, <paramref name="slurred"/> the beats that had the mark.
    /// </summary>
    private static void DropLostSlurs(List<(Piece Piece, Beat Beat)> placed, Dictionary<Beat, Beat?> followers, HashSet<Beat> slurred, Beat? beforeRange,
        Beat firstBefore, Beat? afterRange)
    {
        var sources = placed.Select(entry => entry.Piece.Source).OfType<Beat>().ToHashSet();
        var inSlur = slurred.Concat(slurred.Select(beat => followers[beat]).OfType<Beat>()).ToHashSet();
        if (beforeRange is { IsLegatoOrigin: true })
        {
            inSlur.Add(firstBefore);
        }

        // A rest inside a slur that was closed up is stepped over: the slur led to what stands behind it.
        Beat? LedTo(Beat? next)
        {
            while (next is not null && slurred.Contains(next) && !sources.Contains(next))
            {
                next = followers[next];
            }

            return next;
        }

        for (int index = 0; index < placed.Count; index++)
        {
            var (piece, beat) = placed[index];
            if (piece.Source is not { } source)
            {
                continue;
            }

            var next = index + 1 < placed.Count ? placed[index + 1].Piece : null;
            if (next is { IsContinuation: true } && next.Source == source)
            {
                beat.IsLegatoOrigin = inSlur.Contains(source);
                continue;
            }

            var nextSource = next is null ? afterRange : next.Source;
            beat.IsLegatoOrigin = slurred.Contains(source) && nextSource is not null && nextSource == LedTo(followers[source]);
        }

        if (beforeRange is { IsLegatoOrigin: true })
        {
            beforeRange.IsLegatoOrigin = placed.Count > 0 && placed[0].Piece.Source == LedTo(firstBefore);
        }
    }

    /// <summary>The last note before the range may slide or hammer into its first note: that goes when the first note is another one now.</summary>
    private void DropOutsideLinks(Beat? noteBefore, Beat? firstNow, Beat? firstBefore)
    {
        foreach (var note in noteBefore?.Notes ?? [])
        {
            bool isLost = firstNow != firstBefore;
            bool isLostSlide = isLost && SlideCommand.LeadsToNextNote(note);
            droppedLinks += isLostSlide || (isLost && note.IsHammerPullOrigin) ? 1 : 0;
            note.SlideOutType = isLostSlide ? SlideOutType.None : note.SlideOutType;
            note.IsHammerPullOrigin = isLost ? false : note.IsHammerPullOrigin;
            RetrogradeCommand.ClearLinks(note);
        }
    }
}
