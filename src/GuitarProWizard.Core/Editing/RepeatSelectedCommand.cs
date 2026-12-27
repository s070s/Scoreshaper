using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Repeat selected: n copies of the selected music are put straight after it, and the music after the selection moves on by their length. Each voice of
/// each staff is done on its own, from its first to its last selected beat (the beats between them are copied too, with the same notes, strings, frets and
/// MIDI values, so no note can be left out). The music from the selection on is laid out again in the bars as they are now, so bar lines fall where the time
/// signatures say; a beat that crosses a bar line is cut there into tied pieces, and bars with the time signature of the last bar are added at the end of
/// the song (in every track) when the music is longer. Only the selected tracks move; the others keep their bars. A tuplet group, and a grace note with
/// its note, move as one piece. Refused: a count outside 1-64, a selection with only part of such a piece, a bar line inside one, a tuplet that is not
/// complete, a bar with no notes or rests in the voice, a length that cannot be written. A note held into the selection stays held (the further copies
/// strike it). A voice that only rests in the selection moves on by the same length as the lowest selected voice of its staff. Undo takes the added bars out and puts every beat back.
/// When whole bars of every track are selected, no beat is pushed: new bars go in behind them as Duplicate section puts them in
/// (<see cref="BarsCopiedBehind"/>), so tempo changes, sections, repeat signs and time signatures stay with the music behind.
/// </summary>
public sealed class RepeatSelectedCommand(IReadOnlyList<SelectedItem> selected, int count) : DisplaceCommand(selected, 0, DisplaceEdge.Cut)
{
    protected override bool KeepsChangesAtTheirTime => false;

    protected override bool RepeatsMusic => true;

    protected override bool KeepsFirstBeat => true;

    protected override bool TakesRestingVoices => true;

    protected override bool SplitsGroups => false;

    public const int MostCopies = 64;

    private InsertBarsCommand? insertedBars;
    private BarsCopiedBehind? copiedBars;
    private int lastBar;
    private HeldRunMarks? runMarks;

    private int firstRunBar;

    /// <summary>By how many ticks the later music of each selected voice moves on, and from which time in the run.</summary>
    private readonly Dictionary<(Staff Staff, int Voice), (double Ticks, double From)> shifts = [];

    public override string Description => count == 1 ? "Repeat selection" : $"Repeat selection {count} times";

    protected override string Verb => "repeated";

    protected override string CheckSettings() => "";

    protected override string CheckShift(int total) => "";

    protected override bool SaysWhenMarksStay => true;

    public override EditResult Apply(Score score)
    {
        var later = LaterMusic.Take(score, Items);
        var result = Repeat(score);
        if (!result.Success || !later.LeftOthersBehind(score))
        {
            return result;
        }

        return result with { Message = $"{result.Message} The other tracks did not move.".Trim() };
    }

    private EditResult Repeat(Score score)
    {
        insertedBars = null;
        if (count < 1 || count > MostCopies)
        {
            return EditResult.Refused($"Repeat the selection 1 to {MostCopies} times.");
        }

        copiedBars = null;
        runMarks = null;
        shifts.Clear();
        if (WholeBarsOfTheBand(score) is { } whole)
        {
            return RepeatWholeBars(score, whole.First, whole.Last);
        }

        lastBar = score.MasterBars.Count - 1;
        if (Items.Count == 0)
        {
            return base.Apply(score);
        }

        firstRunBar = Items.Min(item => item.Position.Bar);
        var staves = Items.Select(item => score.Tracks[item.Position.Track].Staves[item.Position.Staff]).Distinct().ToList();
        var restMarks = HeldRunMarks.Take(staves, firstRunBar, score.MasterBars.Count - firstRunBar);
        FillSilentBars(score);
        int barsNeeded = BarsNeeded(score);
        if (barsNeeded > 0)
        {
            var insert = new InsertBarsCommand(score.MasterBars.Count, barsNeeded);
            var inserted = insert.Apply(score);
            if (!inserted.Success)
            {
                TakeBackSilentBars();
                return inserted;
            }

            insertedBars = insert;
            ArrangeIntoBarsCommand.FillSelectedVoices(score, Items, lastBar + 1, barsNeeded);
            lastBar += barsNeeded;
        }

        var result = base.Apply(score);
        if (!result.Success && insertedBars is not null)
        {
            // A refusal after the layout was written has already put everything back through Undo; one before it has only the added bars to take out.
            insertedBars.Undo(score);
            insertedBars = null;
        }

        if (!result.Success)
        {
            return result;
        }

        runMarks = restMarks;
        var saidOfMarks = restMarks.Place(lastBar - firstRunBar + 1, shift: ShiftOf);
        return result with { Message = string.Join(" ", saidOfMarks.Prepend(result.Message).Where(sentence => sentence.Length > 0)) };
    }

    /// <summary>
    /// How far a mark at this time moves on: only one at or behind the end of the selection does. A voice that was not selected went along with the
    /// lowest selected voice of its staff.
    /// </summary>
    private double ShiftOf(Staff staff, int voiceIndex, double time)
    {
        if (!shifts.TryGetValue((staff, voiceIndex), out var shift))
        {
            shift = shifts.Where(entry => entry.Key.Staff == staff).OrderBy(entry => entry.Key.Voice).Select(entry => entry.Value).FirstOrDefault();
        }

        return time >= shift.From - BarRules.TickTolerance ? shift.Ticks : 0;
    }

    /// <summary>When the beat ends, in ticks from the start of the run.</summary>
    private double EndInRun(Beat beat)
    {
        var voice = beat.Voice;
        var barsBefore = voice.Bar.Staff.Bars.Skip(firstRunBar).Take((int)voice.Bar.Index - firstRunBar);
        double inBar = voice.Beats.TakeWhile(earlier => earlier != beat).Sum(earlier => BarRules.WrittenLength(earlier)) + BarRules.WrittenLength(beat);
        return barsBefore.Sum(bar => BarRules.LengthOf(bar.MasterBar)) + inBar;
    }

    /// <summary>The first and last bar of the selection when it holds every beat of them in every track (unused voices do not count), else null.</summary>
    private (int First, int Last)? WholeBarsOfTheBand(Score score)
    {
        if (Items.Count == 0)
        {
            return null;
        }

        int first = Items.Min(item => item.Position.Bar);
        int last = Items.Max(item => item.Position.Bar);
        if (first < 0 || last >= score.MasterBars.Count)
        {
            return null;
        }

        var selected = Items.Select(item => item.Position).ToHashSet();
        var beats = BarLayout.StavesOf(score).SelectMany(staff => staff.Bars.Skip(first).Take(last - first + 1))
            .SelectMany(bar => bar.Voices).Where(voice => !BarRebuild.IsUnused(voice)).SelectMany(voice => voice.Beats);
        return beats.All(beat => selected.Contains(BeatPosition.Of(beat))) ? (first, last) : null;
    }

    private EditResult RepeatWholeBars(Score score, int first, int last)
    {
        if (BarsCopiedBehind.HasUnwritablePickup(score.MasterBars[first]))
        {
            return EditResult.Refused("No time signature can show the length of the pickup bar, so nothing was repeated.");
        }

        int length = last - first + 1;
        // Repeat signs and endings are not copied; inside an ending the copies are part of it, as inserted bars are.
        double ending = InsertBarsCommand.EndingAround(score, last + 1);
        var copier = new BarsCopiedBehind(first, length, count);
        var result = copier.Apply(score, (copy, _) =>
        {
            copy.IsRepeatStart = false;
            copy.RepeatCount = 0;
            copy.AlternateEndings = ending;
        });
        if (!result.Success)
        {
            return result;
        }

        copiedBars = copier;
        NoteCommand.RefreshBars(BarLayout.Neighbourhood(score, last + 1, length * count));
        return result with { Message = string.Join(" ", new[] { copier.StruckSentence, copier.DroppedSentence }.Where(part => part.Length > 0)) };
    }

    public override void Undo(Score score)
    {
        if (copiedBars is not null)
        {
            copiedBars.Undo(score);
            copiedBars = null;
            return;
        }

        runMarks?.Undo();
        runMarks = null;
        base.Undo(score);
        insertedBars?.Undo(score);
        insertedBars = null;
    }

    protected override (int First, int Last) BarsToFill(Staff staff, int voiceIndex, int firstSelectedBar, int lastSelectedBar) =>
        (firstSelectedBar, staff.Bars.Count - 1);

    /// <summary>The range of a voice runs to the last beat of the song's last bar, so the music after the selection moves on with it.</summary>
    protected override Beat LastBeatOf(Beat lastSelected)
    {
        var voice = lastSelected.Voice.Bar.Staff.Bars[lastBar].Voices.ElementAtOrDefault((int)lastSelected.Voice.Index);
        return voice is null || voice.IsEmpty ? lastSelected : voice.Beats[^1];
    }

    /// <summary>A bar holds its time signature's length, less the beats before the selection in the first bar of the range.</summary>
    protected override int CapacityOf(Bar bar, IEnumerable<Beat> rangeBeatsInBar)
    {
        var inRange = rangeBeatsInBar.ToList();
        double before = inRange[0].Voice.Beats.Except(inRange).Sum(beat => BarRules.WrittenLength(beat));
        return (int)Math.Round(bar.MasterBar.CalculateDuration() - before);
    }

    /// <summary>The selected music (from the first to the last selected beat) once, <c>count</c> more times, then the music after it up to its last note; rests fill what is left.</summary>
    protected override List<Span> Spans(List<Beat> beats, int total)
    {
        var (firstIndex, lastIndex) = SelectedSpan(beats);
        int lastMusic = LastMusicIndex(beats, lastIndex);
        var spans = new List<Span>();
        int start = 0;
        var selection = MovedBlocks.Of(beats.GetRange(firstIndex, lastIndex - firstIndex + 1));
        for (int copy = 0; copy <= count; copy++)
        {
            foreach (var block in selection)
            {
                start = AddBlock(spans, block, start);
            }
        }

        foreach (var block in MovedBlocks.Of(beats.GetRange(lastIndex + 1, lastMusic - lastIndex)))
        {
            start = AddBlock(spans, block, start);
        }

        if (start > total)
        {
            SpanProblem = "The music does not fit the bars, so nothing was changed.";
        }

        MovedBy = count * selection.Sum(MovedBlocks.LengthOf);
        shifts[(beats[0].Voice.Bar.Staff, (int)beats[0].Voice.Index)] = (MovedBy, EndInRun(beats[lastIndex]));
        AddRest(spans, start, total);
        return spans;
    }

    /// <summary>The first and last index of the selected beats in the voice's beats of the range.</summary>
    private (int First, int Last) SelectedSpan(List<Beat> beats)
    {
        var inVoice = SelectedPositions(BeatPosition.Of(beats[0]));
        return (beats.FindIndex(beat => inVoice.Contains(BeatPosition.Of(beat))), beats.FindLastIndex(beat => inVoice.Contains(BeatPosition.Of(beat))));
    }

    private HashSet<BeatPosition> SelectedPositions(BeatPosition anyBeatOfTheVoice) =>
        [.. Items.Select(item => item.Position).Where(position => position.Track == anyBeatOfTheVoice.Track && position.Staff == anyBeatOfTheVoice.Staff && position.Voice == anyBeatOfTheVoice.Voice)];

    /// <summary>The last beat that is not a plain rest after the selection (the rests at the end of the song are made again to fill the bars); the last selected beat when there is none.</summary>
    private static int LastMusicIndex(List<Beat> beats, int lastSelected)
    {
        int lastMusic = beats.FindLastIndex(beat => !LengthenIntoGapsCommand.IsPlainRest(beat));
        return Math.Max(lastMusic, lastSelected);
    }

    /// <summary>How many bars have to be added after the song's last bar so that the music of every selected voice fits.</summary>
    private int BarsNeeded(Score score)
    {
        int needed = 0;
        foreach (var voiceItems in Items.GroupBy(item => (item.Position.Track, item.Position.Staff, item.Position.Voice)))
        {
            var staff = score.Tracks[voiceItems.Key.Track].Staves[voiceItems.Key.Staff];
            int firstBar = voiceItems.Min(item => item.Position.Bar);
            var voices = Enumerable.Range(firstBar, lastBar - firstBar + 1).Select(index => staff.Bars[index].Voices.ElementAtOrDefault(voiceItems.Key.Voice)).ToList();
            if (voices.Any(voice => voice is null || voice.IsEmpty))
            {
                continue;
            }

            var beats = voices.SelectMany(voice => voice!.Beats).ToList();
            var positions = voiceItems.Select(item => item.Position).ToHashSet();
            int firstIndex = beats.FindIndex(beat => positions.Contains(BeatPosition.Of(beat)));
            int lastIndex = beats.FindLastIndex(beat => positions.Contains(BeatPosition.Of(beat)));
            if (firstIndex < 0)
            {
                continue;
            }

            double selectedTicks = beats.Skip(firstIndex).Take(lastIndex - firstIndex + 1).Sum(beat => BarRules.WrittenLength(beat));
            double afterTicks = beats.Skip(lastIndex + 1).Take(LastMusicIndex(beats, lastIndex) - lastIndex).Sum(beat => BarRules.WrittenLength(beat));
            double room = Math.Round(voices.Sum(voice => voice!.Bar.MasterBar.CalculateDuration()) - beats.Take(firstIndex).Sum(beat => BarRules.WrittenLength(beat)));
            double music = Math.Round(selectedTicks * (count + 1) + afterTicks);
            double lastBarLength = voices[^1]!.Bar.MasterBar.CalculateDuration();
            needed = Math.Max(needed, music > room ? (int)Math.Ceiling((music - room) / lastBarLength) : 0);
        }

        return Math.Max(needed, BarsNeededByRestingVoices(score));
    }

    /// <summary>The same for the voices that go along: their last note moves on by the length of the copies.</summary>
    private int BarsNeededByRestingVoices(Score score)
    {
        int needed = 0;
        foreach (var staffItems in Items.GroupBy(item => (item.Position.Track, item.Position.Staff)))
        {
            var staff = score.Tracks[staffItems.Key.Track].Staves[staffItems.Key.Staff];
            int lowest = staffItems.Min(item => item.Position.Voice);
            var selected = staffItems.Where(item => item.Position.Voice == lowest).Select(item => Selection.Find(score, item.Position)).OfType<Beat>()
                .OrderBy(beat => beat.Voice.Bar.Index).ThenBy(beat => beat.Index).ToList();
            if (selected.Count == 0)
            {
                continue;
            }

            int firstBar = (int)selected[0].Voice.Bar.Index;
            var bars = staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1).ToList();
            static double LengthOf(Bar bar) => bar.MasterBar.CalculateDuration();
            var leadTimes = TimesOf(bars, lowest, LengthOf);
            double from = leadTimes[selected[0]];
            double to = leadTimes[selected[^1]] + BarRules.WrittenLength(selected[^1]);
            double room = bars.Sum(LengthOf);
            foreach (int voiceIndex in UnselectedVoices(staff, firstBar, lastBar))
            {
                var times = TimesOf(bars, voiceIndex, LengthOf);
                double lastEnd = times.Where(entry => entry.Key.Notes.Count > 0)
                    .Select(entry => entry.Value + BarRules.WrittenLength(entry.Key)).DefaultIfEmpty(0).Max();
                double music = Math.Round(lastEnd + ((to - from) * count));
                // No end here: the bars for it are added now.
                bool goesAlong = lastEnd > to && !MustStay(times, from, to, (int)Math.Round((to - from) * count), double.MaxValue);
                if (goesAlong && music > room)
                {
                    needed = Math.Max(needed, (int)Math.Ceiling((music - room) / staff.Bars[lastBar].MasterBar.CalculateDuration()));
                }
            }
        }

        return needed;
    }
}
