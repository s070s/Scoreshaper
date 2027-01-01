using AlphaTab.Model;
using AlphaTab.Rendering.Utils;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>What Move to voice and Copy voice share: making a voice slot exist in a bar, and putting a list of beats into a voice.</summary>
internal static class VoiceSlots
{
    /// <summary>The voice slot (0-based) holds music or rests in the bar.</summary>
    public static bool Exists(Bar bar, int index) => bar.Voices.Count > index && !bar.Voices[index].IsEmpty;

    /// <summary>
    /// Makes voice slot <paramref name="index"/> exist (with whole-bar rests) in each of the bars, the way Add voice does, and returns the Add voice steps
    /// it ran, so a command can undo them. Null with the sentence in <paramref name="problem"/> when a bar cannot take the voice; it has undone its own steps then.
    /// All steps number their new beats and voices from <paramref name="ids"/>: a scan of the song for each bar took minutes on a long song.
    /// </summary>
    public static List<AddVoiceCommand>? Ensure(Score score, IEnumerable<Bar> bars, int index, IdSource ids, out string problem)
    {
        var added = new List<AddVoiceCommand>();
        problem = "";
        var missing = bars.Where(bar => !Exists(bar, index)).ToList();
        while (missing.Count > 0 && problem.Length == 0)
        {
            problem = AddOneVoice(score, RunsInARow(missing), index, ids, added);
            missing = missing.Where(bar => !Exists(bar, index)).ToList();
        }

        if (problem.Length > 0)
        {
            UndoAll(score, added);
            return null;
        }

        return added;
    }

    /// <summary>One Add voice step for each run of bars, added to <paramref name="added"/>; "" or the sentence of the first refusal.</summary>
    private static string AddOneVoice(Score score, List<List<Bar>> runs, int index, IdSource ids, List<AddVoiceCommand> added)
    {
        foreach (var run in runs)
        {
            var first = run[0];
            var start = new BeatPosition((int)first.Staff.Track.Index, (int)first.Staff.Index, (int)first.Index, 0, 0);
            var step = new AddVoiceCommand(start, run.Count, ids) { Slot = index };
            var result = step.Apply(score);
            if (!result.Success)
            {
                return result.Message;
            }

            added.Add(step);
        }

        return "";
    }

    /// <summary>The bars as runs of neighbours in one staff: a step for each run finishes the bars once, a step for each bar took many seconds on a long song.</summary>
    private static List<List<Bar>> RunsInARow(List<Bar> bars)
    {
        var runs = new List<List<Bar>>();
        foreach (var bar in bars.OrderBy(bar => bar.Staff.Track.Index).ThenBy(bar => bar.Staff.Index).ThenBy(bar => bar.Index))
        {
            var before = runs.Count > 0 ? runs[^1][^1] : null;
            if (before is null || before.Staff != bar.Staff || before.Index + 1 != bar.Index)
            {
                runs.Add([]);
            }

            runs[^1].Add(bar);
        }

        return runs;
    }

    /// <summary>Takes the added voices out again, last step first.</summary>
    public static void UndoAll(Score score, List<AddVoiceCommand> steps)
    {
        for (int index = steps.Count - 1; index >= 0; index--)
        {
            steps[index].Undo(score);
        }
    }

    /// <summary>The voice's beats as they are now.</summary>
    public static List<Beat> Beats(Voice voice) => [.. voice.Beats];

    /// <summary>Makes the beats the whole content of the voice, in order (a beat that was in another voice joins this one).</summary>
    public static void Place(Voice voice, IReadOnlyList<Beat> beats)
    {
        voice.Beats.Clear();
        for (int index = 0; index < beats.Count; index++)
        {
            beats[index].Voice = voice;
            beats[index].Index = index;
            voice.Beats.Add(beats[index]);
        }
    }

    /// <summary>The written start and end of the beat in ticks from the bar start: what the beats before it in its voice take (a grace note takes nothing).</summary>
    public static (int Start, int End) Span(Beat beat)
    {
        double start = beat.Voice.Beats.TakeWhile(earlier => earlier != beat).Sum(earlier => BarRules.WrittenLength(earlier));
        return ((int)Math.Round(start), (int)Math.Round(start + BarRules.WrittenLength(beat)));
    }

    /// <summary>The automations of every beat in the bars, as they are now (Undo puts them back).</summary>
    public static List<(Beat Beat, List<Automation> Automations)> CaptureAutomations(IEnumerable<Bar> bars) =>
        [.. bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Select(beat => (beat, beat.Automations.ToList()))];

    /// <summary>The stems of beats that change their voice go back to automatic; gives back what they were, for Undo.</summary>
    public static List<(Beat Beat, BeamDirection? Stem, bool IsTurned)> TakeOffStems(List<Beat> beats)
    {
        List<(Beat Beat, BeamDirection? Stem, bool IsTurned)> taken = [.. beats.Select(beat => (beat, beat.PreferredBeamDirection, beat.InvertBeamDirection))];
        foreach (var beat in beats)
        {
            beat.PreferredBeamDirection = null;
            beat.InvertBeamDirection = false;
        }

        return taken;
    }

    public static void RestoreStems(List<(Beat Beat, BeamDirection? Stem, bool IsTurned)> taken)
    {
        foreach (var (beat, stem, isTurned) in taken)
        {
            beat.PreferredBeamDirection = stem;
            beat.InvertBeamDirection = isTurned;
        }
    }

    public static void RestoreAutomations(List<(Beat Beat, List<Automation> Automations)> captured)
    {
        foreach (var (beat, automations) in captured)
        {
            beat.Automations.Clear();
            automations.ForEach(beat.Automations.Add);
        }
    }

    /// <summary>The first beat of the song's first voice: it carries the track's instrument automation, which finishing gives to whichever beat is first.</summary>
    public static Beat? StartBeat(IEnumerable<Bar> bars) => bars.FirstOrDefault(bar => bar.Index == 0)?.Voices[0].Beats.FirstOrDefault();

    /// <summary>When another beat has become the first one, the old first beat hands its automations over (finishing would add a second instrument automation).</summary>
    public static void HandOverStart(Beat? oldStart, IEnumerable<Bar> bars)
    {
        var newStart = StartBeat(bars);
        if (oldStart is null || newStart is null || ReferenceEquals(oldStart, newStart))
        {
            return;
        }

        oldStart.Automations.ToList().ForEach(newStart.Automations.Add);
        oldStart.Automations.Clear();
    }

    /// <summary>"" when every voice is as long as expected to within a tick, else the sentence for the first that is not (a rest around a tuplet that no written rest can fill).</summary>
    public static string CheckLengths(Dictionary<Voice, double> expected)
    {
        var unfilled = expected.Keys.FirstOrDefault(voice => Math.Abs(BarRules.WrittenLength(voice) - expected[voice]) > BarRules.TickTolerance);
        return unfilled is null ? "" : $"Bar {unfilled.Bar.Index + 1}: the rests around the notes cannot be written in voice {unfilled.Index + 1}, so nothing was changed.";
    }

    public static bool Overlap((int Start, int End) first, (int Start, int End) second) => first.Start < second.End && second.Start < first.End;

    public static Beat NewRest(IdSource ids, Voice voice, Duration duration, int dots, DynamicValue dynamics) =>
        new() { Voice = voice, Duration = duration, Dots = dots, Id = ids.TakeBeatId(), Dynamics = dynamics };
}

/// <summary>
/// Move to voice: the selected notes go to voice <paramref name="voiceNumber"/> (1 to 4) of their staff, in the same bars and at the same times. A rest of the
/// same length stays where a beat lost all its notes; of a chord only the selected notes leave, and the beat keeps its text, chord name, lyrics, fermata and
/// sound changes. A tied note moves with its whole tie chain, also into the bars the selection does not reach. Where
/// the target voice has rests, they give way; the voice is made with rests where the bar does not have it yet. The grace notes of a beat that leaves go
/// along. Refused, with nothing changed: no note selected, a grace note without its note, notes already in that voice, and notes in the target voice at the same time. Undo puts every voice back as it was.
/// </summary>
public sealed class MoveToVoiceCommand(IReadOnlyList<SelectedItem> items, int voiceNumber) : IEditCommand
{
    private readonly List<(Voice Voice, List<Beat> Beats)> saved = [];
    private List<AddVoiceCommand> addedVoices = [];
    private List<Bar> changedBars = [];
    private List<(Beat Beat, List<Automation> Automations)> automations = [];
    private BeatSnapshot? dividedBefore;
    private NoteMarks? marks;
    private List<(Beat Beat, BeamDirection? Stem, bool IsTurned)> stems = [];
    private PartedJoins? parted;
    private HeldChanges? heldChanges;
    private List<(Beat Beat, bool HadSlur)> slurMarks = [];

    public string Description => $"Move to voice {voiceNumber}";

    /// <summary>How many hammer-ons, pull-offs and slides the move took off (valid after Apply).</summary>
    internal int DroppedJoins => parted?.Count ?? 0;

    public EditResult Apply(Score score)
    {
        saved.Clear();
        addedVoices = [];
        changedBars = [];
        automations = [];
        dividedBefore = null;
        stems = [];
        parted = null;
        heldChanges = null;
        slurMarks = [];
        if (voiceNumber < 1 || voiceNumber > AddVoiceCommand.MostVoices)
        {
            return EditResult.Refused("Choose voice 1, 2, 3 or 4.");
        }

        var beats = new List<Beat>();
        var selected = new Dictionary<Beat, List<Note>>();
        string problem = ChordWriting.CollectBeats(score, items, beats);
        if (problem.Length == 0 && beats.All(beat => beat.Notes.Count == 0))
        {
            problem = "Select the notes to move first.";
        }

        if (problem.Length == 0)
        {
            problem = MovePlanner.CollectNotes(score, items, selected);
        }

        var leaving = WithTieChains(selected.Values.SelectMany(notes => notes));
        AddGraceNotes(leaving);
        var moving = leaving.Select(note => note.Beat).Distinct()
            .OrderBy(beat => beat.Voice.Bar.Index).ThenBy(beat => beat.Voice.Index).ThenBy(beat => beat.Index).ToList();
        if (problem.Length == 0)
        {
            problem = Check(moving);
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        return Move(score, moving, leaving);
    }

    public void Undo(Score score)
    {
        heldChanges?.Undo();
        heldChanges = null;
        saved.ForEach(entry => VoiceSlots.Place(entry.Voice, entry.Beats));
        dividedBefore?.Restore();
        VoiceSlots.RestoreStems(stems);
        slurMarks.ForEach(entry => entry.Beat.IsLegatoOrigin = entry.HadSlur);
        VoiceSlots.RestoreAutomations(automations);
        marks?.Restore();
        parted?.Restore();
        AddVoiceCommand.Finish(changedBars);
        VoiceSlots.UndoAll(score, addedVoices);
    }

    /// <summary>The notes and every note tied to them, before and after; the notes already in the target voice are left out.</summary>
    private HashSet<Note> WithTieChains(IEnumerable<Note> notes)
    {
        var all = new HashSet<Note>(notes, ReferenceEqualityComparer.Instance);
        var queue = new Queue<Note>(all);
        while (queue.Count > 0)
        {
            var note = queue.Dequeue();
            var partners = new[] { note.TieOrigin, note.TieDestination }.OfType<Note>();
            foreach (var partner in partners.Where(all.Add))
            {
                queue.Enqueue(partner);
            }
        }

        all.RemoveWhere(note => note.Beat.Voice.Index == voiceNumber - 1);
        return all;
    }

    /// <summary>Adds the notes of the grace beats before every beat that leaves whole: they would lead to nothing where they are.</summary>
    private static void AddGraceNotes(HashSet<Note> leaving)
    {
        var whole = leaving.Select(note => note.Beat).Distinct().Where(beat => beat.GraceType == GraceType.None && beat.Notes.All(leaving.Contains));
        leaving.UnionWith(whole.SelectMany(GraceNotesBefore.BeatsBefore).SelectMany(grace => grace.Notes).ToList());
    }

    /// <summary>The beat a grace note leads to is one of the moving beats.</summary>
    private static bool LeadsToOneOf(Beat grace, List<Beat> moving) =>
        grace.Voice.Beats.Skip((int)grace.Index).FirstOrDefault(beat => beat.GraceType == GraceType.None) is { } main && moving.Contains(main);

    /// <summary>"" when the beats can go, else the sentence that says why not. Changes nothing.</summary>
    private string Check(List<Beat> moving)
    {
        if (moving.Count == 0)
        {
            return $"The selected notes are in voice {voiceNumber} already.";
        }

        if (moving.Any(beat => beat.GraceType != GraceType.None && !LeadsToOneOf(beat, moving)))
        {
            return "A grace note moves with its note: select that note too.";
        }

        foreach (var group in moving.GroupBy(beat => beat.Voice.Bar))
        {
            var spans = group.Select(VoiceSlots.Span).ToList();
            bool movingOverlap = spans.Where((span, index) => spans.Where((other, otherIndex) => otherIndex != index).Any(other => VoiceSlots.Overlap(span, other))).Any();
            var bar = group.Key;
            if (movingOverlap)
            {
                return $"The selected notes in bar {bar.Index + 1} sound at the same time in two voices, so one voice cannot hold them: select the notes of one voice.";
            }

            bool targetHasNotes = VoiceSlots.Exists(bar, voiceNumber - 1)
                && bar.Voices[voiceNumber - 1].Beats.Where(beat => beat.Notes.Count > 0).Any(beat => spans.Any(span => VoiceSlots.Overlap(span, VoiceSlots.Span(beat))));
            if (targetHasNotes)
            {
                return $"Voice {voiceNumber} has notes at the same time in bar {bar.Index + 1}, so nothing was moved.";
            }
        }

        return "";
    }

    private EditResult Move(Score score, List<Beat> moving, HashSet<Note> leaving)
    {
        // Grouped once: looking through all moving beats for each bar is slow when the whole song is selected.
        var movingByBar = moving.ToLookup(beat => beat.Voice.Bar);
        var bars = movingByBar.Select(group => group.Key).ToList();
        int index = voiceNumber - 1;
        marks = NoteMarks.Take(bars);
        var ids = new IdSource(score);
        var ensured = VoiceSlots.Ensure(score, bars, index, ids, out string problem);
        if (ensured is null)
        {
            return EditResult.Refused(problem);
        }

        addedVoices = ensured;
        changedBars = bars;
        var faults = BarFaults.Of(bars);
        var lengths = new Dictionary<Voice, double>();
        var plan = new List<(Voice Voice, List<Beat> Beats)>();
        var leftRests = new HashSet<Beat>();
        // Read while the beats stand in their old places: a slur goes along only when the beat it leads to goes too.
        var movingSet = moving.ToHashSet();
        var slurGoesOn = moving.Where(beat => beat.IsLegatoOrigin && BarRules.BeatAfter(beat) is { } next && movingSet.Contains(next)).ToHashSet();
        // A chord of which only some notes leave stays in its voice; a new beat takes those notes to the target voice.
        var divided = moving.Where(beat => beat.Notes.Any(note => !leaving.Contains(note)))
            .ToDictionary(beat => beat, beat => BeatWithoutNotes(beat, ids));
        foreach (var bar in bars)
        {
            var sources = movingByBar[bar].ToList();
            var arriving = sources.Select(source => (Span: VoiceSlots.Span(source), Beat: divided.GetValueOrDefault(source, source))).ToList();
            var whole = sources.Where(source => !divided.ContainsKey(source)).ToList();
            var stays = sources.Select(beat => beat.Voice).Distinct().SelectMany(voice => voice.Beats).Where(beat => !whole.Contains(beat)).ToList();
            plan.Add((bar.Voices[index], TargetBeats(bar.Voices[index], arriving, sources, stays, ids, out int targetLength)));
            lengths[bar.Voices[index]] = targetLength;
            faults.Allow(bar.Voices[index], targetLength - BarRules.LengthOf(bar.MasterBar));
            foreach (var voice in sources.Select(source => source.Voice).Distinct())
            {
                // A voice that gives notes stays as long as it was.
                lengths[voice] = BarRules.WrittenLength(voice);
                plan.Add((voice, SourceBeats(voice, whole, ids, leftRests)));
            }
        }

        saved.AddRange(plan.Select(entry => (entry.Voice, VoiceSlots.Beats(entry.Voice))));
        automations = VoiceSlots.CaptureAutomations(bars);
        var oldStart = VoiceSlots.StartBeat(bars);
        heldChanges = HeldChanges.Take(bars);
        dividedBefore = BeatSnapshot.Take(divided.Keys);
        parted = PartedJoins.ByMoving(leaving);
        foreach (var (source, target) in divided)
        {
            MoveNotes(source, target, leaving);
        }

        stems = VoiceSlots.TakeOffStems([.. moving.Select(source => divided.GetValueOrDefault(source, source))]);
        slurMarks = [.. moving.Select(beat => (beat, beat.IsLegatoOrigin))];
        // A divided chord keeps its own mark for the notes that stay.
        moving.ForEach(source => divided.GetValueOrDefault(source, source).IsLegatoOrigin = slurGoesOn.Contains(source));
        plan.ForEach(entry => VoiceSlots.Place(entry.Voice, entry.Beats));
        // A rest left in the place of a moved note stays on the hairpin or octave line that runs on both sides of it.
        RhythmCommand.GiveRunningMarks(leftRests);

        VoiceSlots.HandOverStart(oldStart, bars);
        // A sound, volume or pan change keeps its time, in the voice that is heard.
        heldChanges.Place(isBehindLongNotes: false);
        AddVoiceCommand.Finish(bars);
        string wrong = BarRules.Check(bars, before: faults);
        if (wrong.Length == 0)
        {
            wrong = VoiceSlots.CheckLengths(lengths);
        }

        if (wrong.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(wrong);
        }

        // The first note of a mark can stand in a bar before the changed ones.
        var changed = bars.Concat(parted.Bars).Select(bar => (int)bar.Index).Distinct().Order().ToList();
        return EditResult.Done(changed) with { Message = LooseJoins.Sentence(parted.Count) };
    }

    /// <summary>A beat of the same rhythm and effects with no notes yet; the words, chord name, fermata and sound changes stay on the beat it comes from.</summary>
    private static Beat BeatWithoutNotes(Beat source, IdSource ids)
    {
        var copy = BeatSnapshot.Copy(source);
        foreach (var note in copy.Notes.ToList())
        {
            copy.RemoveNote(note);
        }

        copy.Automations.Clear();
        copy.Text = null;
        copy.ChordId = null;
        copy.Lyrics = null;
        copy.Fermata = null;
        copy.Id = ids.TakeBeatId();
        return copy;
    }

    private static void MoveNotes(Beat source, Beat target, HashSet<Note> leaving)
    {
        foreach (var note in source.Notes.Where(leaving.Contains).ToList())
        {
            source.RemoveNote(note);
            target.AddNote(note);
        }

        NoteCommand.NumberNotes(source);
        NoteCommand.NumberNotes(target);
    }

    /// <summary>
    /// The target voice with the arriving beats in their places; the rests they cover give way, the rest of those rests is made again.
    /// <paramref name="length"/> is the ticks it must then have: the bar's, or more when the music that stays or arrives reaches further.
    /// </summary>
    private static List<Beat> TargetBeats(Voice target, List<((int Start, int End) Span, Beat Beat)> arriving, List<Beat> sources, List<Beat> stays, IdSource ids, out int length)
    {
        var kept = target.Beats.Select(beat => (Span: VoiceSlots.Span(beat), Beat: beat))
            .Where(part => !arriving.Any(other => VoiceSlots.Overlap(other.Span, part.Span))).ToList();
        var result = VoiceOf(target, kept, arriving, sources, stays, ids, out length);
        if (Math.Abs(result.Sum(BarRules.WrittenLength) - length) < BarRules.TickTolerance)
        {
            return result;
        }

        // Rests that only fill the voice can stand where the rests beside a triplet cannot be written around them.
        var keptWithoutFill = kept.Where(part => !IsOnlyFill(part.Beat)).ToList();
        return VoiceOf(target, keptWithoutFill, arriving, sources, stays, ids, out length);
    }

    private static bool IsOnlyFill(Beat beat) =>
        beat.Notes.Count == 0 && string.IsNullOrEmpty(beat.Text) && string.IsNullOrEmpty(beat.ChordId) && beat.Lyrics is null
        && beat.Fermata is null && beat.Automations.Count == 0;

    /// <summary>The kept and the arriving beats in their order, with rests in the gaps between them and up to the end of the bar.</summary>
    private static List<Beat> VoiceOf(Voice target, List<((int Start, int End) Span, Beat Beat)> kept, List<((int Start, int End) Span, Beat Beat)> arriving,
        List<Beat> sources, List<Beat> stays, IdSource ids, out int length)
    {
        var parts = kept.Concat(arriving).OrderBy(part => part.Span.Start).ToList();
        // The beats that hold notes after the move (a chord that is divided has its notes on the source beat until then).
        var sounding = kept.Concat(sources.Select(source => (Span: VoiceSlots.Span(source), Beat: source))).OrderBy(part => part.Span.Start).ToList();
        DynamicValue LoudnessAt(int place) => RestLoudness.Between(target,
            sounding.Where(part => part.Span.Start < place).Select(part => part.Beat),
            sounding.Where(part => part.Span.Start >= place).Select(part => part.Beat));
        int barTicks = (int)BarRules.LengthOf(target.Bar.MasterBar);
        var result = new List<Beat>();
        int position = 0;
        // The loudness is looked up only where a rest is made: at a bar start it reads the bars before.
        void FillUpTo(int end)
        {
            if (end > position)
            {
                result.AddRange(Rests(target, position, end, stays, ids, LoudnessAt(position), result.Any(VoiceFlow.IsTuplet)));
            }
        }

        foreach (var part in parts)
        {
            FillUpTo(part.Span.Start);
            result.Add(part.Beat);
            position = part.Span.End;
        }

        length = Math.Max(position, barTicks);
        FillUpTo(barTicks);
        return result;
    }

    /// <summary>The source voice with a rest of the same length where each wholly moved beat was; the rests are added to <paramref name="leftRests"/>.</summary>
    private static List<Beat> SourceBeats(Voice source, List<Beat> moved, IdSource ids, HashSet<Beat> leftRests)
    {
        Beat RestFor(Beat beat)
        {
            var rest = new Beat
            {
                Voice = source,
                Duration = beat.Duration,
                Dots = beat.Dots,
                TupletNumerator = beat.TupletNumerator,
                TupletDenominator = beat.TupletDenominator,
                Id = ids.TakeBeatId(),
                Dynamics = beat.Dynamics,
                // The slur that went over the note goes on over the rest, as after Delete.
                IsLegatoOrigin = beat.IsLegatoOrigin,
            };
            leftRests.Add(rest);
            return rest;
        }

        // A grace note takes no time, so no rest stays in its place.
        var kept = source.Beats.Where(beat => beat.GraceType == GraceType.None || !moved.Contains(beat));
        return [.. kept.Select(beat => moved.Contains(beat) ? RestFor(beat) : beat)];
    }

    /// <summary>
    /// The rests that fill the time from <paramref name="start"/> to <paramref name="end"/>: written rests when they fit exactly, else (a gap beside a tuplet) rests
    /// that copy the lengths of the beats that stay in the source voice, so a triplet leaves a triplet rest.
    /// </summary>
    private static List<Beat> Rests(Voice voice, int start, int end, List<Beat> stays, IdSource ids, DynamicValue loudness, bool isAfterTuplet)
    {
        int ticks = end - start;
        var pieces = ticks <= 0 ? [] : BeatChunker.RestPieces(ticks);
        if (pieces.Sum(piece => piece.Ticks) == Math.Max(ticks, 0))
        {
            var grouped = RestGrouping.Fill(voice.Bar.MasterBar, start, ticks, (int)BarRules.LengthOf(voice.Bar.MasterBar), isAfterTuplet);
            return [.. grouped.Select(piece => VoiceSlots.NewRest(ids, voice, piece.Duration, piece.Dots, loudness))];
        }

        var rests = new List<Beat>();
        int position = start;
        while (position < end && stays.FirstOrDefault(beat => beat.GraceType == GraceType.None && Math.Abs(VoiceSlots.Span(beat).Start - position) <= 1 && VoiceSlots.Span(beat).End > position && VoiceSlots.Span(beat).End <= end + 1) is { } same)
        {
            var rest = VoiceSlots.NewRest(ids, voice, same.Duration, (int)same.Dots, loudness);
            rest.TupletNumerator = same.TupletNumerator;
            rest.TupletDenominator = same.TupletDenominator;
            rests.Add(rest);
            position = VoiceSlots.Span(same).End;
        }

        // What is left cannot be written exactly: the length check after the move refuses it.
        rests.AddRange(BeatChunker.RestPieces(Math.Max(end - position, 0)).Select(piece => VoiceSlots.NewRest(ids, voice, piece.Duration, piece.Dots, loudness)));
        return rests;
    }
}
