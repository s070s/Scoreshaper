using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Plays the selected music backwards in time: notes, lengths and rests are mirrored. Each voice of each staff is mirrored on its own,
/// from its first to its last selected beat (the beats between them are mirrored too). The bar lines and the length of the range stay,
/// so the mirrored beats are laid into the same bars: a beat that would cross a bar line is cut at it into tied pieces; a tuplet that
/// would cross one is refused. A tie is turned round with its notes (the note that was tied to the one before it is now the one before);
/// a tie to a note outside the range is refused. Effects that only work forward are dropped and counted in the message: slides, hammer-ons
/// and pull-offs, bends and whammy bar; a crescendo and a fade-in turn into a decrescendo and a fade-out. The notes themselves move, so
/// each keeps its per-note MIDI values (<see cref="NotePerformances"/>).
/// </summary>
public sealed class RetrogradeCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private const double TickTolerance = 1;
    private const string UnwritableCut = "A note would be cut at a bar line into a length that cannot be written, so nothing was changed.";

    /// <summary>The mirrored music of one voice: its bars, and its beats in their original order.</summary>
    private sealed record VoiceRange(List<Bar> Bars, int VoiceIndex, List<Beat> Beats);

    /// <summary>A beat of the new order: the original beat it comes from, its written length, and whether it continues a cut beat (tied to the piece before).</summary>
    private sealed record Piece(Beat Source, Duration Duration, int Dots, bool IsContinuation);

    private sealed class Dropped
    {
        public int Slides;
        public int HammerPulls;
        public int Bends;
    }

    private BeatSnapshot? snapshot;
    private List<(Voice Voice, int BeatCount)> voiceSizes = [];
    private List<Bar> bars = [];
    private HeldChanges? heldChanges;
    private HeldFermatas? heldFermatas;
    private KeptSwing? keptSwing;
    private readonly PerformanceChanges attackValues = new();
    private readonly FilledRestVoices restVoices = new();
    private readonly WrittenRepeats repeats = new();
    // The selected items with every beat of a bar that was written out.
    private List<SelectedItem> wholeItems = [];

    public string Description => "Retrograde";

    public EditResult Apply(Score score)
    {
        foreach (var voice in items.Select(item => item.Position).GroupBy(position => (position.Track, position.Staff, position.Voice)))
        {
            if (score.Tracks.ElementAtOrDefault(voice.Key.Track)?.Staves.ElementAtOrDefault(voice.Key.Staff) is { } staff)
            {
                int first = voice.Min(position => position.Bar);
                int last = voice.Max(position => position.Bar);
                repeats.Write(staff.Bars.Skip(first).Take(last - first + 1));
                restVoices.Fill(staff, voice.Key.Voice, first, last);
            }
        }

        wholeItems = repeats.WholeBars(score, items);
        var result = Turn(score);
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

    private EditResult Turn(Score score)
    {
        var ranges = new List<VoiceRange>();
        string problem = FindRanges(score, ranges);
        var plans = new List<List<List<Piece>>>();
        for (int index = 0; index < ranges.Count && problem.Length == 0; index++)
        {
            var perBar = new List<List<Piece>>();
            problem = CheckTies(ranges[index]);
            problem = problem.Length > 0 ? problem : Layout(ranges[index], perBar);
            plans.Add(perBar);
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var neighbours = ranges.SelectMany(range => new[] { BarRules.BeatBefore(range.Beats[0]), range.Beats[^1].NextBeat }).OfType<Beat>().ToList();
        var voices = ranges.SelectMany(range => range.Bars.Select(bar => bar.Voices[range.VoiceIndex])).Distinct().ToList();
        snapshot = BeatSnapshot.Take(voices.SelectMany(voice => voice.Beats).Concat(neighbours).Distinct());
        voiceSizes = voices.Select(voice => (voice, voice.Beats.Count)).ToList();
        bars = snapshot.Bars.Concat(voices.Select(voice => voice.Bar)).Distinct().ToList();

        var dropped = new Dropped();
        var continuations = new List<Beat>();
        double nextBeatId = RhythmCommand.NextBeatId(voices[0]);
        heldChanges = HeldChanges.Take(ranges.SelectMany(range => range.Bars));
        heldFermatas = HeldFermatas.Take(bars);
        keptSwing = KeptSwing.Take(bars);
        attackValues.Clear();
        for (int index = 0; index < ranges.Count; index++)
        {
            MoveAttacks(ranges[index], attackValues);
            Commit(ranges[index], plans[index], dropped, continuations, ref nextBeatId);
        }

        NoteCommand.RenumberCopiedNotes(continuations, new IdSource(score));
        heldChanges.Place(isBehindLongNotes: false);

        heldFermatas.Place();
        BarRules.Finish(bars);
        string barProblem = BarRules.Check(bars, before: snapshot.Faults);
        if (barProblem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(barProblem);
        }

        keptSwing.Settle(bars);
        NoteCommand.RefreshBars(bars);
        var result = EditResult.Done(bars.Select(bar => (int)bar.Index).ToList());
        string droppedSentence = DroppedSentence(dropped);
        return droppedSentence.Length == 0 ? result : result with { Message = droppedSentence };
    }

    public void Undo(Score score)
    {
        restVoices.Reopen();
        keptSwing?.Undo();
        keptSwing = null;
        attackValues.Undo();
        attackValues.Clear();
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

        var voices = wholeItems.Select(item => item.Position).Distinct().GroupBy(position => (position.Track, position.Staff, position.Voice));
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

        bool hasMirror = ranges.Any(range => range.Beats.Count > 1);
        return hasMirror ? "" : "Select at least two beats to play backwards.";
    }

    private static string CollectRange(Beat first, Beat last, int voiceIndex, List<VoiceRange> ranges)
    {
        var staffBars = first.Voice.Bar.Staff.Bars;
        var rangeBars = new List<Bar>();
        var beats = new List<Beat>();
        for (int barIndex = (int)first.Voice.Bar.Index; barIndex <= last.Voice.Bar.Index; barIndex++)
        {
            var voice = staffBars[barIndex].Voices.ElementAtOrDefault(voiceIndex);
            if (voice is null || voice.IsEmpty)
            {
                return $"Bar {barIndex + 1} has no notes or rests in voice {voiceIndex + 1}, so it cannot be played backwards.";
            }

            int from = barIndex == first.Voice.Bar.Index ? (int)first.Index : 0;
            int to = barIndex == last.Voice.Bar.Index ? (int)last.Index : voice.Beats.Count - 1;
            beats.AddRange(voice.Beats.Skip(from).Take(to - from + 1));
            rangeBars.Add(staffBars[barIndex]);
        }

        if (beats.Any(beat => beat.GraceType != GraceType.None))
        {
            return "A grace note cannot be played backwards here.";
        }

        if (GraceNotesBefore.BeatsBefore(beats[0]).Any())
        {
            return GraceNotesBefore.FirstNoteHasOne;
        }

        if (TearsTuplet(rangeBars, voiceIndex, beats))
        {
            return SkipRules.FixFor(SkipReason.Tuplet);
        }

        ranges.Add(new VoiceRange(rangeBars, voiceIndex, beats));
        return "";
    }

    /// <summary>True when a tuplet group has beats inside and outside the selection: turning these round would break it.</summary>
    private static bool TearsTuplet(List<Bar> rangeBars, int voiceIndex, List<Beat> beats)
    {
        var inside = beats.ToHashSet();
        return rangeBars
            .SelectMany(bar => TupletGroups.Of(bar.Voices[voiceIndex].Beats))
            .Any(group => group.Any(inside.Contains) && !group.All(inside.Contains));
    }

    /// <summary>A tie to a note outside the range cannot be turned round.</summary>
    private static string CheckTies(VoiceRange range)
    {
        var inside = range.Beats.ToHashSet();
        var tied = range.Beats.SelectMany(beat => beat.Notes).SelectMany(note => new[] { note.TieOrigin, note.TieDestination }).OfType<Note>();
        return tied.Any(partner => !inside.Contains(partner.Beat)) ? "A tied note reaches out of the selection, so nothing was changed." : "";
    }

    /// <summary>
    /// A turned tie is struck at its old last note, so what belongs to the attack changes places between its first and last note: the signs, the
    /// harmonic and the x, the exact MIDI values, and the loudness mark of the beats that hold nothing but these ties.
    /// </summary>
    private static void MoveAttacks(VoiceRange range, PerformanceChanges values)
    {
        var ties = new Dictionary<Note, Note>();
        foreach (var first in range.Beats.SelectMany(beat => beat.Notes).Where(note => !note.IsTieDestination && note.TieDestination is not null))
        {
            var last = first;
            while (last.TieDestination is { IsTieDestination: true } next)
            {
                last = next;
            }

            if (last != first)
            {
                ties[first] = last;
            }
        }

        foreach (var (first, last) in ties)
        {
            SwapAttack(first, last, values);
        }

        // Once for each pair of beats: a second swap would give a chord its old marks back.
        foreach (var (first, last) in ties.Select(tie => (tie.Key.Beat, tie.Value.Beat)).Distinct().ToList())
        {
            bool isOnlyTheseTies = first.Notes.All(note => ties.TryGetValue(note, out var end) && end.Beat == last)
                && last.Notes.All(note => ties.Any(tie => tie.Value == note && tie.Key.Beat == first));
            if (isOnlyTheseTies)
            {
                (first.Dynamics, last.Dynamics) = (last.Dynamics, first.Dynamics);
            }
        }
    }

    private static void SwapAttack(Note first, Note last, PerformanceChanges values)
    {
        (first.Accentuated, last.Accentuated) = (last.Accentuated, first.Accentuated);
        (first.IsStaccato, last.IsStaccato) = (last.IsStaccato, first.IsStaccato);
        (first.IsGhost, last.IsGhost) = (last.IsGhost, first.IsGhost);
        (first.IsDead, last.IsDead) = (last.IsDead, first.IsDead);
        (first.HarmonicType, last.HarmonicType) = (last.HarmonicType, first.HarmonicType);
        (first.HarmonicValue, last.HarmonicValue) = (last.HarmonicValue, first.HarmonicValue);
        var struck = NotePerformances.Get(first) ?? new NotePerformance();
        var held = NotePerformances.Get(last) ?? new NotePerformance();
        values.Write(first, held);
        values.Write(last, struck);
    }

    /// <summary>
    /// Lays the beats in the reverse order into the bars: every bar gets as much time as its selected beats had. Fills <paramref name="perBar"/>
    /// (one list of pieces per bar of the range); "" or the refusal sentence. Changes nothing.
    /// </summary>
    private static string Layout(VoiceRange range, List<List<Piece>> perBar)
    {
        // The beats of each bar, grouped once (a pass over all the beats for each bar is slow for a whole song).
        var beatsByBar = range.Beats.ToLookup(beat => beat.Voice.Bar, ReferenceEqualityComparer.Instance);
        // Exact lengths: alphaTab cuts each note of a group of nine to whole ticks, and the difference would count as a piece of a note.
        var capacities = range.Bars.Select(bar => beatsByBar[bar].Sum(TupletTime.ExactDuration)).ToList();
        perBar.AddRange(range.Bars.Select(_ => new List<Piece>()));
        int barIndex = 0;
        double left = capacities[0];
        foreach (var beat in Enumerable.Reverse(range.Beats))
        {
            var segments = new List<(int Bar, double Ticks)>();
            double ticks = TupletTime.ExactDuration(beat);
            while (ticks > TickTolerance)
            {
                while (left <= TickTolerance && barIndex < capacities.Count - 1)
                {
                    left = capacities[++barIndex];
                }

                double take = Math.Min(ticks, left);
                if (take <= 0)
                {
                    // The last bar is full (bar lines dropped ticks of notes in groups), so the rest of this note fits nowhere.
                    return UnwritableCut;
                }

                segments.Add((barIndex, take));
                ticks -= take;
                left -= take;
            }

            string problem = AddPieces(beat, segments, range.Bars, perBar);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    private static string AddPieces(Beat beat, List<(int Bar, double Ticks)> segments, List<Bar> bars, List<List<Piece>> perBar)
    {
        if (segments.Count <= 1 && !IsRestToSpell(beat, segments, bars))
        {
            perBar[segments.Count == 0 ? 0 : segments[0].Bar].Add(new Piece(beat, beat.Duration, (int)beat.Dots, false));
            return "";
        }

        if (beat.TupletNumerator > 1 || beat.TupletDenominator > 1)
        {
            return "A tuplet would land across a bar line, so nothing was changed.";
        }

        bool isFirst = true;
        foreach (var (barIndex, ticks) in segments)
        {
            int wanted = (int)Math.Round(ticks);
            var lengths = BeatChunker.RestPieces(wanted);
            if (lengths.Sum(length => length.Ticks) != wanted)
            {
                return UnwritableCut;
            }

            foreach (var length in lengths)
            {
                perBar[barIndex].Add(new Piece(beat, length.Duration, length.Dots, !isFirst));
                isFirst = false;
            }
        }

        return "";
    }

    /// <summary>A whole-bar rest is written as a whole rest whatever its bar; moved into a bar of another length it is spelled out like a cut note.</summary>
    private static bool IsRestToSpell(Beat beat, List<(int Bar, double Ticks)> segments, List<Bar> bars) =>
        segments.Count == 1 && beat.IsFullBarRest && !beat.IsEmpty
        && RhythmCommand.Ticks(beat.Duration, (int)beat.Dots) != (int)Math.Round(segments[0].Ticks)
        && Math.Abs(BarRules.LengthOf(bars[segments[0].Bar].MasterBar) - segments[0].Ticks) > TickTolerance;

    private void Commit(VoiceRange range, List<List<Piece>> perBar, Dropped dropped, List<Beat> continuations, ref double nextBeatId)
    {
        var firstVoice = range.Bars[0].Voices[range.VoiceIndex];
        var lastVoice = range.Bars[^1].Voices[range.VoiceIndex];
        var before = firstVoice.Beats.Take((int)range.Beats[0].Index).ToList();
        var after = lastVoice.Beats.Skip((int)range.Beats[^1].Index + 1).ToList();
        var beforeRange = BarRules.BeatBefore(range.Beats[0]);
        var afterRange = range.Beats[^1].NextBeat;
        var inside = range.Beats.ToHashSet();

        // A note is tied to the note after it in the old order; in the new order that note comes first, so it is the one that is tied to the other.
        var endsTie = range.Beats.SelectMany(beat => beat.Notes).ToDictionary(note => note, note => note.TieDestination is not null);
        var ids = new Queue<double>(range.Beats.Select(beat => beat.Id));
        var slurred = range.Beats.Where(beat => beat.IsLegatoOrigin).ToHashSet();
        DropOutsideLinks(beforeRange, afterRange, inside, dropped);
        foreach (var beat in range.Beats)
        {
            DropForwardEffects(beat, dropped, attackValues);
        }

        var cut = new List<(Beat? Source, Beat Piece)>();
        for (int index = 0; index < range.Bars.Count; index++)
        {
            var voice = range.Bars[index].Voices[range.VoiceIndex];
            var placed = perBar[index].Select(piece => MakeBeat(piece, endsTie, continuations)).ToList();
            cut.AddRange(perBar[index].Zip(placed, (piece, beat) => ((Beat?)piece.Source, beat)));
            var all = (index == 0 ? before : []).Concat(placed).Concat(index == range.Bars.Count - 1 ? after : []).ToList();
            voice.Beats.Clear();
            foreach (var beat in all)
            {
                voice.Beats.Add(beat);
                beat.Voice = voice;
            }

            foreach (var beat in placed)
            {
                beat.Id = ids.Count > 0 ? ids.Dequeue() : nextBeatId++;
            }

            RhythmCommand.Renumber(voice, 0);
        }

        CutPieces.ShareBySource(cut);
        // One beat alone stays where it is, and so does its slur.
        if (range.Beats.Count > 1)
        {
            TurnSlurs(range.Beats, cut, slurred, beforeRange);
        }
    }

    /// <summary>
    /// A beat has the slur mark when the beat that now follows it had it before; the pieces of one cut beat inside a slur are joined by it. No slur leads
    /// into or out of the turned music. <paramref name="slurred"/> are the beats that had the mark.
    /// </summary>
    private static void TurnSlurs(List<Beat> oldOrder, List<(Beat? Source, Beat Piece)> pieces, HashSet<Beat> slurred, Beat? beforeRange)
    {
        var inSlur = slurred.Concat(oldOrder.Zip(oldOrder.Skip(1)).Where(pair => slurred.Contains(pair.First)).Select(pair => pair.Second)).ToHashSet();
        for (int index = 0; index < pieces.Count; index++)
        {
            var (source, piece) = pieces[index];
            var next = index + 1 < pieces.Count ? pieces[index + 1].Source : null;
            piece.IsLegatoOrigin = next is not null && (next == source ? inSlur.Contains(next) : slurred.Contains(next));
        }

        if (beforeRange is not null)
        {
            beforeRange.IsLegatoOrigin = false;
        }
    }

    /// <summary>The beat of a piece: the original beat for the first piece of it, a copy for the rest; its tie flags are those of the new order.</summary>
    private static Beat MakeBeat(Piece piece, Dictionary<Note, bool> endsTie, List<Beat> continuations)
    {
        var beat = piece.IsContinuation ? BeatSnapshot.Copy(piece.Source) : piece.Source;
        if (piece.IsContinuation)
        {
            beat.Automations.Clear(); // the change stays with the first piece
        }

        NoteHeads.SetLength(beat, piece.Duration, piece.Dots);
        if (piece.IsContinuation)
        {
            continuations.Add(beat);
        }

        for (int index = 0; index < beat.Notes.Count; index++)
        {
            var note = beat.Notes[index];
            note.IsTieDestination = piece.IsContinuation || endsTie[piece.Source.Notes[index]];
            if (piece.IsContinuation)
            {
                // The later pieces of a cut note are not struck.
                note.Accentuated = AccentuationType.None;
                note.IsStaccato = false;
            }

            note.TieOrigin = null;
            note.TieDestination = null;
        }

        return beat;
    }

    /// <summary>Slides, hammer-ons, pull-offs, bends and the whammy bar of a beat go (counted); a crescendo and a fade-in turn round.</summary>
    private static void DropForwardEffects(Beat beat, Dropped dropped, PerformanceChanges values)
    {
        foreach (var note in beat.Notes)
        {
            // A bend drawn in the piano roll or made with Bend and vibrato is an exact wheel curve; a curve that only swings stays.
            var curve = RollCurves.Of(note);
            bool hasDrawnBend = curve is { Source: RollCurveSource.Wheel } && curve.Kind != RollCurveKind.Vibrato;
            if (hasDrawnBend)
            {
                values.Write(note, NotePerformances.Get(note)! with { PitchWheel = null });
            }

            dropped.Slides += note.SlideInType != SlideInType.None || note.SlideOutType != SlideOutType.None ? 1 : 0;
            dropped.HammerPulls += note.IsHammerPullOrigin ? 1 : 0;
            dropped.Bends += hasDrawnBend || note.BendType != BendType.None || note.BendPoints is { Count: > 0 } ? 1 : 0;
            ClearLinks(note);
            note.SlideInType = SlideInType.None;
            note.SlideOutType = SlideOutType.None;
            note.IsHammerPullOrigin = false;
            note.BendType = BendType.None;
            note.BendStyle = BendStyle.Default;
            note.BendPoints?.Clear();
            note.MaxBendPoint = null;
        }

        if (beat.WhammyBarType != WhammyType.None || beat.WhammyBarPoints is { Count: > 0 })
        {
            dropped.Bends++;
            WhammyCommand.Clear(beat);
        }

        beat.Crescendo = beat.Crescendo switch
        {
            CrescendoType.Crescendo => CrescendoType.Decrescendo,
            CrescendoType.Decrescendo => CrescendoType.Crescendo,
            _ => beat.Crescendo,
        };
        beat.Fade = beat.Fade switch
        {
            FadeType.FadeIn => FadeType.FadeOut,
            FadeType.FadeOut => FadeType.FadeIn,
            _ => beat.Fade,
        };
    }

    /// <summary>The beat before the range may slide or hammer into its first note: that link goes (counted); the note after it forgets what led to it.</summary>
    private static void DropOutsideLinks(Beat? beforeRange, Beat? afterRange, HashSet<Beat> inside, Dropped dropped)
    {
        foreach (var note in beforeRange?.Notes ?? [])
        {
            bool slidesIn = note.SlideTarget is { } target && inside.Contains(target.Beat);
            bool hammersIn = note.HammerPullDestination is { } destination && inside.Contains(destination.Beat);
            dropped.Slides += slidesIn ? 1 : 0;
            dropped.HammerPulls += hammersIn ? 1 : 0;
            note.SlideOutType = slidesIn ? SlideOutType.None : note.SlideOutType;
            note.IsHammerPullOrigin = hammersIn ? false : note.IsHammerPullOrigin;
            ClearLinks(note);
        }

        foreach (var note in afterRange?.Notes ?? [])
        {
            ClearLinks(note);
        }
    }

    internal static void ClearLinks(Note note)
    {
        note.SlideTarget = null;
        note.SlideOrigin = null;
        note.HammerPullOrigin = null;
        note.HammerPullDestination = null;
        note.BendOrigin = null;
    }

    /// <summary>"Dropped 2 slides, 1 bend: they only work forward." (empty when nothing was dropped).</summary>
    private static string DroppedSentence(Dropped dropped)
    {
        var parts = new List<string>();
        AddCount(parts, dropped.Slides, "slide", "slides");
        AddCount(parts, dropped.HammerPulls, "hammer-on or pull-off", "hammer-ons and pull-offs");
        AddCount(parts, dropped.Bends, "bend", "bends");
        return parts.Count == 0 ? "" : $"Dropped {string.Join(", ", parts)}: they only work forward.";
    }

    private static void AddCount(List<string> parts, int count, string singular, string plural)
    {
        if (count > 0)
        {
            parts.Add($"{count} {(count == 1 ? singular : plural)}");
        }
    }
}

/// <summary>
/// Retrograde inversion in one step: the selected notes are mirrored around an axis (<see cref="InvertIntervalsCommand"/>, a beat with no
/// playable place is skipped and named), then the range is played backwards (<see cref="RetrogradeCommand"/>). When the inversion changes
/// no pitch it is left out without a word; when no note can be mirrored the range is only played backwards and the message says so and why.
/// A refused retrograde undoes the inversion.
/// </summary>
public sealed class RetrogradeInversionCommand(IReadOnlyList<SelectedItem> items, int axis, NoteScales? scales, OutsideDirection outside) : IEditCommand
{
    private readonly RetrogradeCommand retrograde = new(items);
    private readonly WrittenRepeats repeats = new();
    private InvertIntervalsCommand? invert;
    private bool hasInverted;

    public string Description => "Retrograde inversion";

    public EditResult Apply(Score score)
    {
        // Written out before the inversion, so the notes of a bar with a percent sign are turned over too.
        repeats.Write(items.Select(item => Selection.Find(score, item.Position)).OfType<Beat>().Select(beat => beat.Voice.Bar));
        invert = new InvertIntervalsCommand(repeats.WholeBars(score, items), axis, scales, outside);
        var inverted = invert.Apply(score);
        hasInverted = inverted.Success;
        var played = retrograde.Apply(score);
        if (!played.Success)
        {
            // A refused retrograde changed nothing; only the inversion is put back.
            if (hasInverted)
            {
                invert.Undo(score);
            }

            repeats.Undo();
            return played;
        }

        // A mirror that changes no pitch stays silent; one that could move no note says so.
        string mirrored = inverted.Success ? inverted.Message : "";
        if (!inverted.Success && invert.LeftBeatsOut)
        {
            mirrored = $"No note could be mirrored, so the notes were only played backwards. {inverted.Message}";
        }

        string message = string.Join(" ", new[] { mirrored, played.Message }.Where(text => text.Length > 0));
        return repeats.AddTo(played with { Message = message, ChangedBars = played.ChangedBars.Union(inverted.ChangedBars).Order().ToList() });
    }

    public void Undo(Score score)
    {
        retrograde.Undo(score);
        if (hasInverted)
        {
            invert!.Undo(score);
        }

        repeats.Undo();
    }
}
