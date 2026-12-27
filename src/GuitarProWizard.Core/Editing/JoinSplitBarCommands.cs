using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What Join bars and Split bar share: the voices they rebuild, the marks of a bar (tempo, pedal, fermata) that keep their time when the bar gets another length,
/// and the undo steps they record while they work (each change notes how to take itself back; Undo runs them in reverse).
/// </summary>
internal sealed class BarRebuild
{
    private readonly List<Action> undoSteps = [];

    public void Undo()
    {
        for (int index = undoSteps.Count - 1; index >= 0; index--)
        {
            undoSteps[index]();
        }

        undoSteps.Clear();
    }

    public void Remember(Action revert) => undoSteps.Add(revert);

    private const double SameLengthTicks = 1;

    /// <summary>
    /// A voice that holds nothing: alphaTab's placeholder beat of a voice that is not used, and any voice 2 to 4 with only empty beats. Empty space is not this: a first voice
    /// that is one gap from the bar's start to its end (a bar whose only rest was deleted) has beats that add up to the bar.
    /// </summary>
    public static bool IsUnused(Voice voice) =>
        voice.IsEmpty && voice.Beats.All(beat => beat.IsEmpty)
        && (voice.Index > 0 || Math.Abs(voice.Beats.Sum(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots)) - voice.Bar.MasterBar.CalculateDuration()) >= SameLengthTicks);

    /// <summary>
    /// The empty space that takes the place of the stand-in of an unused voice (<see cref="IsUnused"/>), as long as the bar. Its first beat keeps what the
    /// stand-in carried (a sound change, a text). The voice itself is not changed.
    /// </summary>
    public static List<Beat> SpaceForUnused(Voice voice, IdSource ids)
    {
        var space = EmptySpace(UnusedTicks(voice), ids, RestLoudness.At(voice, 0));
        CarrySounds(voice.Beats[0], space[0]);
        space[0].Text = voice.Beats[0].Text;
        return space;
    }

    /// <summary>How long the bar of an unused voice is; a pickup in which nothing has a length is as long as the stand-in.</summary>
    public static int UnusedTicks(Voice voice)
    {
        int barTicks = (int)BarRules.LengthOf(voice.Bar.MasterBar);
        return barTicks > 0 ? barTicks : voice.Beats.Sum(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots));
    }

    /// <summary>The sound changes of a beat go to the beat that takes its place (the old beat keeps its own list for the undo).</summary>
    public static void CarrySounds(Beat from, Beat to)
    {
        foreach (var automation in from.Automations)
        {
            to.Automations.Add(automation);
        }
    }

    /// <summary>The voice holds exactly these beats from now on (they may come from another voice); undo gives every beat back to the voice it came from.</summary>
    public void SetBeats(Voice voice, IReadOnlyList<Beat> beats)
    {
        KeepForUndo(voice);
        Fill(voice, beats);
    }

    /// <summary>Notes how to give the voice the beats it has now (a voice whose beats go elsewhere keeps its own list for the undo).</summary>
    public void KeepForUndo(Voice voice)
    {
        var before = voice.Beats.ToList();
        Remember(() => Fill(voice, before));
    }

    /// <summary>The voice's beats are these (the voice's empty flag is worked out again when the bar is finished).</summary>
    private static void Fill(Voice voice, IReadOnlyList<Beat> beats)
    {
        voice.Beats.Clear();
        foreach (var beat in beats)
        {
            voice.AddBeat(beat);
        }
    }

    /// <summary>The position inside a bar after the bar changed: a mark at <paramref name="ratio"/> of a bar of <paramref name="oldTicks"/>, moved <paramref name="shiftTicks"/> later, in a bar of <paramref name="newTicks"/>.</summary>
    public static double Moved(double ratio, double oldTicks, double shiftTicks, double newTicks) => (shiftTicks + (ratio * oldTicks)) / newTicks;

    public void SetRatio(Automation tempo, double ratio)
    {
        double before = tempo.RatioPosition;
        tempo.RatioPosition = ratio;
        Remember(() => tempo.RatioPosition = before);
    }

    public void AddTempo(MasterBar masterBar, Automation tempo)
    {
        masterBar.TempoAutomations.Add(tempo);
        Remember(() => masterBar.TempoAutomations.Remove(tempo));
    }

    public void RemoveTempo(MasterBar masterBar, Automation tempo)
    {
        int place = masterBar.TempoAutomations.IndexOf(tempo);
        masterBar.TempoAutomations.RemoveAt(place);
        Remember(() => masterBar.TempoAutomations.Insert(place, tempo));
    }

    /// <summary>The marks that tie a recording to the bar. <see cref="SyncPointRule"/> keeps the full list, so that is the one changed.</summary>
    public void SetSyncPoints(MasterBar masterBar, IReadOnlyList<Automation> marks)
    {
        var before = SyncPointRule.FullListOf(masterBar).ToList();
        SyncPointRule.SetFullList(masterBar, marks);
        Remember(() => SyncPointRule.SetFullList(masterBar, before));
    }

    public void SetPedalRatio(SustainPedalMarker pedal, double ratio)
    {
        // alphaTab makes a Hold of a press in a bar that begins with the pedal down, so Undo gives the kind back too.
        var (before, type) = (pedal.RatioPosition, pedal.PedalType);
        pedal.RatioPosition = ratio;
        Remember(() => (pedal.RatioPosition, pedal.PedalType) = (before, type));
    }

    public void MovePedal(SustainPedalMarker pedal, Bar from, Bar to)
    {
        // alphaTab needs the marks of a bar in time order, so Undo puts the mark back at its old place.
        int place = from.SustainPedals.IndexOf(pedal);
        from.SustainPedals.RemoveAt(place);
        to.SustainPedals.Add(pedal);
        pedal.Bar = to;
        Remember(() =>
        {
            to.SustainPedals.Remove(pedal);
            from.SustainPedals.Insert(place, pedal);
            pedal.Bar = from;
        });
    }

    public void MoveFermata(MasterBar from, double offset, MasterBar to, double newOffset)
    {
        var fermata = from.Fermata!.Get(offset)!;
        from.Fermata.Delete(offset);
        to.AddFermata(newOffset, fermata);
        Remember(() =>
        {
            to.Fermata!.Delete(newOffset);
            from.AddFermata(offset, fermata);
        });
    }

    /// <summary>The rests of empty space (beats that are not played or drawn) that fill <paramref name="ticks"/> in the voice.</summary>
    public static List<Beat> EmptySpace(int ticks, IdSource ids, DynamicValue loudness) =>
        [.. BeatChunker.RestPieces(ticks).Select(piece => new Beat { Duration = piece.Duration, Dots = piece.Dots, IsEmpty = true, Id = ids.TakeBeatId(), Dynamics = loudness })];
}

/// <summary>
/// Join bars: the bars from <paramref name="firstBar"/> to <paramref name="lastBar"/> (0-based, ends included) become one bar in every track, with the time signature
/// of all of them added up (four 4/4 bars become one 16/4 bar). The music of each voice of each staff follows in order, ties and all; empty space stays empty
/// space and a bar a voice does not use becomes empty space of its length when the voice has music in another of the bars. Refused: a time signature, key or clef that
/// differs in a later bar, a repeat that starts or ends between the bars, other endings, a section marker or sign in a later bar, a jump before the last one, a pickup bar, voices that differ in number, or a result
/// of more than <see cref="MostBeats"/> beats. Tempo changes, fermatas and pedals keep their time. One undo step: the bars go back as they were.
/// </summary>
public sealed class JoinBarsCommand(int firstBar, int lastBar) : IEditCommand, ICarriesMarks
{
    /// <summary>The most beats (the top number of the time signature) the joined bar may have.</summary>
    public const int MostBeats = 16;

    private readonly BarRebuild rebuild = new();
    private List<BarColumn> removed = [];
    private List<SimileWriter.WrittenOutBar> writtenOut = [];
    private readonly List<FullBarRest> rewritten = [];
    private readonly List<string> saidOfMarks = [];

    public string Description => "Join bars";

    public EditResult Apply(Score score)
    {
        removed = [];
        if (firstBar < 0 || lastBar >= score.MasterBars.Count || lastBar <= firstBar)
        {
            return EditResult.Refused("Select music in two or more bars to join them.");
        }

        // Written out before the checks, which then see the music the marked bars stand for.
        writtenOut = SimileWriter.WriteOutForNewOrder(BarLayout.StavesOf(score), OrderAfterJoin(score), bar => bar.Index >= firstBar && bar.Index <= lastBar);
        WriteWholeRests(score);
        string problem = Check(score);
        if (problem.Length > 0)
        {
            TakeBackWholeRests();
            SimileWriter.PutBack(writtenOut);
            return EditResult.Refused(problem);
        }

        saidOfMarks.Clear();
        SayUnnamedMarksLeftOut(score);
        var masterBars = score.MasterBars;
        var joined = masterBars[firstBar];
        var lengths = Enumerable.Range(firstBar, lastBar - firstBar + 1).Select(index => masterBars[index].CalculateDuration()).ToList();
        double total = lengths.Sum();
        int beats = Enumerable.Range(firstBar, lengths.Count).Sum(index => (int)masterBars[index].TimeSignatureNumerator);
        var ids = new IdSource(score);
        var faults = BarFaults.Of(BarLayout.Neighbourhood(score, firstBar, lastBar - firstBar + 1));
        foreach (var staff in BarLayout.StavesOf(score))
        {
            // Only the last of the joined bars may be too long, and the joined bar stays as much too long as that one was.
            faults.TakeOver(staff.Bars[lastBar], staff.Bars[firstBar]);
            JoinStaff(staff, lengths, total, ids);
        }

        JoinMasterBars(score, lengths, total);
        removed = Enumerable.Range(0, lastBar - firstBar).Select(_ => BarLayout.Take(score, firstBar + 1)).ToList();
        joined.TimeSignatureNumerator = beats;
        joined.TimeSignatureCommon = false;
        rebuild.Remember(BeamGroups.Give(score, [joined]));
        BarLayout.Settle(score, firstBar, 0);
        var bars = BarLayout.Neighbourhood(score, firstBar, 1);
        string lengthProblem = BarRules.Check(bars, before: faults);
        if (lengthProblem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(lengthProblem);
        }

        NoteCommand.RefreshBars(bars);
        var result = EditResult.Done([firstBar]);
        return saidOfMarks.Count == 0 ? result : result with { Message = string.Join(" ", saidOfMarks) };
    }

    public void Undo(Score score)
    {
        for (int step = 0; step < removed.Count; step++)
        {
            BarLayout.Put(score, firstBar + 1 + step, removed[step]);
        }

        rebuild.Undo();
        BarLayout.Relink(score);
        TakeBackWholeRests();
        SimileWriter.PutBack(writtenOut);
        BarLayout.Settle(score, firstBar, removed.Count);
        removed = [];
    }

    /// <summary>
    /// A whole-bar rest fills a bar of any length, but beside other notes it counts as a whole note: before the bars are measured, each gets the rests
    /// of its own bar.
    /// </summary>
    private void WriteWholeRests(Score score)
    {
        rewritten.Clear();
        var rests = BarLayout.StavesOf(score).SelectMany(staff => staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1))
            .SelectMany(bar => bar.Voices).Where(voice => voice.Beats.Count == 1).Select(voice => voice.Beats[0]).ToList();
        var ids = new IdSource(score);
        rewritten.AddRange(rests.Select(rest => FullBarRest.Write(rest, ids)).OfType<FullBarRest>());
    }

    private void TakeBackWholeRests()
    {
        rewritten.ForEach(rest => rest.Undo());
        rewritten.Clear();
    }

    /// <summary>The bars of the song as they stand after the join; null is the joined bar.</summary>
    private List<int?> OrderAfterJoin(Score score)
    {
        var order = Enumerable.Range(0, score.MasterBars.Count).Select(index => (int?)index).ToList();
        order.RemoveRange(firstBar, lastBar - firstBar + 1);
        order.Insert(firstBar, null);
        return order;
    }

    /// <summary>"" when the bars can join, else the sentence that says why not.</summary>
    private string Check(Score score)
    {
        var masterBars = score.MasterBars;
        var first = masterBars[firstBar];
        int beats = 0;
        for (int index = firstBar; index <= lastBar; index++)
        {
            string problem = CheckBar(score, first, index);
            if (problem.Length > 0)
            {
                return problem;
            }

            beats += (int)masterBars[index].TimeSignatureNumerator;
        }

        if (beats > MostBeats)
        {
            return TooLongSentence(beats);
        }

        // Last, as a person can take these off: it is only worth doing when nothing else stands in the way.
        string marked = CheckMarks(score);
        return marked.Length > 0 ? marked : CheckLengths(score);
    }

    /// <summary>A section without a name does not stop the join, but it goes with its bar, so the result says so.</summary>
    private void SayUnnamedMarksLeftOut(Score score)
    {
        var inner = score.MasterBars.Skip(firstBar + 1).Take(lastBar - firstBar);
        if (inner.Any(masterBar => masterBar.Section is not null && !SectionMarker.Of(masterBar).HasSection))
        {
            saidOfMarks.Add("A section mark without a name was left out.");
        }
    }

    /// <summary>"" or the one sentence that names every bar whose section marker or jump the join would lose or move.</summary>
    private string CheckMarks(Score score)
    {
        var numbers = Enumerable.Range(firstBar, lastBar - firstBar + 1).Where(index => HasLostMark(score.MasterBars[index], index))
            .Select(index => (index + 1).ToString(CultureInfo.InvariantCulture)).ToList();
        if (numbers.Count == 0)
        {
            return "";
        }

        if (numbers.Count == 1)
        {
            return $"Bar {numbers[0]} has a section marker or a jump, which a join would lose: take it off first.";
        }

        string all = $"{string.Join(", ", numbers[..^1])} and {numbers[^1]}";
        return $"Bars {all} have a section marker or a jump, which a join would lose: take them off first.";
    }

    /// <summary>
    /// The joined bar keeps the marker and the signs Segno and Coda of the first bar, and gets the jump or Fine that ends the last one; every other
    /// marker or jump would be lost or moved.
    /// </summary>
    private bool HasLostMark(MasterBar masterBar, int index)
    {
        var directions = masterBar.Directions ?? Enumerable.Empty<Direction>();
        bool losesStartMark = index > firstBar && (!SectionMarker.Of(masterBar).IsEmpty || directions.Any(direction => !IsAtBarEnd(direction)));
        bool losesEndMark = index < lastBar && directions.Any(IsAtBarEnd);
        return losesStartMark || losesEndMark;
    }

    private string TooLongSentence(int beats)
    {
        // Two bars are the fewest that can be joined, so the advice is only for more.
        string advice = lastBar - firstBar + 1 > 2 ? " Select fewer bars." : "";
        return $"The joined bar would have {beats} beats. Join bars makes bars of at most {MostBeats} beats.{advice}";
    }

    /// <summary>"" when the music of every bar can keep its place: no part is too long, and what is missing before the last part can be written.</summary>
    private string CheckLengths(Score score)
    {
        foreach (var staff in BarLayout.StavesOf(score))
        {
            foreach (var bar in staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1))
            {
                foreach (var voice in bar.Voices.Where(voice => !BarRebuild.IsUnused(voice)))
                {
                    double missing = MissingTicks(voice);
                    string where = $"Bar {bar.Index + 1} of {staff.Track.Name}";
                    // The last part may stay too long: no music comes after it that would move.
                    if (bar.Index < lastBar && missing < -BarRules.TickTolerance)
                    {
                        return $"{where} is longer than its time signature: shorten it first.";
                    }

                    if (bar.Index < lastBar && missing > BarRules.TickTolerance && !CanBeWritten(missing))
                    {
                        return $"{where} is shorter than its time signature by a length that no rest can fill: change it first.";
                    }
                }
            }
        }

        return "";
    }

    private static double MissingTicks(Voice voice) => voice.Bar.MasterBar.CalculateDuration() - voice.Beats.Sum(BarRules.WrittenLength);

    private static bool CanBeWritten(double ticks)
    {
        int whole = (int)Math.Round(ticks);
        return Math.Abs(ticks - whole) < BarRules.TickTolerance && SplitBarCommand.IsExactInRests(whole);
    }

    private string CheckBar(Score score, MasterBar first, int index)
    {
        var masterBar = score.MasterBars[index];
        bool isInner = index > firstBar;
        int number = index + 1;
        if (masterBar.IsAnacrusis)
        {
            return $"Bar {number} is a pickup bar, which cannot join with other bars.";
        }

        if (masterBar.TimeSignatureNumerator != first.TimeSignatureNumerator || masterBar.TimeSignatureDenominator != first.TimeSignatureDenominator)
        {
            return $"Bar {number} has another time signature than bar {firstBar + 1}: only bars with the same time signature join.";
        }

        if (isInner && (masterBar.IsRepeatStart || score.MasterBars[index - 1].RepeatCount > 0))
        {
            return $"A repeat starts or ends between bars {index} and {number}: only bars inside one repeat join.";
        }

        if (EndingsOf(score, index) != EndingsOf(score, firstBar))
        {
            return $"Bar {number} is in other endings than bar {firstBar + 1}: only bars with the same endings join.";
        }

        if (masterBar.TripletFeel != first.TripletFeel || masterBar.IsFreeTime != first.IsFreeTime)
        {
            return $"Bar {number} has another swing feel or free time than bar {firstBar + 1}: only bars with the same join.";
        }

        if (masterBar.KeySignature != first.KeySignature || masterBar.KeySignatureType != first.KeySignatureType)
        {
            return $"Bar {number} has another key than bar {firstBar + 1}: only bars with the same key join.";
        }

        var differing = BarLayout.StavesOf(score).FirstOrDefault(staff => !SameSignature(staff, firstBar, index) || staff.Bars[index].Voices.Count != staff.Bars[firstBar].Voices.Count);
        return differing is null ? "" : $"Bar {number} has another key, clef or number of voices than bar {firstBar + 1} in {differing.Track.Name}: only bars that match join.";
    }

    /// <summary>
    /// The endings the bar is played in: its own mark, else that of the last marked bar before it in the same repeat (a file marks the first bar of
    /// an ending only); 0 outside endings.
    /// </summary>
    private static double EndingsOf(Score score, int index)
    {
        for (int bar = index; bar >= 0; bar--)
        {
            var masterBar = score.MasterBars[bar];
            if (masterBar.AlternateEndings != 0)
            {
                return masterBar.AlternateEndings;
            }

            bool isFirstOfRepeat = masterBar.IsRepeatStart || (bar > 0 && score.MasterBars[bar - 1].RepeatCount > 0);
            if (isFirstOfRepeat)
            {
                break;
            }
        }

        return 0;
    }

    /// <summary>Jumps and Fine happen at the end of a bar (the signs Segno and Coda mark where a bar starts).</summary>
    internal static bool IsAtBarEnd(Direction direction) => direction.ToString().StartsWith("Jump", StringComparison.Ordinal) || direction == Direction.TargetFine;

    private static bool SameSignature(Staff staff, int first, int index)
    {
        var one = staff.Bars[first];
        var other = staff.Bars[index];
        return one.KeySignature == other.KeySignature && one.KeySignatureType == other.KeySignatureType && one.Clef == other.Clef && one.ClefOttava == other.ClefOttava;
    }

    /// <summary>The music of every voice goes into the first bar; later bars of the staff give their pedals too.</summary>
    private void JoinStaff(Staff staff, List<double> lengths, double total, IdSource ids)
    {
        var bars = Enumerable.Range(firstBar, lengths.Count).Select(index => staff.Bars[index]).ToList();
        for (int voiceIndex = 0; voiceIndex < bars[0].Voices.Count; voiceIndex++)
        {
            var parts = bars.Select(bar => bar.Voices[voiceIndex]).ToList();
            // A bar the voice does not use can still carry a change of sound, volume or pan, a text or a chord name.
            var marks = HeldRunMarks.TakeStandIns(parts, lengths);
            if (parts.All(BarRebuild.IsUnused))
            {
                PlaceMarks(marks, parts[0]);
                continue;
            }

            var beats = new List<Beat>();
            for (int part = 0; part < parts.Count; part++)
            {
                bool isUnused = BarRebuild.IsUnused(parts[part]);
                double missing = isUnused ? lengths[part] : MissingTicks(parts[part]);
                if (!isUnused)
                {
                    beats.AddRange(parts[part].Beats);
                }

                // A short part gets empty space, so the music after it keeps its place; the last one may stay short.
                if (isUnused || (part < parts.Count - 1 && missing > BarRules.TickTolerance))
                {
                    var loudness = RestLoudness.Between(parts[0], beats, parts.Skip(part + 1).SelectMany(later => later.Beats));
                    beats.AddRange(BarRebuild.EmptySpace((int)Math.Round(missing), ids, loudness));
                }

                if (part > 0)
                {
                    rebuild.KeepForUndo(parts[part]);
                }
            }

            rebuild.SetBeats(parts[0], beats);
            PlaceMarks(marks, parts[0]);
        }

        double shift = 0;
        for (int part = 0; part < bars.Count; part++)
        {
            foreach (var pedal in bars[part].SustainPedals.ToList())
            {
                rebuild.SetPedalRatio(pedal, BarRebuild.Moved(pedal.RatioPosition, lengths[part], shift, total));
                if (part > 0)
                {
                    rebuild.MovePedal(pedal, bars[part], bars[0]);
                }
            }

            shift += lengths[part];
        }

        var last = bars[^1];
        var firstBarOfStaff = bars[0];
        var lineBefore = firstBarOfStaff.BarLineRight;
        firstBarOfStaff.BarLineRight = last.BarLineRight;
        rebuild.Remember(() => firstBarOfStaff.BarLineRight = lineBefore);
    }

    private void PlaceMarks(HeldRunMarks marks, Voice joined)
    {
        saidOfMarks.AddRange(marks.PlaceIn(joined));
        rebuild.Remember(marks.Undo);
    }

    /// <summary>The tempo changes and fermatas of the later bars move into the joined bar, every mark at its time; the repeat end of the last bar goes with it.</summary>
    private void JoinMasterBars(Score score, List<double> lengths, double total)
    {
        var joined = score.MasterBars[firstBar];
        var syncPoints = new List<Automation>();
        double shift = 0;
        for (int part = 0; part < lengths.Count; part++)
        {
            var masterBar = score.MasterBars[firstBar + part];
            foreach (var tempo in masterBar.TempoAutomations.ToList())
            {
                rebuild.SetRatio(tempo, BarRebuild.Moved(tempo.RatioPosition, lengths[part], shift, total));
                if (part > 0)
                {
                    rebuild.RemoveTempo(masterBar, tempo);
                    rebuild.AddTempo(joined, tempo);
                }
            }

            foreach (var mark in SyncPointRule.FullListOf(masterBar))
            {
                rebuild.SetRatio(mark, BarRebuild.Moved(mark.RatioPosition, lengths[part], shift, total));
                syncPoints.Add(mark);
            }

            foreach (double offset in masterBar.Fermata?.Keys().ToList() ?? [])
            {
                if (part > 0)
                {
                    rebuild.MoveFermata(masterBar, offset, joined, offset + shift);
                }
            }

            shift += lengths[part];
        }

        if (syncPoints.Count > 0)
        {
            rebuild.SetSyncPoints(joined, syncPoints);
        }

        var last = score.MasterBars[lastBar];
        // A jump or Fine happens at the end of a bar, so the joined bar gets those of the last one.
        var atEnd = last.Directions?.Where(IsAtBarEnd).ToList() ?? [];
        atEnd.ForEach(joined.AddDirection);
        rebuild.Remember(() => atEnd.ForEach(direction => joined.Directions!.Delete(direction)));
        bool doubleBefore = SetBarlineCommand.IsDouble(joined);
        SetBarlineCommand.SetDouble(joined, SetBarlineCommand.IsDouble(last));
        rebuild.Remember(() => SetBarlineCommand.SetDouble(joined, doubleBefore));
        double repeatBefore = joined.RepeatCount;
        double numeratorBefore = joined.TimeSignatureNumerator;
        bool commonBefore = joined.TimeSignatureCommon;
        joined.RepeatCount = last.RepeatCount;
        rebuild.Remember(() =>
        {
            joined.RepeatCount = repeatBefore;
            joined.TimeSignatureNumerator = numeratorBefore;
            joined.TimeSignatureCommon = commonBefore;
        });
    }
}

/// <summary>
/// Split bar: the bar of the beat at <paramref name="position"/> is cut in two in front of that beat, in every track. The first bar keeps the section, the repeat start and
/// the tempo of the start; the second bar has the key and clef of the first in every track (so the signature goes on), the repeat end, the jumps and the later tempo changes
/// and fermatas. The two bars get time signatures of their lengths (the bar's unit when it fits, else a smaller one). A rest or empty space that crosses the cut is cut into two
/// of the same kind; empty space stays empty space. Refused: a note or tuplet that crosses the cut, a pickup bar, a cut that no time signature fits, a tie into the next bar from a voice that ends before the cut.
/// One undo step: the bar is whole again.
/// </summary>
public sealed class SplitBarCommand(BeatPosition position) : IEditCommand, ICarriesMarks
{
    private const double TickTolerance = 1;
    private static readonly int[] Units = [1, 2, 4, 8, 16, 32];

    private readonly BarRebuild rebuild = new();
    private InsertBarsCommand? inserted;
    private List<SimileWriter.WrittenOutBar> writtenOut = [];

    /// <summary>The tied notes of the bar behind the split bar, so Undo can tie them again.</summary>
    private List<Note> heldIntoNext = [];

    private bool tookMarks;

    public string Description => "Split bar";

    public EditResult Apply(Score score)
    {
        inserted = null;
        tookMarks = false;
        var beat = Selection.Find(score, position);
        if (beat is null)
        {
            return EditResult.Refused("There is no such beat in this song.");
        }

        var masterBar = score.MasterBars[position.Bar];
        int barTicks = (int)masterBar.CalculateDuration();
        int cut = TupletTime.WrittenSpan(beat).Start;
        string problem = CheckCut(masterBar, cut, barTicks);
        // A bar with the percent sign is cut in the music it plays.
        writtenOut = problem.Length > 0 ? [] : SimileWriter.WriteOutForLayout(BarLayout.StavesOf(score), position.Bar, position.Bar);
        problem = problem.Length > 0 ? problem : CheckVoices(score, cut);
        problem = problem.Length > 0 ? problem : CheckHeldIntoNext(score, cut);
        var signature = SignatureFor(cut, barTicks - cut, (int)masterBar.TimeSignatureDenominator);
        if (problem.Length == 0 && signature is null)
        {
            problem = "The two bars would not get a time signature: split before a note that starts on a beat or on an eighth note.";
        }

        if (problem.Length > 0)
        {
            SimileWriter.PutBack(writtenOut);
            return EditResult.Refused(problem);
        }

        heldIntoNext = BarLayout.StavesOf(score)
            .SelectMany(staff => staff.Bars.ElementAtOrDefault(position.Bar + 1)?.Voices ?? Enumerable.Empty<Voice>())
            .SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Where(note => note.IsTieDestination).ToList();
        var faults = BarFaults.Of(BarLayout.Neighbourhood(score, position.Bar, 1));
        // The bar line may part a note from the one it slides or hammers on to, which a Guitar Pro file cannot keep.
        var links = KeptLinks.Take(BarLayout.StavesOf(score)
            .SelectMany(staff => staff.Bars.Skip(Math.Max(position.Bar - 1, 0)).Take(position.Bar == 0 ? 1 : 2))
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats));
        var insert = new InsertBarsCommand(position.Bar + 1, 1) { LeavesTiesToCaller = true };
        var made = insert.Apply(score);
        if (!made.Success)
        {
            SimileWriter.PutBack(writtenOut);
            return made;
        }

        inserted = insert;
        var second = score.MasterBars[position.Bar + 1];
        var ids = new IdSource(score).ScanNow();

        // A press that begins the second bar must be a Down there, or it looks like a Hold that alphaTab put in.
        RollSustainPedals.TurnPressingHoldsIntoDowns(score);

        // The voices are cut first: whether a voice is unused is read from the bar's length, which the new signatures change.
        foreach (var staff in BarLayout.StavesOf(score))
        {
            SplitStaff(staff, cut, barTicks, ids);
            // What was too long at the end of the bar is now too long at the end of the second one.
            faults.TakeOver(staff.Bars[position.Bar], staff.Bars[position.Bar + 1]);
        }

        SplitMasterBar(masterBar, second, cut, barTicks, signature!.Value);
        rebuild.Remember(BeamGroups.Give(score, [masterBar, second]));

        // Once, with the music in both halves: the ties into the bar behind them are linked with the right beat before them.
        BarLayout.Settle(score, position.Bar, 2);
        var parted = links.TakeOffParted();
        rebuild.Remember(links.GiveBack);
        tookMarks = parted.Count > 0;
        var bars = BarLayout.Neighbourhood(score, position.Bar, 2);
        if (tookMarks)
        {
            BarRules.Finish(bars);
        }

        string lengthProblem = BarRules.Check(bars, before: faults);
        if (lengthProblem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(lengthProblem);
        }

        NoteCommand.RefreshBars(bars);
        var result = EditResult.Done([position.Bar, position.Bar + 1]);
        return tookMarks ? result with { Message = LooseJoins.Sentence(parted.Count) } : result;
    }

    public void Undo(Score score)
    {
        rebuild.Undo();
        bool wasInserted = inserted is not null;
        inserted?.Undo(score);
        inserted = null;
        SimileWriter.PutBack(writtenOut);
        if (wasInserted && (heldIntoNext.Count > 0 || tookMarks))
        {
            heldIntoNext.ForEach(note => note.IsTieDestination = true);
            BarLayout.Settle(score, position.Bar, 1);
        }
    }

    /// <summary>"" or why a note held into the next bar would be parted from its first half: its voice ends before the cut.</summary>
    private string CheckHeldIntoNext(Score score, int cut)
    {
        foreach (var staff in BarLayout.StavesOf(score))
        {
            var next = staff.Bars.ElementAtOrDefault(position.Bar + 1);
            foreach (var voice in next?.Voices ?? Enumerable.Empty<Voice>())
            {
                bool isHeld = voice.Beats.FirstOrDefault()?.Notes.Any(note => note.IsTieDestination) == true;
                var before = staff.Bars[position.Bar].Voices[(int)voice.Index];
                bool goesOn = !BarRebuild.IsUnused(before) && before.Beats.Any(beat => TupletTime.WrittenSpan(beat).End > cut + TickTolerance);
                if (isHeld && !goesOn)
                {
                    return $"A note in {staff.Track.Name}, bar {position.Bar + 1}, is held into the next bar, but its voice ends before the place where the bar is split.";
                }
            }
        }

        return "";
    }

    private static string CheckCut(MasterBar masterBar, int cut, int barTicks)
    {
        if (masterBar.IsAnacrusis)
        {
            return "A pickup bar cannot be split.";
        }

        if (cut <= 0 || cut >= barTicks)
        {
            return "A bar is split in front of a beat: put the cursor on the second or a later beat of the bar.";
        }

        return "";
    }

    /// <summary>"" when no note, tuplet or tie of any track is in the way of a cut at <paramref name="cut"/> ticks.</summary>
    private string CheckVoices(Score score, int cut)
    {
        foreach (var staff in BarLayout.StavesOf(score))
        {
            foreach (var voice in staff.Bars[position.Bar].Voices.Where(voice => !BarRebuild.IsUnused(voice)))
            {
                string problem = CheckVoice(voice, cut, $"{staff.Track.Name}, bar {position.Bar + 1}");
                if (problem.Length > 0)
                {
                    return problem;
                }
            }
        }

        return "";
    }

    private static string CheckVoice(Voice voice, int cut, string where)
    {
        foreach (var beat in voice.Beats)
        {
            // The exact places: alphaTab cuts each note of a group of seven or nine down to whole ticks.
            var (start, end) = TupletTime.WrittenSpan(beat);
            bool crossesCut = start < cut - TickTolerance && end > cut + TickTolerance;
            if (crossesCut && beat.Notes.Count > 0)
            {
                return $"A note in {where} passes the place where the bar is split: shorten it or cut it in two first.";
            }

            if (crossesCut && (beat.HasTuplet || !IsExactInRests(cut - start) || !IsExactInRests(end - cut)))
            {
                return $"A rest in {where} that passes the place where the bar is split is part of a tuplet or has a length that cannot be cut: change it first.";
            }

            bool startsAtCut = Math.Abs(start - cut) <= TickTolerance;
            if (startsAtCut && beat.HasTuplet && beat.PreviousBeat is not null && beat.PreviousBeat.TupletGroup == beat.TupletGroup)
            {
                return $"The place where the bar is split is inside a tuplet in {where}.";
            }
        }

        return "";
    }

    internal static bool IsExactInRests(int ticks) => BeatChunker.RestPieces(ticks).Sum(piece => piece.Ticks) == ticks;

    /// <summary>The two numerators and the unit the two bars get: the bar's own unit when both lengths are whole numbers of it, else the next smaller unit that fits; null when none does.</summary>
    private static (int First, int Second, int Unit)? SignatureFor(int firstTicks, int secondTicks, int unit)
    {
        foreach (int candidate in Units.Where(known => known >= unit))
        {
            int ticksPerCount = BeatChunker.TicksPerWhole / candidate;
            if (firstTicks % ticksPerCount == 0 && secondTicks % ticksPerCount == 0)
            {
                return (firstTicks / ticksPerCount, secondTicks / ticksPerCount, candidate);
            }
        }

        return null;
    }

    private void SplitMasterBar(MasterBar first, MasterBar second, int cut, int barTicks, (int First, int Second, int Unit) signature)
    {
        var before = (first.TimeSignatureNumerator, first.TimeSignatureDenominator, first.TimeSignatureCommon, first.RepeatCount);
        first.TimeSignatureNumerator = signature.First;
        first.TimeSignatureDenominator = signature.Unit;
        first.TimeSignatureCommon = false;
        second.TimeSignatureNumerator = signature.Second;
        second.TimeSignatureDenominator = signature.Unit;
        second.KeySignature = first.KeySignature;
        second.KeySignatureType = first.KeySignatureType;
        second.TripletFeel = first.TripletFeel;
        second.IsFreeTime = first.IsFreeTime;
        second.AlternateEndings = first.AlternateEndings;
        second.RepeatCount = first.RepeatCount;
        first.RepeatCount = 0;
        rebuild.Remember(() => (first.TimeSignatureNumerator, first.TimeSignatureDenominator, first.TimeSignatureCommon, first.RepeatCount) = before);

        // The double line is at the end of the bar, so it goes to the second one (which is new and goes again on Undo).
        bool wasDouble = SetBarlineCommand.IsDouble(first);
        SetBarlineCommand.SetDouble(second, wasDouble);
        SetBarlineCommand.SetDouble(first, false);
        rebuild.Remember(() => SetBarlineCommand.SetDouble(first, wasDouble));

        foreach (var tempo in first.TempoAutomations.ToList())
        {
            double tick = tempo.RatioPosition * barTicks;
            bool isLater = tick >= cut - TickTolerance;
            rebuild.SetRatio(tempo, isLater ? BarRebuild.Moved(tempo.RatioPosition, barTicks, -cut, barTicks - cut) : BarRebuild.Moved(tempo.RatioPosition, barTicks, 0, cut));
            if (isLater)
            {
                rebuild.RemoveTempo(first, tempo);
                rebuild.AddTempo(second, tempo);
            }
        }

        SplitSyncPoints(first, second, cut, barTicks);

        foreach (double offset in first.Fermata?.Keys().Where(offset => offset >= cut - TickTolerance).ToList() ?? [])
        {
            rebuild.MoveFermata(first, offset, second, offset - cut);
        }

        MoveJumps(first, second);
    }

    private void SplitSyncPoints(MasterBar first, MasterBar second, int cut, int barTicks)
    {
        var marks = SyncPointRule.FullListOf(first).ToList();
        if (marks.Count == 0)
        {
            return;
        }

        var earlier = marks.Where(mark => mark.RatioPosition * barTicks < cut - TickTolerance).ToList();
        var later = marks.Except(earlier).ToList();
        earlier.ForEach(mark => rebuild.SetRatio(mark, BarRebuild.Moved(mark.RatioPosition, barTicks, 0, cut)));
        later.ForEach(mark => rebuild.SetRatio(mark, BarRebuild.Moved(mark.RatioPosition, barTicks, -cut, barTicks - cut)));
        rebuild.SetSyncPoints(first, earlier);
        rebuild.SetSyncPoints(second, later);
    }

    /// <summary>Jumps and Fine happen at the end of a bar, so they go to the second bar (the signs Segno and Coda mark where a bar starts and stay).</summary>
    private void MoveJumps(MasterBar first, MasterBar second)
    {
        if (first.Directions is null)
        {
            return;
        }

        var atEnd = first.Directions.Where(JoinBarsCommand.IsAtBarEnd).ToList();
        foreach (var direction in atEnd)
        {
            first.Directions.Delete(direction);
            second.AddDirection(direction);
        }

        rebuild.Remember(() =>
        {
            foreach (var direction in atEnd)
            {
                second.Directions!.Delete(direction);
                first.AddDirection(direction);
            }
        });
    }

    private void SplitStaff(Staff staff, int cut, int barTicks, IdSource ids)
    {
        var first = staff.Bars[position.Bar];
        var second = staff.Bars[position.Bar + 1];
        for (int voiceIndex = 0; voiceIndex < first.Voices.Count; voiceIndex++)
        {
            SplitVoice(first.Voices[voiceIndex], second.Voices[voiceIndex], cut, barTicks, ids);
        }

        foreach (var pedal in first.SustainPedals.ToList())
        {
            double tick = pedal.RatioPosition * barTicks;
            bool isLater = tick >= cut - TickTolerance;
            rebuild.SetPedalRatio(pedal, isLater ? BarRebuild.Moved(pedal.RatioPosition, barTicks, -cut, barTicks - cut) : BarRebuild.Moved(pedal.RatioPosition, barTicks, 0, cut));
            if (isLater)
            {
                rebuild.MovePedal(pedal, first, second);
            }
        }

        var lineBefore = first.BarLineRight;
        second.BarLineRight = first.BarLineRight;
        first.BarLineRight = BarLineStyle.Automatic;
        rebuild.Remember(() => first.BarLineRight = lineBefore);
    }

    /// <summary>The beats that start at or after the cut go to the second bar; a rest or empty space across the cut is cut into two.</summary>
    private void SplitVoice(Voice first, Voice second, int cut, int barTicks, IdSource ids)
    {
        bool isUnused = BarRebuild.IsUnused(first);
        var stays = new List<Beat>();
        var goes = new List<Beat>();
        foreach (var beat in isUnused ? [] : first.Beats.ToList())
        {
            var (start, end) = TupletTime.WrittenSpan(beat);
            if (start >= cut - TickTolerance)
            {
                goes.Add(beat);
            }
            else if (end <= cut + TickTolerance)
            {
                stays.Add(beat);
            }
            else
            {
                var front = Pieces(beat, cut - start, ids);
                // A sound, volume or pan change, and the text, chord name and lyrics, stay at the start of the rest.
                BarRebuild.CarrySounds(beat, front[0]);
                front[0].Text = beat.Text;
                front[0].ChordId = beat.ChordId;
                front[0].Lyrics = beat.Lyrics;
                stays.AddRange(front);
                goes.AddRange(Pieces(beat, end - cut, ids));
            }
        }

        if (isUnused)
        {
            // Songs from old files have bars where voice 1 is unused too; both halves stay unused.
            if (first.Index == 0)
            {
                KeepSilent(first, second, cut, barTicks - cut, ids);
            }

            return;
        }

        rebuild.SetBeats(first, stays);
        if (goes.Count == 0 && first.Index == 0)
        {
            goes = BarChunkRests(barTicks - cut, ids, RestLoudness.At(first, first.Beats.Count));
        }

        if (goes.Count > 0)
        {
            rebuild.SetBeats(second, goes);
        }
    }

    /// <summary>
    /// The second bar gets an empty beat as an unused voice has it, in place of the rests of the new bar. An empty beat that is just as long as its bar
    /// would count as empty space there (<see cref="BarRebuild.IsUnused"/>); then both halves get empty space, so neither has a rest.
    /// </summary>
    private void KeepSilent(Voice first, Voice second, int firstTicks, int secondTicks, IdSource ids)
    {
        var loudness = RestLoudness.At(first, 0);
        var empty = new Beat { IsEmpty = true, Duration = Duration.Quarter, Id = ids.TakeBeatId(), Dynamics = loudness };
        if (TicksOf(first) != firstTicks && BeatChunker.TicksPerWhole / (int)empty.Duration != secondTicks)
        {
            rebuild.SetBeats(second, [empty]);
            return;
        }

        var front = BarRebuild.EmptySpace(firstTicks, ids, loudness);
        BarRebuild.CarrySounds(first.Beats[0], front[0]);
        front[0].Text = first.Beats[0].Text;
        rebuild.SetBeats(first, front);
        rebuild.SetBeats(second, BarRebuild.EmptySpace(secondTicks, ids, loudness));
    }

    private static int TicksOf(Voice voice) => voice.Beats.Sum(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots));

    internal static List<Beat> Pieces(Beat model, int ticks, IdSource ids) =>
        [.. BeatChunker.RestPieces(ticks).Select(piece => new Beat { Duration = piece.Duration, Dots = piece.Dots, IsEmpty = model.IsEmpty, Id = ids.TakeBeatId(), Dynamics = model.Dynamics })];

    private static List<Beat> BarChunkRests(int ticks, IdSource ids, DynamicValue loudness) =>
        [.. BeatChunker.RestPieces(ticks).Select(piece => new Beat { Duration = piece.Duration, Dots = piece.Dots, Id = ids.TakeBeatId(), Dynamics = loudness })];
}
