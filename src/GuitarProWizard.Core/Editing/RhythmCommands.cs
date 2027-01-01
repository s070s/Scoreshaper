using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The shared steps of the length, dot and rest commands: check every beat before changing any, snapshot the voices,
/// change the beats from the last to the first, finish and check the bars. A beat that gets shorter leaves a gap that
/// is filled with rests right after it, so the later notes keep their time; a beat that gets longer uses up the rests
/// right after it and must still fit its bar. Rests are added and removed, so the undo record holds whole voices and their beat counts (BeatSnapshot alone
/// cannot give a beat back that was added or removed).
/// </summary>
public abstract class RhythmCommand(IReadOnlyList<BeatPosition> positions) : IEditCommand
{
    private const int MostDots = 2;
    protected const string EmptyBarProblem = "This bar is empty: place a note first.";
    private const string GraceHasNoLength = "A grace note takes no time in the bar, so its length cannot be changed here.";

    private BeatSnapshot? snapshot;
    private List<(Voice Voice, int BeatCount)> voiceSizes = [];
    private List<Bar> bars = [];
    private readonly List<VoiceFlow> flows = [];
    private BeatSnapshot? tiesBefore;
    private HeldChanges? heldChanges;
    private HeldFermatas? heldFermatas;
    private HeldRestMarks? restMarks;
    private KeptSwing? keptSwing;
    private SkipReport leftOut = new();
    private readonly WrittenRepeats repeats = new();

    /// <summary>
    /// True for a command that writes beats into the stand-in of an empty bar; the others refuse or leave a bar with a percent sign, which shows
    /// nothing else.
    /// </summary>
    protected virtual bool WritesIntoRepeatedBar => false;

    /// <summary>The written length of a beat and whether its notes go (it becomes a rest).</summary>
    protected readonly record struct NewLength(Duration Duration, int Dots, bool BecomesRest);

    /// <summary>The new beat and note numbers of one Apply: a scan of the song for each new rest froze the window on a long song.</summary>
    protected IdSource Ids { get; private set; } = null!;

    /// <summary>
    /// True for a command that changes written lengths: a grace note has none (alphaTab sets it), so the command leaves the grace beats of the
    /// selection out, and refuses when only grace beats are selected.
    /// </summary>
    protected virtual bool LeavesOutGraceBeats => false;

    /// <summary>The beats the command works on, as the caller gave them.</summary>
    protected IReadOnlyList<BeatPosition> Positions { get; } = positions;

    /// <summary>The whole-bar rests this Apply wrote with their real length: a length command keeps no dot of theirs (<see cref="FullBarRest"/>).</summary>
    protected HashSet<Beat> RewrittenRests { get; } = [];

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public abstract string Description { get; }

    /// <summary>Valid after a successful Apply: where the changed beats are now, first to last, so a selection can follow them.</summary>
    public IReadOnlyList<BeatPosition> ChangedPositions { get; private set; } = [];

    /// <summary>A longer length that does not fit its bar pushes the music after it (<see cref="VoiceFlow"/>) instead of being refused.</summary>
    protected virtual bool PushesMusic => false;

    /// <summary>The runs of rests that a push divides anew instead of giving every rest the length, by the first rest of each.</summary>
    private protected virtual IReadOnlyDictionary<Beat, VoiceFlow.RestRun> RestRunsForPush => new Dictionary<Beat, VoiceFlow.RestRun>();

    /// <summary>A rest the command uses up hands its text, chord name and lyrics on; false for a command that does that itself or clears them.</summary>
    protected virtual bool HandsOverRestMarks => true;

    /// <summary>A tie never blocks the change: the ties of these beats (by default the changed ones) are taken off first, in the same undo step.</summary>
    protected virtual IEnumerable<Beat> TiesToRelease(List<Beat> beats) => beats;

    /// <summary>Takes the ties off one of the beats of <see cref="TiesToRelease"/>; by default every tie of its notes, both sides.</summary>
    protected virtual void ReleaseTies(Beat beat) => TieRelease.Release(beat);

    /// <summary>
    /// For a command that only changes lengths: a note is held into the next note only while the beat keeps its time, so only a beat that
    /// gets shorter (it leaves a gap) lets go of the next note. The tie into the beat from the note before always stays.
    /// </summary>
    protected void ReleaseTiesOfShorterBeat(Beat beat)
    {
        var length = LengthFor(beat);
        if (Ticks(length.Duration, length.Dots) >= Ticks(beat.Duration, (int)beat.Dots))
        {
            return;
        }

        beat.Notes.ToList().ForEach(TieRelease.ReleaseToAfter);
    }

    /// <summary>"" or the sentence for a command that would leave these beats as they are.</summary>
    protected virtual string UnchangedProblem(List<Beat> beats) => "";

    /// <summary>A refusal names the bar and beat when more than one beat was chosen.</summary>
    protected virtual bool NamesRefusedPlace => false;

    /// <summary>What a change that was made has to say: by default the beats it left out.</summary>
    protected virtual string Notice => leftOut.Sentence();

    /// <summary>Why one beat of several is left as it is while the others change; null when it takes the change (or refuses it whole, <see cref="Check"/>).</summary>
    protected virtual SkipReason? LeftOutReason(Beat beat) => null;

    /// <summary>The reasons of the length commands.</summary>
    protected static SkipReason? LengthSkipReason(Beat beat, bool isAtLimit)
    {
        if (VoiceFlow.IsTuplet(beat))
        {
            return SkipReason.TupletLength;
        }

        return isAtLimit ? SkipReason.AtLengthLimit : null;
    }

    /// <summary>The one rule for "which chosen beats take this change", for the first try and for the push. One beat alone keeps its own refusal.</summary>
    private List<Beat> LeaveOutRefused(List<Beat> beats)
    {
        leftOut = new SkipReport();
        if (beats.Count < 2)
        {
            return beats;
        }

        var kept = new List<Beat>();
        foreach (var beat in beats)
        {
            if (LeftOutReason(beat) is { } reason)
            {
                leftOut.Add(beat, reason);
                continue;
            }

            kept.Add(beat);
        }

        return kept;
    }

    public virtual EditResult Apply(Score score)
    {
        flows.Clear();
        tiesBefore = null;
        heldChanges = null;
        heldFermatas = null;
        restMarks = null;
        Ids = new IdSource(score);
        ChangedPositions = [];
        var beats = TargetBeats(score);
        if (beats.Count == 0 || beats.Contains(null))
        {
            return EditResult.Refused(beats.Count == 0 ? "Select a note or rest first." : "There is no such beat in this song.");
        }

        if (LeavesOutGraceBeats && beats.All(IsGraceBeat))
        {
            return EditResult.Refused(GraceHasNoLength);
        }

        // Asked before any bar is written out: a command that changes nothing must not become an undo step.
        string unchanged = UnchangedProblem(beats.OfType<Beat>().ToList());
        if (unchanged.Length > 0)
        {
            return EditResult.Refused(unchanged);
        }

        if (WritesIntoRepeatedBar)
        {
            beats = WriteOutTargets(score);
        }

        var chosen = LeaveOutRefused(beats.OfType<Beat>().ToList());
        if (chosen.Count == 0 || beats.Contains(null))
        {
            repeats.Undo();
            return EditResult.Refused(chosen.Count == 0 ? leftOut.Sentence() : "There is no such beat in this song.");
        }

        foreach (var beat in chosen)
        {
            string problem = Check(beat);
            if (problem.Length > 0)
            {
                bool namesPlace = NamesRefusedPlace && beats.Count > 1;
                repeats.Undo();
                return EditResult.Refused(namesPlace ? $"Bar {beat.Voice.Bar.Index + 1} beat {beat.Index + 1}: {problem}" : problem);
            }
        }

        var voices = chosen.Select(beat => beat.Voice).Distinct().ToList();
        var lengths = WrittenLengths.Of(chosen);
        var untied = TiesToRelease(chosen.ToList()).ToList();
        // A tie partner outside these voices changes too (its tie goes), so it is saved as well.
        var partners = TieRelease.Partners(untied).Where(partner => !voices.Contains(partner.Voice)).ToList();
        snapshot = BeatSnapshot.Take(voices.SelectMany(voice => voice.Beats).Concat(partners));
        voiceSizes = voices.Select(voice => (voice, voice.Beats.Count)).ToList();
        bars = voices.Select(voice => voice.Bar).Concat(partners.Select(partner => partner.Voice.Bar)).Distinct().ToList();
        keptSwing = KeptSwing.Take(bars);
        untied.ForEach(ReleaseTies);
        heldChanges = HeldChanges.Take(bars);
        heldFermatas = HeldFermatas.Take(bars);
        restMarks = HandsOverRestMarks ? HeldRestMarks.Take(voices) : null;

        RewrittenRests.Clear();
        foreach (var beat in chosen.Where(ChangesLength).ToList())
        {
            if (FullBarRest.Write(beat, Ids) is not null)
            {
                RewrittenRests.Add(beat);
            }
        }

        Prepare(chosen.ToList());
        // Last beat first: rests put in after a beat never move the beats still to do.
        foreach (var beat in chosen.OrderByDescending(beat => beat.Index))
        {
            Change(beat);
        }

        DropEmptiedGraceBeats(chosen.ToList());
        heldChanges.Place(isBehindLongNotes: true);
        heldFermatas.Place();
        BarRules.Finish(bars);
        string barProblem = BarRules.Check(bars, snapshot.PickupTicks, snapshot.Faults);
        if (barProblem.Length > 0)
        {
            var refusedBar = bars.First(bar => BarRules.Check([bar], snapshot.PickupTicks, snapshot.Faults).Length > 0);
            string refusal = BarRefusal(refusedBar, barProblem);
            Undo(score);
            // The undo put copies of the beats back, so they are looked up again. Rests alone never push music.
            var targets = WritesIntoRepeatedBar ? WriteOutTargets(score) : TargetBeats(score);
            var again = LeaveOutRefused(targets.OfType<Beat>().ToList());
            var pushed = PushesMusic && again.Any(beat => beat.Notes.Count > 0) ? Push(score, again) : EditResult.Refused(refusal);
            if (!pushed.Success)
            {
                repeats.Undo();
            }

            return repeats.AddTo(pushed);
        }

        lengths.ForgetWhereChanged();
        keptSwing.Settle(bars);
        string message = MessageWithRestMarks();
        NoteCommand.RefreshBars(bars);
        RememberChanged(chosen);
        return repeats.AddTo(EditResult.Done(bars.Select(bar => (int)bar.Index).ToList()) with { Message = message });
    }

    /// <summary>The refusal for a bar that is not right after the change: by default what the bar check says.</summary>
    protected virtual string BarRefusal(Bar bar, string barProblem) => barProblem;

    /// <summary>A rest that only keeps the length it has stays as it is written.</summary>
    private bool ChangesLength(Beat beat)
    {
        var asked = LengthFor(beat);
        return asked.Duration != beat.Duration || asked.Dots != (int)beat.Dots;
    }

    /// <summary>Hands on the marks of the rests that are gone and adds what that has to say to the command's own notice.</summary>
    private string MessageWithRestMarks()
    {
        var said = restMarks?.Place() ?? [];
        return string.Join(" ", said.Prepend(Notice).Where(sentence => sentence.Length > 0));
    }

    /// <summary>Takes out the grace beats the change left without a note; only the delete does that. The undo record holds them.</summary>
    protected virtual void DropEmptiedGraceBeats(List<Beat> beats)
    {
    }

    /// <summary>The beats that stand for the changed ones afterwards; by default the changed beats themselves.</summary>
    protected virtual IEnumerable<Beat> ResultBeats(List<Beat> beats) => beats;

    private void RememberChanged(List<Beat> beats)
    {
        // A beat whose time was taken out is no longer in its voice.
        ChangedPositions = ResultBeats(beats).Where(beat => beat.Voice.Beats.Contains(beat))
            .OrderBy(beat => (beat.Voice.Bar.Staff.Track.Index, beat.Voice.Bar.Staff.Index, beat.Voice.Index, beat.Voice.Bar.Index, beat.Index))
            .Select(BeatPosition.Of).ToList();
    }

    public void Undo(Score score)
    {
        keptSwing?.Undo();
        keptSwing = null;
        restMarks?.Undo();
        restMarks = null;
        heldChanges?.Undo();
        heldChanges = null;
        if (tiesBefore is not null)
        {
            UndoFlows(score);
            repeats.Undo();
            return;
        }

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
        repeats.Undo();
    }

    /// <summary>
    /// The lengths go in with a push: each voice (of each track and staff) is laid out again from its first changed beat on,
    /// first to last; one refusal undoes the voices done before it, so the song is as it was.
    /// </summary>
    private EditResult Push(Score score, List<Beat> beats)
    {
        var written = WrittenLengths.Of(beats);
        // Taken before anything changes: it asks afterwards whether later notes moved away from those of the other tracks.
        var later = LaterMusic.Take(score, [.. beats.Select(beat => new SelectedItem(BeatPosition.Of(beat), null))]);
        var untied = TiesToRelease(beats).ToList();
        tiesBefore = BeatSnapshot.Take(untied.Concat(TieRelease.Partners(untied)));
        untied.ForEach(ReleaseTies);
        var changed = new List<int>(tiesBefore.BarIndexes);
        var voices = beats.GroupBy(beat => (beat.Voice.Bar.Staff.Track.Index, beat.Voice.Bar.Staff.Index, beat.Voice.Index)).OrderBy(group => group.Key).ToList();
        restMarks = HandsOverRestMarks ? HeldRestMarks.Take(voices.SelectMany(VoicesFromFirstBar).ToList()) : null;
        // The beats were looked up again after the first try, so what belongs together is worked out again.
        Prepare(beats);
        foreach (var voice in voices)
        {
            var lengths = voice.ToDictionary(beat => beat, beat => (LengthFor(beat).Duration, LengthFor(beat).Dots));
            var flow = VoiceFlow.ForLengths(lengths, RestRunsForPush, out string problem);
            if (flow is not null)
            {
                problem = flow.Plan();
            }

            var result = problem.Length > 0 ? EditResult.Refused(problem) : flow!.Apply(score);
            if (!result.Success)
            {
                UndoFlows(score);
                tiesBefore = null;
                return result;
            }

            flows.Add(flow!);
            changed.AddRange(result.ChangedBars);
        }

        written.ForgetWhereChanged();
        string behind = later.LeftOthersBehind(score) ? "The later music of this track moved on; the other tracks did not." : "";
        var sentences = flows.Select(flow => flow.WrittenOutMessage).Append(MessageWithRestMarks()).Append(behind);
        string message = string.Join(" ", sentences.Where(sentence => sentence.Length > 0));
        RememberChanged(beats);
        return EditResult.Done(changed.Distinct().Order().ToList()) with { Message = message };
    }

    /// <summary>Writes out the marked bars of the named beats and looks the beats up again.</summary>
    private List<Beat?> WriteOutTargets(Score score)
    {
        repeats.Write(TargetBeats(score).OfType<Beat>().Select(beat => beat.Voice.Bar));
        return TargetBeats(score);
    }

    /// <summary>The voice of the changed beats in every bar a push can reach: from the first changed bar to the end of the staff.</summary>
    private static IEnumerable<Voice> VoicesFromFirstBar(IEnumerable<Beat> beats)
    {
        var first = beats.MinBy(beat => beat.Voice.Bar.Index)!;
        var bars = first.Voice.Bar.Staff.Bars.Skip((int)first.Voice.Bar.Index);
        return bars.Select(bar => bar.Voices.ElementAtOrDefault((int)first.Voice.Index)).OfType<Voice>();
    }

    private void UndoFlows(Score score)
    {
        for (int index = flows.Count - 1; index >= 0; index--)
        {
            flows[index].Undo(score);
        }

        flows.Clear();
        tiesBefore!.Restore();
        BarRules.Finish(tiesBefore.Bars);
        NoteCommand.RefreshBars(tiesBefore.Bars);
    }

    /// <summary>The beats to change (null for a place with no beat): the ones named; a command may widen it.</summary>
    protected virtual List<Beat?> TargetBeats(Score score)
    {
        var named = Positions.Distinct().Select(position => Selection.Find(score, position)).ToList();
        if (!LeavesOutGraceBeats || named.All(IsGraceBeat))
        {
            return named;
        }

        return named.Where(beat => !IsGraceBeat(beat)).ToList();
    }

    protected static bool IsGraceBeat(Beat? beat) => beat is not null && beat.GraceType != GraceType.None;

    /// <summary>The length a beat gets; the default keeps it (commands that change beats their own way do not need it).</summary>
    protected virtual NewLength LengthFor(Beat beat) => new(beat.Duration, (int)beat.Dots, false);

    /// <summary>"" when the beat can change, else the refusal sentence. Changes nothing.</summary>
    protected virtual string Check(Beat beat)
    {
        if (beat.IsEmpty)
        {
            return EmptyBarProblem;
        }

        bool isTuplet = beat.TupletNumerator > 1 || beat.TupletDenominator > 1;
        if (isTuplet)
        {
            return "This beat is part of a tuplet, so its length cannot be changed here.";
        }

        return LeavesUnwritableTime(beat) ? "A 1/64 note with two dots leaves time that no rest can fill, so nothing was changed." : "";
    }

    // Only a note with such a length from an opened file: what it frees, or leaves of the rests it cuts into, may be shorter than the shortest rest.
    private bool LeavesUnwritableTime(Beat beat)
    {
        int now = Ticks(beat.Duration, (int)beat.Dots);
        bool isWritable = BeatChunker.RestPieces(now).Sum(piece => piece.Ticks) == now;
        if (isWritable)
        {
            return false;
        }

        var asked = LengthFor(beat);
        int growth = Ticks(asked.Duration, asked.Dots) - now;
        int left = growth > 0 ? LeftOfRests(beat, growth) : -growth;
        return BeatChunker.RestPieces(left).Sum(piece => piece.Ticks) != left;
    }

    /// <summary>What stays of the rests behind the beat when it grows into them; 0 when they are not enough, so the music is pushed.</summary>
    private static int LeftOfRests(Beat beat, int growth)
    {
        int taken = 0;
        foreach (var rest in beat.Voice.Beats.Skip((int)beat.Index + 1).TakeWhile(next => next.Notes.Count == 0 && !IsGraceBeat(next)))
        {
            taken += Ticks(rest.Duration, (int)rest.Dots);
            if (taken >= growth)
            {
                return taken - growth;
            }
        }

        return 0;
    }

    protected virtual void Change(Beat beat) => Resize(beat, LengthFor(beat), KeepsNoteMarks);

    /// <summary>True for a step that takes the notes out only so that another one can be put in: the beat keeps its marks.</summary>
    protected virtual bool KeepsNoteMarks => false;

    /// <summary>Called once before the beats change (last to first), with all of them; a command may look at them together here.</summary>
    protected virtual void Prepare(List<Beat> beats)
    {
    }

    protected internal static string CheckLength(Duration duration, int dots)
    {
        // The dots would add 15 ticks less than the shortest rest can fill, and the bar would stay too short.
        if (duration == Duration.SixtyFourth && dots == 2)
        {
            return "A 1/64 note can have one dot, not two.";
        }

        if (duration < Duration.Whole || duration > Duration.SixtyFourth)
        {
            return "A length goes from a 1/1 note to a 1/64 note.";
        }

        return dots < 0 || dots > MostDots ? "A note has no dot, one dot or two dots." : "";
    }

    protected static string Name(Duration duration) => $"1/{(int)duration}";

    protected void Resize(Beat beat, NewLength length, bool keepsNoteMarks = false)
    {
        int oldTicks = Ticks(beat.Duration, (int)beat.Dots);
        DynamicValue? loudness = beat.Notes.Count > 0 ? beat.Dynamics : null; // read before the notes may go
        NoteHeads.SetLength(beat, length.Duration, length.Dots);
        // A dead slap has no notes, but it is heard until its mark goes.
        if (length.BecomesRest && (beat.Notes.Count > 0 || beat.DeadSlapped))
        {
            foreach (var note in beat.Notes.ToList())
            {
                beat.RemoveNote(note);
            }

            if (!keepsNoteMarks)
            {
                BeatEffects.ClearNoteMarks(beat);
            }
        }

        BeamTool.AfterNewLength(beat);
        int gap = oldTicks - Ticks(length.Duration, length.Dots);
        int insertAt = beat.Voice.Beats.IndexOf(beat) + 1;
        if (gap < 0)
        {
            UseRestsAfter(beat.Voice, insertAt, -gap);
        }

        foreach (var piece in RestGrouping.At(beat.Voice, insertAt, Math.Max(gap, 0)))
        {
            InsertRest(beat.Voice, insertAt++, piece.Duration, piece.Dots, Ids, loudness);
        }
    }

    /// <summary>
    /// A longer beat takes its extra time from the rests right after it (a rest used only in part is cut short). It stops
    /// at the first note or tuplet beat; when the rests are not enough the bar check refuses the change.
    /// </summary>
    protected void UseRestsAfter(Voice voice, int index, int neededTicks, IReadOnlySet<Beat>? untouched = null)
    {
        while (neededTicks > 0 && index < voice.Beats.Count && IsPlainRest(voice.Beats[index]) && untouched?.Contains(voice.Beats[index]) != true)
        {
            var rest = voice.Beats[index];
            int restTicks = Ticks(rest.Duration, (int)rest.Dots);
            voice.Beats.RemoveAt(index);
            Renumber(voice, index);
            int taken = Math.Min(restTicks, neededTicks);
            neededTicks -= taken;
            int keepAt = index;
            foreach (var piece in RestGrouping.At(voice, index, restTicks - taken))
            {
                InsertRest(voice, keepAt++, piece.Duration, piece.Dots, Ids);
            }
        }
    }

    /// <summary>
    /// Puts a copy of the beat with this length into the voice. Its notes are tie ends when <paramref name="tied"/> (finishing links
    /// them to the beat before), else plain notes of the same pitches. <see cref="CutPieces"/> then shares the marks between the pieces.
    /// </summary>
    protected internal static Beat InsertCopy(Voice voice, int index, Beat source, Duration duration, int dots, bool tied, IdSource ids)
    {
        var copy = BeatSnapshot.Copy(source);
        copy.Voice = voice;
        NoteHeads.SetLength(copy, duration, dots);
        copy.Id = ids.TakeBeatId();
        foreach (var note in copy.Notes)
        {
            note.IsTieDestination = tied;
            note.TieOrigin = null;
            note.TieDestination = null;
            NoteLength.ForgetExactLength(note);
        }

        voice.Beats.Insert(index, copy);
        Renumber(voice, index);
        NoteCommand.RenumberCopiedNotes([copy], ids);
        return copy;
    }

    protected static bool IsPlainRest(Beat beat) => LengthenIntoGapsCommand.HasNothingToPlay(beat) && beat.TupletNumerator <= 1 && beat.TupletDenominator <= 1;

    /// <param name="ids">The command's <see cref="IdSource"/>: the song is scanned for the next free id once and not for each rest.</param>
    /// <param name="loudness">Only where the caller knows better than <see cref="RestLoudness"/>.</param>
    protected internal static void InsertRest(Voice voice, int index, Duration duration, int dots, IdSource ids, DynamicValue? loudness = null)
    {
        var dynamics = loudness ?? RestLoudness.At(voice, index);
        voice.Beats.Insert(index, new Beat
        {
            Voice = voice,
            Duration = duration,
            Dots = dots,
            Id = ids.TakeBeatId(),
            Dynamics = dynamics,
        });
        Renumber(voice, index);
        GiveRunningMarks(voice.Beats[index]);
    }

    /// <summary>
    /// A crescendo and an octave line are a mark on every beat they cover, so a new beat with the same mark on both sides of it in its voice
    /// (across a bar line too) gets the mark: without it the line would break in two. At the end of a line nothing is added.
    /// </summary>
    protected internal static void GiveRunningMarks(Beat beat)
    {
        var voice = beat.Voice;
        var bars = voice.Bar.Staff.Bars;
        int bar = (int)voice.Bar.Index;
        int place = voice.Beats.IndexOf(beat);
        IEnumerable<Beat> BeatsOfBar(int number) => bars[number].Voices.ElementAtOrDefault((int)voice.Index)?.Beats ?? Enumerable.Empty<Beat>();
        var before = voice.Beats.Take(place).Reverse()
            .Concat(Enumerable.Range(0, bar).Reverse().SelectMany(number => BeatsOfBar(number).Reverse()))
            .FirstOrDefault();
        var after = voice.Beats.Skip(place + 1)
            .Concat(Enumerable.Range(bar + 1, bars.Count - bar - 1).SelectMany(BeatsOfBar))
            .FirstOrDefault();
        TakeSharedMarks(beat, before, after);
    }

    /// <summary>
    /// The same for all new beats of one change. New beats in a row lie between the same two old beats, so each voice is walked once:
    /// a search for each beat takes a minute when a whole song changes.
    /// </summary>
    protected internal static void GiveRunningMarks(IReadOnlySet<Beat> newBeats)
    {
        foreach (var (staff, voiceIndex) in newBeats.Select(beat => (beat.Voice.Bar.Staff, (int)beat.Voice.Index)).Distinct())
        {
            var beatsOfVoice = staff.Bars.SelectMany(bar => bar.Voices.ElementAtOrDefault(voiceIndex)?.Beats ?? Enumerable.Empty<Beat>());
            GiveRunningMarks(beatsOfVoice, newBeats);
        }
    }

    private static void GiveRunningMarks(IEnumerable<Beat> beatsOfVoice, IReadOnlySet<Beat> newBeats)
    {
        Beat? before = null;
        var newInARow = new List<Beat>();
        foreach (var beat in beatsOfVoice)
        {
            if (newBeats.Contains(beat))
            {
                newInARow.Add(beat);
                continue;
            }

            foreach (var newBeat in newInARow)
            {
                TakeSharedMarks(newBeat, before, beat);
            }

            newInARow.Clear();
            before = beat;
        }
    }

    private static void TakeSharedMarks(Beat beat, Beat? before, Beat? after)
    {
        if (before is null || after is null)
        {
            return;
        }

        if (before.Crescendo == after.Crescendo)
        {
            beat.Crescendo = before.Crescendo;
        }

        if (before.Ottava == after.Ottava)
        {
            beat.Ottava = before.Ottava;
        }
    }

    /// <summary>alphaTab numbers new beats from one shared counter that opening any song resets; the saved file needs every id once, so take the next free one.</summary>
    internal static double NextBeatId(Voice voice) => NextBeatId(voice.Bar.Staff.Track.Score);

    /// <summary>The next free beat id of the song: one more than the highest one (0 when the song has no beat).</summary>
    internal static double NextBeatId(Score score)
    {
        // This scan runs on every edit of a long song: plain loops, one track on each thread (the scan only reads).
        double highest = score.Tracks.AsParallel().Select(HighestBeatId).DefaultIfEmpty(-1).Max();
        return highest + 1;
    }

    private static double HighestBeatId(Track track)
    {
        double highest = -1;
        foreach (var staff in track.Staves)
        {
            foreach (var bar in staff.Bars)
            {
                foreach (var voice in bar.Voices)
                {
                    foreach (var beat in voice.Beats)
                    {
                        highest = Math.Max(highest, beat.Id);
                    }
                }
            }
        }

        return highest;
    }

    protected internal static void Renumber(Voice voice, int fromIndex)
    {
        for (int next = fromIndex; next < voice.Beats.Count; next++)
        {
            voice.Beats[next].Index = next;
        }
    }

    protected internal static int Ticks(Duration duration, int dots)
    {
        int plain = PlainTicks(duration);
        return plain * 2 - plain / (1 << dots);
    }

    /// <summary>The ticks of a length without dots. alphaTab writes the double and the quadruple whole note as -2 and -4: that many whole notes.</summary>
    internal static int PlainTicks(Duration duration) =>
        (int)duration < 0 ? BeatChunker.TicksPerWhole * -(int)duration : BeatChunker.TicksPerWhole / (int)duration;

    /// <summary>One length longer: a half, a whole, a double whole, a quadruple whole.</summary>
    protected static Duration OneLonger(Duration duration) => duration switch
    {
        Duration.Whole => Duration.DoubleWhole,
        Duration.DoubleWhole => Duration.QuadrupleWhole,
        _ => (Duration)((int)duration / 2),
    };

    /// <summary>One length shorter: a quadruple whole, a double whole, a whole, a half.</summary>
    protected static Duration OneShorter(Duration duration) => duration switch
    {
        Duration.QuadrupleWhole => Duration.DoubleWhole,
        Duration.DoubleWhole => Duration.Whole,
        _ => (Duration)((int)duration * 2),
    };
}

/// <summary>
/// Sets the written length (whole to 64th) of the beats; dots stay as they are. Two or more selected rests in a row are
/// divided again into rests of the length (their time stays: four quarter rests made eighths are eight eighth rests).
/// With <paramref name="dots"/> the beats get that many dots in the same step, so no length in between has to fit the bar.
/// </summary>
public sealed class SetLengthCommand(IReadOnlyList<BeatPosition> positions, Duration duration, int? dots = null) : RhythmCommand(positions)
{
    private readonly Dictionary<Beat, List<Beat>> restRuns = [];
    private readonly HashSet<Beat> inRuns = [];
    private readonly List<Beat> divided = [];

    public const string SameLength = "The selected notes have this length already.";

    /// <summary>Set where the person asks for a length. A step of a bigger command keeps the length without a word, or the whole command would be taken back.</summary>
    public bool RefusesWhenUnchanged { get; init; }

    public override string Description => $"Set length {Name(duration)}";

    protected override string UnchangedProblem(List<Beat> beats)
    {
        bool hasLength = beats.All(beat => !beat.IsEmpty && beat.Duration == duration && (int)beat.Dots == (dots ?? (int)beat.Dots));
        // Beats that are all in tuplets are left to the sentence about tuplets.
        if (!RefusesWhenUnchanged || !hasLength || beats.All(beat => beat.HasTuplet))
        {
            return "";
        }

        // Rests in a row are written anew without their dots.
        Prepare(beats);
        return restRuns.Values.Any(run => run.Any(rest => rest.Dots > 0)) ? "" : SameLength;
    }

    protected override bool PushesMusic => true;

    protected override bool LeavesOutGraceBeats => true;

    protected override void Prepare(List<Beat> beats)
    {
        restRuns.Clear();
        inRuns.Clear();
        divided.Clear();
        var chosen = beats.ToHashSet();
        foreach (var voice in beats.Select(beat => beat.Voice).Distinct())
        {
            var run = new List<Beat>();
            foreach (var beat in voice.Beats.Append(null))
            {
                if (beat is not null && chosen.Contains(beat) && IsPlainRest(beat))
                {
                    run.Add(beat);
                    continue;
                }

                if (run.Count > 1)
                {
                    restRuns[run[0]] = run;
                    inRuns.UnionWith(run);
                }

                run = [];
            }
        }
    }

    // After a push no rest is divided here: the chosen beats, the first rest of a run among them, stay the result.
    protected override IEnumerable<Beat> ResultBeats(List<Beat> beats) => divided.Count == 0 ? beats : beats.Where(beat => !inRuns.Contains(beat)).Concat(divided);

    private protected override IReadOnlyDictionary<Beat, VoiceFlow.RestRun> RestRunsForPush =>
        restRuns.ToDictionary(entry => entry.Key, entry => new VoiceFlow.RestRun(entry.Value.Count, PiecesOfRun(entry.Value)));

    protected override void Change(Beat beat)
    {
        if (restRuns.TryGetValue(beat, out var run))
        {
            Redivide(run);
        }
        else if (!inRuns.Contains(beat))
        {
            base.Change(beat);
        }
    }

    /// <summary>
    /// The rests of the run become rests of the length for as long as their time lasts (a shorter piece is left at the end);
    /// a run shorter than the length becomes one rest of it, which takes its extra time from the rests after it like a note.
    /// </summary>
    private void Redivide(List<Beat> run)
    {
        var voice = run[0].Voice;
        int total = run.Sum(rest => Ticks(rest.Duration, (int)rest.Dots));
        var pieces = PiecesOfRun(run);
        int first = voice.Beats.IndexOf(run[0]);
        for (int count = 0; count < run.Count; count++)
        {
            voice.Beats.RemoveAt(first);
        }

        Renumber(voice, first);
        int at = first;
        foreach (var (pieceDuration, pieceDots) in pieces)
        {
            InsertRest(voice, at++, pieceDuration, pieceDots, Ids);
        }

        divided.AddRange(voice.Beats.Skip(first).Take(at - first));
        UseRestsAfter(voice, at, Ticks(duration, 0) - total);
    }

    private List<(Duration Duration, int Dots)> PiecesOfRun(List<Beat> run)
    {
        int total = run.Sum(rest => Ticks(rest.Duration, (int)rest.Dots));
        int length = Ticks(duration, 0);
        if (total < length)
        {
            return [(duration, 0)];
        }

        var pieces = Enumerable.Repeat((duration, 0), total / length).ToList();
        pieces.AddRange(BeatChunker.RestPieces(total % length).Select(piece => (piece.Duration, piece.Dots)));
        return pieces;
    }

    protected override string Check(Beat beat)
    {
        string problem = CheckLength(duration, DotsFor(beat));
        return problem.Length > 0 ? problem : base.Check(beat);
    }

    protected override SkipReason? LeftOutReason(Beat beat) => LengthSkipReason(beat, false);

    protected override NewLength LengthFor(Beat beat) => new(duration, DotsFor(beat), false);

    protected override void ReleaseTies(Beat beat) => ReleaseTiesOfShorterBeat(beat);

    private int DotsFor(Beat beat) => dots ?? (RewrittenRests.Contains(beat) ? 0 : (int)beat.Dots);
}

/// <summary>Sets no dot, one dot or two dots on the beats; the length stays as it is.</summary>
public sealed class DotCommand(IReadOnlyList<BeatPosition> positions, int dots) : RhythmCommand(positions)
{
    public override string Description => dots switch
    {
        0 => "Remove dots",
        1 => "Add a dot",
        _ => $"Add {dots} dots",
    };

    protected override bool PushesMusic => true;

    protected override bool LeavesOutGraceBeats => true;

    protected override string Check(Beat beat)
    {
        string problem = CheckLength(beat.Duration, dots);
        return problem.Length > 0 ? problem : base.Check(beat);
    }

    protected override SkipReason? LeftOutReason(Beat beat) => LengthSkipReason(beat, CheckLength(beat.Duration, 0).Length > 0);

    protected override NewLength LengthFor(Beat beat) => new(beat.Duration, dots, false);

    protected override void ReleaseTies(Beat beat) => ReleaseTiesOfShorterBeat(beat);
}

/// <summary>Makes every beat one step longer or shorter (a range doubles or halves). Shorter beats leave rests, longer ones must fit the bar.</summary>
public sealed class ScaleLengthsCommand(IReadOnlyList<BeatPosition> positions, bool longer) : RhythmCommand(positions), ICarriesMarks
{
    public override string Description => longer ? "Lengthen notes" : "Shorten notes";

    // One chosen place is the user correcting that note's length; several are one rule for all, which nobody has listened to.
    public bool CarriesMarks => Positions.Count > 1;

    protected override bool PushesMusic => true;

    protected override bool LeavesOutGraceBeats => true;

    protected override string Check(Beat beat)
    {
        string problem = LengthProblem(Scaled(beat), (int)beat.Dots);
        if (LengthProblem(Scaled(beat), 0).Length > 0)
        {
            return longer ? "This note is already a 1/1 note, the longest length." : "This note is already a 1/64 note, the shortest length.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        return base.Check(beat);
    }

    protected override SkipReason? LeftOutReason(Beat beat) => LengthSkipReason(beat, LengthProblem(Scaled(beat), 0).Length > 0);

    // Four whole notes made shorter are two: more than a length that can be chosen, but one a file holds.
    private string LengthProblem(Duration result, int resultDots) =>
        !longer && result == Duration.DoubleWhole ? "" : CheckLength(result, resultDots);

    protected override NewLength LengthFor(Beat beat) => new(Scaled(beat), (int)beat.Dots, false);

    protected override void ReleaseTies(Beat beat) => ReleaseTiesOfShorterBeat(beat);

    private Duration Scaled(Beat beat) => longer ? OneLonger(beat.Duration) : OneShorter(beat.Duration);
}

/// <summary>Turns beats into rests of the chosen length, or puts a new rest in front of a beat.</summary>
public sealed class RestCommand : RhythmCommand
{
    private readonly Duration duration;
    private readonly bool insert;

    private RestCommand(IReadOnlyList<BeatPosition> positions, Duration duration, bool insert) : base(positions)
    {
        this.duration = duration;
        this.insert = insert;
    }

    public override string Description => insert ? $"Insert rest {Name(duration)}" : $"Make rest {Name(duration)}";

    protected override bool WritesIntoRepeatedBar => true;

    /// <summary>The beats lose their notes and get this length; the rest of their time becomes rests.</summary>
    public static RestCommand ToRest(IReadOnlyList<BeatPosition> positions, Duration duration) => new(positions, duration, false);

    /// <summary>A rest of this length goes in front of the beat; the later beats move on, so the bar needs room.</summary>
    public static RestCommand Insert(BeatPosition position, Duration duration) => new([position], duration, true);

    protected override string Check(Beat beat)
    {
        string problem = CheckLength(duration, 0);
        // A bar the track does not play holds only a stand-in, which the rest takes the place of.
        if (problem.Length > 0 || insert || BarRebuild.IsUnused(beat.Voice))
        {
            return problem;
        }

        return base.Check(beat);
    }

    protected override NewLength LengthFor(Beat beat) => new(duration, 0, true);

    protected override void Change(Beat beat)
    {
        if (BarRebuild.IsUnused(beat.Voice))
        {
            UseEmptySpaceCommand.WriteInto(UseEmptySpaceCommand.FillUnused(beat, Ids), duration, Ids);
            return;
        }

        if (insert)
        {
            InsertRest(beat.Voice, beat.Voice.Beats.IndexOf(beat), duration, 0, Ids);
            return;
        }

        base.Change(beat);
    }
}

/// <summary>
/// Writes a note of the chosen length into empty space (the beat the cursor is on and the empty beats right after it): the beat becomes a rest
/// of that length, ready to take the note, and the time left of the space stays empty. Space shorter than the length becomes plain rests
/// that the length change after this step lengthens like any rests (pushing music on, tying into the next bar).
/// </summary>
public sealed class UseEmptySpaceCommand(BeatPosition position, Duration length) : RhythmCommand([position])
{
    public override string Description => $"Use empty space {Name(length)}";

    protected override bool WritesIntoRepeatedBar => true;

    /// <summary>The time of the empty beat and of the empty beats right after it, in ticks; the whole bar for the stand-in of an unused voice.</summary>
    public static int SpaceTicks(Beat beat) =>
        BarRebuild.IsUnused(beat.Voice) ? BarRebuild.UnusedTicks(beat.Voice) : EmptyRun(beat).Sum(empty => Ticks(empty.Duration, (int)empty.Dots));

    protected override string Check(Beat beat)
    {
        string problem = CheckLength(length, 0);
        if (problem.Length > 0)
        {
            return problem;
        }

        return beat.IsEmpty ? "" : "This beat is not empty space.";
    }

    protected override void Change(Beat beat) => WriteInto(FillUnused(beat, Ids), length, Ids);

    /// <summary>
    /// In an unused voice the stand-in becomes empty space of the bar's length, and the first beat of that space is returned; any other beat is returned
    /// as it is. The caller's undo record holds the stand-in.
    /// </summary>
    internal static Beat FillUnused(Beat beat, IdSource ids)
    {
        var voice = beat.Voice;
        if (!BarRebuild.IsUnused(voice))
        {
            return beat;
        }

        var space = BarRebuild.SpaceForUnused(voice, ids);
        voice.Beats.Clear();
        space.ForEach(voice.AddBeat);
        return space[0];
    }

    /// <summary>Writes a rest of the length into the empty space that starts at the beat.</summary>
    internal static void WriteInto(Beat beat, Duration length, IdSource ids)
    {
        var run = EmptyRun(beat);
        int lengthTicks = Ticks(length, 0);
        int spaceTicks = run.Sum(empty => Ticks(empty.Duration, (int)empty.Dots));
        if (spaceTicks < lengthTicks)
        {
            run.ForEach(empty => empty.IsEmpty = false);
            return;
        }

        var voice = beat.Voice;
        int at = voice.Beats.IndexOf(beat);
        for (int count = 0; count < run.Count; count++)
        {
            voice.Beats.RemoveAt(at);
        }

        Renumber(voice, at);
        InsertRest(voice, at, length, 0, ids);
        BarRebuild.CarrySounds(run[0], voice.Beats[at]);
        voice.Beats[at++].Text = run[0].Text;
        foreach (var piece in BeatChunker.RestPieces(spaceTicks - lengthTicks))
        {
            InsertRest(voice, at, piece.Duration, piece.Dots, ids);
            voice.Beats[at++].IsEmpty = true;
        }
    }

    private static List<Beat> EmptyRun(Beat beat) =>
        beat.Voice.Beats.Skip(beat.Voice.Beats.IndexOf(beat)).TakeWhile(next => next.IsEmpty).ToList();
}

/// <summary>
/// Clears each bar of the beats: the first voice becomes one whole-bar rest (several rests when the time signature needs them),
/// the other voices of the bar are emptied, and ties into or out of the bar go.
/// </summary>
public sealed class ClearBarsCommand(IReadOnlyList<BeatPosition> positions) : RhythmCommand(positions)
{
    public override string Description => "Clear bars";

    protected override bool WritesIntoRepeatedBar => true;

    protected override string UnchangedProblem(List<Beat> beats) =>
        beats.All(beat => IsCleared(beat.Voice.Bar)) ? "The bar is empty already." : "";

    /// <summary>Whether voice 1 holds just the rests the command would write, with nothing on them, and the other voices nothing.</summary>
    private static bool IsCleared(Bar bar)
    {
        bool hasOtherMusic = bar.Voices.Skip(1).Any(voice => !voice.IsEmpty && voice.Beats.Any(beat => !beat.IsEmpty));
        if (bar.SimileMark != SimileMark.None || hasOtherMusic || bar.Voices[0].IsEmpty)
        {
            return false;
        }

        var beats = bar.Voices[0].Beats;
        var pieces = BeatChunker.RestPieces((int)BarRules.LengthOf(bar.MasterBar));
        return beats.Count == pieces.Count
            && beats.Zip(pieces).All(pair => IsBareRest(pair.First) && pair.First.Duration == pair.Second.Duration && (int)pair.First.Dots == pair.Second.Dots);
    }

    private static bool IsBareRest(Beat beat) =>
        !beat.IsEmpty && LengthenIntoGapsCommand.HasNothingToPlay(beat) && !HeldRestMarks.HasMarks(beat) && beat.Automations.Count == 0
        && beat.Fermata is null && beat.TupletNumerator <= 1 && !beat.IsLegatoOrigin && beat.Ottava == Ottavia.Regular && beat.Crescendo == CrescendoType.None;

    /// <summary>Clearing a bar takes its marks too.</summary>
    protected override bool HandsOverRestMarks => false;

    /// <summary>The named beats and, for their bars, the first beat of every other voice that has music.</summary>
    protected override List<Beat?> TargetBeats(Score score)
    {
        var named = base.TargetBeats(score);
        var otherVoices = named.OfType<Beat>().SelectMany(beat => beat.Voice.Bar.Voices).Where(voice => !voice.IsEmpty && voice.Beats.Count > 0);
        return named.Concat(otherVoices.Select(voice => (Beat?)voice.Beats[0])).Distinct().ToList();
    }

    protected override string Check(Beat beat)
    {
        return beat.Voice.IsEmpty ? EmptyBarProblem : "";
    }

    /// <summary>Every beat of the bar goes, so a tie into or out of the bar goes too.</summary>
    protected override IEnumerable<Beat> TiesToRelease(List<Beat> beats) => beats.SelectMany(beat => beat.Voice.Beats).Distinct();

    protected override void Change(Beat beat)
    {
        var voice = beat.Voice;
        if (voice.Beats.IndexOf(beat) < 0)
        {
            return; // an earlier change of this voice has cleared the whole bar already
        }

        // A pickup is as long as its notes, so its length is read before they go.
        int barTicks = (int)BarRules.LengthOf(voice.Bar.MasterBar);
        var loudness = voice.Beats[0].Dynamics;
        voice.Beats.Clear();
        if (voice.Index > 0)
        {
            voice.Beats.Add(new Beat { Voice = voice, IsEmpty = true, Duration = Duration.Quarter, Id = Ids.TakeBeatId() });
            return;
        }

        foreach (var piece in BeatChunker.RestPieces(barTicks))
        {
            InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, Ids, loudness);
        }
    }

}

/// <summary>Splits each beat into two of half its length with the same notes (not tied): a quarter becomes two eighths.</summary>
public sealed class SplitCommand(IReadOnlyList<BeatPosition> positions) : RhythmCommand(positions)
{
    private readonly List<Beat> secondHalves = [];

    public override string Description => "Split notes";

    protected override bool LeavesOutGraceBeats => true;

    protected override string Check(Beat beat)
    {
        string problem = base.Check(beat);
        if (problem.Length > 0)
        {
            return problem;
        }

        return beat.Duration == Duration.SixtyFourth ? "This note is already a 1/64 note, the shortest length, so it cannot be split." : "";
    }

    protected override SkipReason? LeftOutReason(Beat beat) => LengthSkipReason(beat, beat.Duration == Duration.SixtyFourth);

    /// <summary>The beat keeps its start and its end, so its ties stay: <see cref="Change"/> moves the one into the next note to the second half.</summary>
    protected override void ReleaseTies(Beat beat)
    {
    }

    protected override void Prepare(List<Beat> beats) => secondHalves.Clear();

    protected override IEnumerable<Beat> ResultBeats(List<Beat> beats) => beats.Concat(secondHalves);

    protected override void Change(Beat beat)
    {
        var half = OneShorter(beat.Duration);
        NoteHeads.SetLength(beat, half, (int)beat.Dots);
        var voice = beat.Voice;
        var second = InsertCopy(voice, voice.Beats.IndexOf(beat) + 1, beat, half, (int)beat.Dots, false, Ids);
        secondHalves.Add(second);
        CutPieces.Share([beat, second]);
        // The second half is struck, and a note that was held from this beat is held from it now: finishing the bars makes that link.
        foreach (var note in beat.Notes)
        {
            note.TieDestination = null;
        }
    }
}

/// <summary>
/// Joins each run of selected beats in a row (one voice, one bar) into one note with the first beat's notes and the time of
/// them all; a time no single length can write becomes tied pieces, the longest first. Nothing after the run moves. A grace note
/// takes no time: one before the run stays, one between two joined notes goes with the note it belongs to. A tie is cut only where the
/// join changes it, and the marks of the later beats are handed on (<see cref="RemovedBeatMarks"/>).
/// </summary>
public sealed class JoinCommand(IReadOnlyList<BeatPosition> positions) : RhythmCommand(positions)
{
    private const string NothingToJoin = "Select two or more notes or rests in a row, in one bar, to join them.";

    private readonly Dictionary<Beat, List<Beat>> runs = [];
    private readonly HashSet<Beat> inRuns = [];
    private readonly List<string> lostMarks = [];
    private readonly Dictionary<Beat, JoinedMarks> joinedMarks = [];
    private JoinReport report = new();
    private List<List<Beat>> selectedRuns = [];

    public override string Description => "Join notes";

    protected override bool NamesRefusedPlace => true;

    protected override bool HandsOverRestMarks => false;

    protected override string Notice => string.Join(" ", lostMarks.Concat(report.Sentences()));

    protected override bool LeavesOutGraceBeats => true;

    public override EditResult Apply(Score score)
    {
        var beats = TargetBeats(score).OfType<Beat>().Where(beat => !IsGraceBeat(beat)).ToList();
        selectedRuns = RunsOf(beats);
        return selectedRuns.Count == 0 ? EditResult.Refused(NothingToJoin) : base.Apply(score);
    }

    protected override string Check(Beat beat) => JoinsInsideTuplet(beat) ? "" : base.Check(beat);

    /// <summary>Notes of one tuplet group join when the time of them all is one written value; the joined note stays in the tuplet.</summary>
    private bool JoinsInsideTuplet(Beat beat)
    {
        var run = selectedRuns.FirstOrDefault(members => members.Contains(beat));
        if (run is null || !VoiceFlow.IsTuplet(beat))
        {
            return false;
        }

        var group = TupletGroups.Of(beat.Voice.Beats).FirstOrDefault(members => members.Contains(beat));
        int total = run.Sum(member => Ticks(member.Duration, (int)member.Dots));
        return group is not null && run.All(group.Contains) && BeatChunker.RestPieces(total).Count == 1;
    }

    /// <summary>Only joined beats change; a selected beat outside a run keeps its ties.</summary>
    protected override IEnumerable<Beat> TiesToRelease(List<Beat> beats)
    {
        // Which part is held from which is only known before the ties are released.
        joinedMarks.Clear();
        selectedRuns.ForEach(run => joinedMarks[run[0]] = JoinedMarks.Take(run));
        return selectedRuns.SelectMany(run => run);
    }

    /// <summary>
    /// The first beat keeps its start, so the tie into it stays. The tie out of the last beat stays when the joined note has that note, so the
    /// note after is then held from the joined one.
    /// </summary>
    protected override void ReleaseTies(Beat beat)
    {
        var run = selectedRuns.First(members => members.Contains(beat));
        if (beat == run[0])
        {
            beat.Notes.ToList().ForEach(TieRelease.ReleaseToAfter);
            return;
        }

        if (beat != run[^1])
        {
            TieRelease.Release(beat);
            return;
        }

        foreach (var note in beat.Notes)
        {
            ReleaseLastNote(note, run[0]);
        }
    }

    private static void ReleaseLastNote(Note note, Beat first)
    {
        TieRelease.ReleaseFromBefore(note);
        if (!first.Notes.Any(other => IsSameNote(other, note)))
        {
            TieRelease.ReleaseToAfter(note);
        }
    }

    private static bool IsSameNote(Note first, Note other) => first.Beat.Voice.Bar.Staff.IsStringed
        ? first.String == other.String && first.Fret == other.Fret
        : first.RealValue == other.RealValue;

    /// <summary>The joined note ends where the last note did, so it slides or hammers on to the next note as that one did (also when it did neither).</summary>
    private static void TakeEndMarks(Beat first, Beat last)
    {
        foreach (var note in first.Notes)
        {
            if (last.Notes.FirstOrDefault(other => IsSameNote(note, other)) is { } end)
            {
                note.SlideOutType = end.SlideOutType;
                note.IsHammerPullOrigin = end.IsHammerPullOrigin;
            }
        }
    }

    protected override void Prepare(List<Beat> beats)
    {
        runs.Clear();
        inRuns.Clear();
        lostMarks.Clear();
        report = new JoinReport();
        foreach (var run in RunsOf(beats))
        {
            runs[run[0]] = run;
            inRuns.UnionWith(run);
        }
    }

    protected override void Change(Beat beat)
    {
        if (runs.TryGetValue(beat, out var run))
        {
            Join(run);
        }
    }

    /// <summary>The runs of two or more beats that follow each other in their voice; grace beats between them do not end a run.</summary>
    private static List<List<Beat>> RunsOf(List<Beat> beats)
    {
        var found = new List<List<Beat>>();
        foreach (var voice in beats.GroupBy(beat => beat.Voice))
        {
            var run = new List<Beat>();
            foreach (var beat in voice.OrderBy(beat => beat.Index))
            {
                if (run.Count > 0 && !IsNextRealBeat(run[^1], beat))
                {
                    AddRun(found, run);
                    run = [];
                }

                run.Add(beat);
            }

            AddRun(found, run);
        }

        return found;
    }

    private static bool IsNextRealBeat(Beat earlier, Beat later) =>
        later.Voice.Beats.Skip((int)earlier.Index + 1).Take((int)(later.Index - earlier.Index) - 1).All(IsGraceBeat);

    private static void AddRun(List<List<Beat>> found, List<Beat> run)
    {
        if (run.Count > 1)
        {
            found.Add(run);
        }
    }

    private void Join(List<Beat> run)
    {
        var first = run[0];
        var voice = first.Voice;
        int total = run.Sum(beat => Ticks(beat.Duration, (int)beat.Dots));
        int at = voice.Beats.IndexOf(first);
        // Everything up to the last joined beat goes, the grace beats in between too.
        int removedBeats = voice.Beats.IndexOf(run[^1]) - at;
        var gone = WithStarts(voice.Beats.Skip(at).Take(removedBeats + 1)).Skip(1).ToList();
        bool slurGoesOn = run[^1].IsLegatoOrigin;
        TakeEndMarks(first, run[^1]);
        // The joined note ends where the last one did; Share hands the mark on to the last piece.
        first.BeamingMode = run[^1].BeamingMode;
        for (int removed = 0; removed < removedBeats; removed++)
        {
            voice.Beats.RemoveAt(at + 1);
        }

        Renumber(voice, at);
        var pieces = BeatChunker.RestPieces(total);
        NoteHeads.SetLength(first, pieces[0].Duration, pieces[0].Dots);
        bool tied = first.Notes.Count > 0;
        for (int index = 1; index < pieces.Count; index++)
        {
            InsertCopy(voice, at + index, first, pieces[index].Duration, pieces[index].Dots, tied, Ids);
        }

        var joined = voice.Beats.Skip(at).Take(pieces.Count).ToList();
        CutPieces.Share(joined);
        BeamTool.AfterNewLength(joined[^1]);
        HandOverMarks(gone, WithStarts(joined).ToList());
        if (joinedMarks.TryGetValue(first, out var marks))
        {
            marks.Write(joined, report);
        }
        // The last piece ends the joined note; those before it need the mark when a slur comes in or goes on, so it reaches the end of the tie.
        bool hasSlur = slurGoesOn || BarRules.BeatBefore(first)?.IsLegatoOrigin == true;
        joined.ForEach(piece => piece.IsLegatoOrigin = piece == joined[^1] ? slurGoesOn : hasSlur);
    }

    /// <summary>Each beat with the ticks from the first one to its start; a grace note takes no time.</summary>
    private static IEnumerable<(Beat Beat, int Start)> WithStarts(IEnumerable<Beat> beats)
    {
        int start = 0;
        foreach (var beat in beats)
        {
            yield return (beat, start);
            start += IsGraceBeat(beat) ? 0 : Ticks(beat.Duration, (int)beat.Dots);
        }
    }

    /// <summary>A mark stays at its place when a tied piece starts there, else it goes to the joined note.</summary>
    private void HandOverMarks(List<(Beat Beat, int Start)> gone, List<(Beat Beat, int Start)> pieces)
    {
        foreach (var (beat, start) in gone)
        {
            var target = pieces.FirstOrDefault(piece => piece.Start == start).Beat ?? pieces[0].Beat;
            lostMarks.AddRange(RemovedBeatMarks.HandOver(beat, target));
        }
    }
}

/// <summary>
/// Deletes the beats: they become rests of their own length, or they become empty space (the time stays, later beats keep their start, nothing is drawn or played there).
/// </summary>
public sealed class DeleteBeatsCommand : RhythmCommand
{
    private readonly bool leavesSpace;
    private bool isTypedOver;

    private DeleteBeatsCommand(IReadOnlyList<BeatPosition> positions, bool leavesSpace = false) : base(positions) => this.leavesSpace = leavesSpace;

    /// <summary>Set by a command that takes the emptied grace beats out itself, after its last step, so the places of its other beats stay right.</summary>
    internal bool KeepsEmptyGraceBeats { get; init; }

    public override string Description => leavesSpace ? "Delete rest" : "Delete notes";

    /// <summary>Every beat becomes a rest of the same length; later notes keep their time.</summary>
    public static DeleteBeatsCommand LeaveRests(IReadOnlyList<BeatPosition> positions, bool keepsEmptyGraceBeats = false) =>
        new(positions) { KeepsEmptyGraceBeats = keepsEmptyGraceBeats };

    /// <summary>
    /// As <see cref="LeaveRests"/>, for a note that is typed over the beat right after: the beat keeps its length, dots and tuplet and the marks of
    /// its notes, and a grace beat stays to take the new note.
    /// </summary>
    public static DeleteBeatsCommand ForTypingOver(BeatPosition position) => new([position]) { KeepsEmptyGraceBeats = true, isTypedOver = true };

    protected override bool KeepsNoteMarks => isTypedOver;

    /// <summary>
    /// Each rest becomes empty space. alphaTab times a beat from the beats before it, so taking a beat out would pull the later notes earlier; the beat
    /// stays as alphaTab's own empty beat (a rest that is not drawn and sounds nothing), which keeps every later start.
    /// </summary>
    public static DeleteBeatsCommand LeaveSpace(IReadOnlyList<BeatPosition> positions) => new(positions, true);

    protected override string Check(Beat beat)
    {
        // Empty space in a tuplet would leave a broken group, so only the rest-leaving delete may touch tuplets.
        if (leavesSpace)
        {
            return base.Check(beat);
        }

        // An empty grace beat (a saved song can hold one, also as empty space) is still there to delete.
        return beat.IsEmpty && !EmptyGraceBeats.IsOne(beat) ? EmptyBarProblem : "";
    }

    protected override NewLength LengthFor(Beat beat) => new(beat.Duration, (int)beat.Dots, true);

    protected override void DropEmptiedGraceBeats(List<Beat> beats)
    {
        if (!KeepsEmptyGraceBeats)
        {
            EmptyGraceBeats.Drop(beats);
        }
    }

    protected override void Change(Beat beat)
    {
        if (leavesSpace)
        {
            beat.IsEmpty = true;
            beat.DeadSlapped = false;
            return;
        }

        base.Change(beat);
    }
}

/// <summary>
/// Ties each beat to the beat before it (also across a barline): each note takes the string and fret of the note before
/// it on its string, or a rest takes over the notes before as tied notes. On a track without strings the note before must have the same pitch
/// (a single note after a single note takes its pitch). <paramref name="onlyString"/> ties only the note with that key and
/// <paramref name="keysPerBeat"/> only the listed notes of each beat; a note's key is its string, or its pitch without strings (<see cref="Selection.NoteKey"/>).
/// alphaTab's finishing links the tie and gives the note its pitch.
/// </summary>
public sealed class TieCommand(IReadOnlyList<BeatPosition> positions, int? onlyString = null, IReadOnlyDictionary<BeatPosition, IReadOnlyCollection<int>>? keysPerBeat = null) : IEditCommand
{
    private const string GraceInTheWay = "This note has a grace note on its string, so it cannot be held from the note before: delete the grace note first.";

    private BeatSnapshot? snapshot;
    private readonly List<Note> made = [];
    private readonly List<FullBarRest> rewritten = [];
    private IdSource ids = null!;
    private readonly WrittenRepeats repeats = new();
    private int droppedJoins;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => "Tie notes";

    public EditResult Apply(Score score)
    {
        List<Beat?> NamedBeats() => positions.Distinct().OrderBy(position => (position.Track, position.Staff, position.Voice, position.Bar, position.Beat))
            .Select(position => Selection.Find(score, position)).ToList();
        var beats = NamedBeats();
        if (beats.Count == 0 || beats.Contains(null))
        {
            return EditResult.Refused(beats.Count == 0 ? "Select a note or rest first." : "There is no such beat in this song.");
        }

        // A rest in a bar with a percent sign gets held notes, so the bar is written out first.
        repeats.Write(beats.OfType<Beat>().Select(beat => beat.Voice.Bar));
        var tied = NamedBeats().OfType<Beat>().ToList();
        // The beats before are saved too: tying changes the tie link on their notes, and the exact length on the first note of the tie.
        // Grace notes can stand between, so the beats back to the last main beat are all saved.
        var touched = tied.Concat(tied.SelectMany(BeatsBackToMain)).Distinct().ToList();
        snapshot = BeatSnapshot.Take(touched.Concat(TieRelease.Partners(touched)));
        made.Clear();
        rewritten.Clear();
        droppedJoins = 0;
        ids = new IdSource(score);
        foreach (var beat in tied)
        {
            string problem = Tie(beat);
            if (problem.Length > 0)
            {
                Undo(score);
                return EditResult.Refused(problem);
            }
        }

        var result = BarRules.FinishAndCheck(snapshot);
        if (!result.Success)
        {
            Undo(score);
            return result;
        }

        made.ForEach(ForgetExactLengthsOfTie);
        NoteCommand.RefreshBars(snapshot.Bars);
        var said = droppedJoins > 0 ? result with { Message = LooseJoins.Sentence(droppedJoins) } : result;
        return repeats.AddTo(said);
    }

    // The held note sounds from the first note of the tie on, for as long as the tie is written.
    private static void ForgetExactLengthsOfTie(Note held)
    {
        NoteLength.ForgetExactLength(SkipRules.FirstOfTie(held));
        NoteLength.ForgetExactLength(held);
    }

    public void Undo(Score score)
    {
        rewritten.ForEach(rest => rest.Undo());
        rewritten.Clear();
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
        repeats.Undo();
    }

    /// <summary>"" when the beat is tied now, else the refusal sentence.</summary>
    private string Tie(Beat beat)
    {
        if (beat.Voice.Bar.Staff.IsPercussion)
        {
            return "Drum hits do not tie.";
        }

        var before = BarRules.BeatBefore(beat);
        if (before is null || before.Notes.Count == 0)
        {
            return "There is no note before this one to tie to.";
        }

        if (beat.Notes.Count == 0)
        {
            var back = BeatsBackToMain(beat).ToList();
            var main = back[^1];
            if (main.GraceType != GraceType.None || main.Notes.Count == 0)
            {
                return "There is no note before this one to tie to.";
            }

            if (HasGraceOnStringOf(back, main))
            {
                return GraceInTheWay;
            }

            if (FullBarRest.Write(beat, ids) is { } rest)
            {
                rewritten.Add(rest);
            }

            TieRestToBefore(beat, main);
            return "";
        }

        var keys = keysPerBeat?.GetValueOrDefault(BeatPosition.Of(beat));
        var notes = beat.Notes.Where(note => onlyString is null || Selection.NoteKey(note) == onlyString)
            .Where(note => keys is null || keys.Contains(Selection.NoteKey(note))).ToList();
        return beat.Voice.Bar.Staff.IsStringed ? TieOnStrings(notes, before) : TiePitches(beat, notes, before);
    }

    // A tied note takes the string and fret of the note before it on its string (the same string and fret is the same pitch), and like them
    // that note's harmonic and x, also when it had others.
    private string TieOnStrings(List<Note> notes, Beat before)
    {
        var origins = notes.Select(note => OriginOnString(note, before)).ToList();
        if (notes.Count == 0 || origins.Contains(null))
        {
            return "There is no note on this string before it to tie to.";
        }

        // The file keeps only the mark "held": opened again, the note would take the fret of the grace note.
        if (notes.Zip(origins).Any(pair => pair.Second!.Beat.GraceType != GraceType.None && pair.Second.Fret != pair.First.Fret))
        {
            return GraceInTheWay;
        }

        made.AddRange(notes.Where(note => !note.IsTieDestination));
        foreach (var (note, origin) in notes.Zip(origins))
        {
            // A hammer-on or slide from the note before would now lead into that note's own held part.
            if (!note.IsTieDestination && LooseJoins.TargetOf(origin!) == note)
            {
                droppedJoins += LooseJoins.Cut(origin!);
            }

            note.Fret = origin!.Fret;
            CopyHarmonicAndMute(origin, note);
            note.IsTieDestination = true;
            // The link is set here: past a grace note, finishing the bar keeps a tie only when it is there already.
            note.TieOrigin = origin;
        }

        return "";
    }

    /// <summary>The note the note on this string is held from: grace notes on other strings are passed over; null when there is none.</summary>
    private static Note? OriginOnString(Note note, Beat before)
    {
        var from = before;
        while (from is not null && from.GraceType != GraceType.None && from.GetNoteOnString(note.String) is null)
        {
            from = BarRules.BeatBefore(from);
        }

        return from?.GetNoteOnString(note.String);
    }

    /// <summary>The beats before this one back to the last that is no grace note, nearest first.</summary>
    private static IEnumerable<Beat> BeatsBackToMain(Beat beat)
    {
        for (var before = BarRules.BeatBefore(beat); before is not null; before = BarRules.BeatBefore(before))
        {
            yield return before;
            if (before.GraceType == GraceType.None)
            {
                yield break;
            }
        }
    }

    private static bool HasGraceOnStringOf(List<Beat> back, Beat main) =>
        main.Voice.Bar.Staff.IsStringed
        && back.Where(other => other != main).Any(grace => main.Notes.Any(note => grace.GetNoteOnString(note.String) is not null));

    private string TiePitches(Beat beat, List<Note> notes, Beat before)
    {
        var origins = notes.Select(note => OriginByPitch(note, beat, before)).ToList();
        if (notes.Count == 0 || origins.Contains(null))
        {
            return "There is no note of this pitch before it to tie to.";
        }

        made.AddRange(notes.Where(note => !note.IsTieDestination));
        foreach (var (note, origin) in notes.Zip(origins))
        {
            note.Octave = origin!.Octave;
            note.Tone = origin.Tone;
            note.AccidentalMode = origin.AccidentalMode;
            CopyHarmonicAndMute(origin, note);
            note.IsTieDestination = true;
        }

        return "";
    }

    private static void CopyHarmonicAndMute(Note from, Note to)
    {
        to.HarmonicType = from.HarmonicType;
        to.HarmonicValue = from.HarmonicValue;
        to.IsDead = from.IsDead;
    }

    private static Note? OriginByPitch(Note note, Beat beat, Beat before)
    {
        bool isOneAfterOne = beat.Notes.Count == 1 && before.Notes.Count == 1;
        return before.Notes.FirstOrDefault(other => other.RealValue == note.RealValue) ?? (isOneAfterOne ? before.Notes[0] : null);
    }

    private void TieRestToBefore(Beat beat, Beat before)
    {
        beat.IsEmpty = false;
        beat.DeadSlapped = false;
        foreach (var origin in before.Notes)
        {
            var held = new Note { Id = ids.TakeNoteId(), IsTieDestination = true, TieOrigin = origin };
            CopyPlace(origin, held);
            beat.AddNote(held);
            MoveEndMarks(origin, held);
        }

        NoteCommand.NumberNotes(beat);
        made.AddRange(beat.Notes);
    }

    // The sound ends on the held note now, so a hammer-on or slide leaves from there; finishing the bars finds its next note.
    private static void MoveEndMarks(Note origin, Note held)
    {
        held.IsHammerPullOrigin = origin.IsHammerPullOrigin;
        held.SlideOutType = origin.SlideOutType;
        LooseJoins.Cut(origin);
        origin.SlideOutType = SlideOutType.None;
    }

    private static void CopyPlace(Note from, Note to)
    {
        if (from.Beat.Voice.Bar.Staff.IsStringed)
        {
            to.String = from.String;
            to.Fret = from.Fret;
            return;
        }

        to.Octave = from.Octave;
        to.Tone = from.Tone;
        to.AccidentalMode = from.AccidentalMode;
    }
}

/// <summary>Makes N notes in the time of M (3 in 2, 2 in 3, 5, 6 or 7 in 4, 9 in 8, or any ratio of <see cref="CustomTuplet"/>) of the beats: whole groups of N beats of one length in a row.</summary>
public sealed class TupletCommand(IReadOnlyList<BeatPosition> positions, int notes, int inTimeOf) : RhythmCommand(positions)
{
    internal static readonly (int Notes, int InTimeOf)[] Allowed = [(3, 2), (2, 3), (5, 4), (6, 4), (7, 4), (9, 8)];

    /// <summary>The time each group no longer needs, under its last beat (negative for a duplet).</summary>
    private readonly Dictionary<Beat, int> gapAfter = [];

    /// <summary>The selected places of each bar and voice (beat 0 as the key), first to last: a search of the whole selection for every beat took seconds.</summary>
    private Dictionary<BeatPosition, List<int>> selectedByVoice = [];

    public override EditResult Apply(Score score)
    {
        selectedByVoice = Positions.Distinct().GroupBy(position => position with { Beat = 0 })
            .ToDictionary(group => group.Key, group => group.Select(position => position.Beat).Order().ToList());
        return base.Apply(score);
    }

    protected override bool LeavesOutGraceBeats => true;

    public override string Description => Allowed.Contains((notes, inTimeOf)) ? notes switch
    {
        2 => "Make duplet",
        3 => "Make triplet",
        5 => "Make quintuplet",
        6 => "Make sextuplet",
        7 => "Make septuplet",
        _ => "Make nonuplet",
    } : $"Make {notes}:{inTimeOf} tuplet";

    protected override string Check(Beat beat)
    {
        string ratioProblem = CustomTuplet.Problem(notes, inTimeOf);
        if (ratioProblem.Length > 0)
        {
            return ratioProblem;
        }

        string problem = base.Check(beat);
        if (problem.Length > 0 || GroupsOf(SelectedIn(beat.Voice)) is not null)
        {
            return problem;
        }

        return $"Select whole groups of {notes} notes in a row with the same length for {Counts.WithArticle($"{notes} in {inTimeOf} tuplet")}.";
    }

    protected override void Prepare(List<Beat> beats)
    {
        gapAfter.Clear();
        foreach (var group in beats.Select(beat => beat.Voice).Distinct().SelectMany(voice => GroupsOf(SelectedIn(voice))!))
        {
            gapAfter[group[^1]] = group.Sum(member => Ticks(member.Duration, (int)member.Dots)) * (notes - inTimeOf) / notes;
        }
    }

    protected override void Change(Beat beat)
    {
        beat.TupletNumerator = notes;
        beat.TupletDenominator = inTimeOf;
        if (!gapAfter.TryGetValue(beat, out int gap))
        {
            return;
        }

        // The last beat of a group: the time the group no longer needs becomes rests, so later notes keep their time. A duplet needs more time
        // than its two plain notes, which it takes from the rests behind it.
        int insertAt = beat.Voice.Beats.IndexOf(beat) + 1;
        if (gap < 0)
        {
            UseRestsAfter(beat.Voice, insertAt, -gap);
        }

        foreach (var piece in BeatChunker.RestPieces(Math.Max(gap, 0)))
        {
            InsertRest(beat.Voice, insertAt++, piece.Duration, piece.Dots, Ids);
        }
    }

    /// <summary>
    /// The groups the selected beats make; null when they do not make whole groups. Beats of one length make groups of as many notes as the
    /// ratio says; unequal ones (a quarter and an eighth) end a group where they add up to that many places of a plain note value.
    /// </summary>
    private List<List<Beat>>? GroupsOf(List<Beat> selected)
    {
        // In a row among the notes that have a time of their own: a grace note may stand between them.
        var timed = selected[0].Voice.Beats.Where(beat => !IsGraceBeat(beat)).SkipWhile(beat => beat != selected[0]).Take(selected.Count);
        if (!timed.SequenceEqual(selected))
        {
            return null;
        }

        return CutIntoGroups(selected, notes);
    }

    /// <summary>Cuts beats that stand in a row into groups of the ratio; null when they do not make whole groups.</summary>
    internal static List<List<Beat>>? CutIntoGroups(List<Beat> selected, int notes)
    {
        bool oneLength = selected.All(beat => beat.Duration == selected[0].Duration && beat.Dots == selected[0].Dots);
        var lengths = selected.Select(beat => Ticks(beat.Duration, (int)beat.Dots)).ToList();
        var groups = new List<List<Beat>>();
        int start = 0;
        while (start < selected.Count)
        {
            int size = oneLength ? notes : TupletGroups.SizeByPlainValue(lengths[start..], notes, false);
            if (size == 0 || start + size > selected.Count)
            {
                return null;
            }

            groups.Add(selected.GetRange(start, size));
            start += size;
        }

        return groups;
    }

    /// <summary>The selected beats of one voice, first to last.</summary>
    private List<Beat> SelectedIn(Voice voice) =>
        selectedByVoice[BeatPosition.Of(voice.Beats[0]) with { Beat = 0 }].Select(index => voice.Beats[index]).Where(beat => !IsGraceBeat(beat)).ToList();
}

/// <summary>
/// Takes the tie off each beat's notes (their link to the note before); the notes stay as they are. With <paramref name="onlyNotes"/> only those notes
/// of the beats are released (a beat position with the note's key, as the selection names it); null = every tied note of the beats.
/// </summary>
public sealed class UntieCommand(IReadOnlyList<BeatPosition> positions, IReadOnlyCollection<SelectedItem>? onlyNotes = null) : IEditCommand
{
    private BeatSnapshot? snapshot;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => "Remove tie";

    public EditResult Apply(Score score)
    {
        var beats = positions.Distinct().Select(position => Selection.Find(score, position)).ToList();
        if (beats.Count == 0 || beats.Contains(null))
        {
            return EditResult.Refused(beats.Count == 0 ? "Select a note or rest first." : "There is no such beat in this song.");
        }

        var untied = beats.OfType<Beat>().Where(beat => beat.Notes.Any(note => note.IsTieDestination)).ToList();
        if (untied.Count == 0)
        {
            return EditResult.Refused("There is no tie here to remove.");
        }

        // The beats before are saved too: the tie link is also on their notes, and the exact length on the first note of the tie.
        snapshot = BeatSnapshot.Take(untied.Concat(untied.Select(BarRules.BeatBefore).OfType<Beat>()).Concat(TieRelease.Partners(untied)).Distinct());
        var chosen = onlyNotes?.ToHashSet();
        foreach (var note in untied.SelectMany(beat => beat.Notes).Where(note => chosen is null || chosen.Contains(new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note)))))
        {
            TieRelease.ReleaseFromBefore(note);
        }

        var result = BarRules.FinishAndCheck(snapshot);
        if (result.Success)
        {
            NoteCommand.RefreshBars(snapshot.Bars);
        }

        return result;
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }
}

/// <summary>
/// Takes the tuplet off the whole group of each beat (groups are counted from the start of the run of tuplet beats). The
/// group takes its plain time again from the rests that followed it, so later notes keep their time; without those rests
/// the bar would be too long and the change is refused.
/// </summary>
public sealed class RemoveTupletCommand(IReadOnlyList<BeatPosition> positions) : RhythmCommand(positions)
{
    private const int NoTuplet = -1; // alphaTab's value for a beat that is not in a tuplet

    /// <summary>The time taken behind a beat: what a group (or a row of groups) grows by, under its last beat.</summary>
    private readonly Dictionary<Beat, int> growthAfter = [];

    /// <summary>The beats of the chosen groups: none of them gives its time away.</summary>
    private HashSet<Beat> chosenBeats = [];

    public override string Description => "Remove tuplet";

    protected override List<Beat?> TargetBeats(Score score)
    {
        growthAfter.Clear();
        var named = base.TargetBeats(score);
        if (named.Contains(null))
        {
            return named;
        }

        var groups = named.OfType<Beat>().Select(Group).DistinctBy(group => group[0]).ToList();
        groups.ForEach(RememberGrowth);
        AddUpRows(groups);
        chosenBeats = groups.SelectMany(group => group).ToHashSet();
        return groups.SelectMany(group => group).Distinct().Cast<Beat?>().ToList();
    }

    /// <summary>
    /// Groups that follow each other take their time once, behind the last of them: the rest there is for all of them. A group that needs
    /// less time (a duplet) ends such a row.
    /// </summary>
    private void AddUpRows(List<List<Beat>> groups)
    {
        Beat? rowEnd = null;
        foreach (var group in groups.OrderBy(group => group[0].Voice.Id).ThenBy(group => group[0].Index))
        {
            var end = group.LastOrDefault(growthAfter.ContainsKey);
            if (end is null)
            {
                continue;
            }

            bool needsLessTime = growthAfter[end] < 0;
            if (rowEnd is not null && IsRightBehind(rowEnd, group[0]))
            {
                growthAfter[end] += growthAfter[rowEnd];
                growthAfter.Remove(rowEnd);
            }

            rowEnd = needsLessTime ? null : end;
        }
    }

    /// <summary>Nothing but grace notes stands between the two beats of one voice.</summary>
    private static bool IsRightBehind(Beat earlier, Beat later) => earlier.Voice == later.Voice && earlier.Index < later.Index
        && earlier.Voice.Beats.Skip((int)earlier.Index + 1).Take((int)(later.Index - earlier.Index) - 1).All(beat => beat.GraceType != GraceType.None);

    protected override string Check(Beat beat) => IsTuplet(beat) ? "" : "This beat is not part of a tuplet.";

    protected override void Change(Beat beat)
    {
        int growth = growthAfter.GetValueOrDefault(beat);
        beat.TupletNumerator = NoTuplet;
        beat.TupletDenominator = NoTuplet;
        var voice = beat.Voice;
        int next = voice.Beats.IndexOf(beat) + 1;
        // The rests that follow give their time to the group; what is left of them stays a rest.
        UseRestsAfter(voice, next, growth, chosenBeats);

        // The plain notes of a duplet need less time than the group had: rests keep the later beats at their starts.
        foreach (var piece in BeatChunker.RestPieces(Math.Max(-growth, 0)))
        {
            InsertRest(voice, next++, piece.Duration, piece.Dots, Ids);
        }
    }

    private static bool IsTuplet(Beat beat) => beat.TupletNumerator > 1 || beat.TupletDenominator > 1;

    /// <summary>The tuplet beats of the group the beat is in (<see cref="TupletGroups"/>); a beat without a tuplet stands alone, so the check names it.</summary>
    private static List<Beat> Group(Beat beat)
    {
        var group = IsTuplet(beat) ? TupletGroups.Of(beat.Voice.Beats).FirstOrDefault(members => members.Contains(beat)) : null;
        return group?.Where(IsTuplet).ToList() ?? [beat];
    }

    /// <summary>A group takes its written time again: what its notes add up to, less what they sounded in. A grace note counts nothing.</summary>
    private void RememberGrowth(List<Beat> group)
    {
        var counted = group.Where(beat => beat.GraceType == GraceType.None && IsTuplet(beat)).ToList();
        if (counted.Count == 0)
        {
            return;
        }

        int written = counted.Sum(beat => Ticks(beat.Duration, (int)beat.Dots));
        int notes = (int)counted[0].TupletNumerator;
        growthAfter[counted[^1]] = written * (notes - (int)counted[0].TupletDenominator) / notes;
    }
}

/// <summary>
/// The loudness of a new rest, so a note typed on it sounds like the music around it (a new beat starts forte and would draw a stray "f"): that of the
/// last beat with notes before it in its voice, else of the first one after it, else of voice 1 at that time, else forte. Rests are never looked at:
/// theirs can differ from the notes around them.
/// </summary>
internal static class RestLoudness
{
    /// <summary>For a rest that goes into the voice at this place.</summary>
    public static DynamicValue At(Voice voice, int index) => Between(voice, voice.Beats.Take(index), voice.Beats.Skip(index));

    /// <summary>For a rest of the voice's bar with these beats in front of it and behind it (a bar that is being laid out again).</summary>
    public static DynamicValue Between(Voice voice, IEnumerable<Beat> before, IEnumerable<Beat> after)
    {
        var found = Nearest(voice.Bar, (int)voice.Index, before, after);
        if (found is null && voice.Index > 0)
        {
            found = NearestInVoiceOne(voice.Bar, before.Sum(BarRules.WrittenLength));
        }

        return found?.Dynamics ?? DynamicValue.F;
    }

    private static Beat? NearestInVoiceOne(Bar bar, double time)
    {
        var before = new List<Beat>();
        double start = 0;
        foreach (var beat in bar.Voices[0].Beats.TakeWhile(_ => start <= time))
        {
            before.Add(beat);
            start += BarRules.WrittenLength(beat);
        }

        return Nearest(bar, 0, before, bar.Voices[0].Beats.Skip(before.Count));
    }

    private static Beat? Nearest(Bar bar, int voiceIndex, IEnumerable<Beat> before, IEnumerable<Beat> after)
    {
        var bars = bar.Staff.Bars;
        int index = (int)bar.Index;
        var earlier = Enumerable.Range(0, index).Reverse().SelectMany(number => BeatsOf(bars[number], voiceIndex).Reverse());
        var later = bars.Skip(index + 1).SelectMany(other => BeatsOf(other, voiceIndex));
        return before.LastOrDefault(HasNotes)
            ?? earlier.FirstOrDefault(HasNotes)
            ?? after.FirstOrDefault(HasNotes)
            ?? later.FirstOrDefault(HasNotes);
    }

    private static IEnumerable<Beat> BeatsOf(Bar bar, int voiceIndex) => bar.Voices.ElementAtOrDefault(voiceIndex)?.Beats ?? Enumerable.Empty<Beat>();

    private static bool HasNotes(Beat beat) => beat.Notes.Count > 0;
}
