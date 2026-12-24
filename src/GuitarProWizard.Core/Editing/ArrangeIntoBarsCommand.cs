using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Arrange into bars: the music of the selected bars (from the first to the last selected bar, each voice of each selected track on its own) is laid out
/// again from its first note to its last in the bars as they are now, so bar lines fall where the time signatures say. A beat that crosses a new bar
/// line is cut there into tied pieces (a note's pitch, string and fret stay on every piece); the order of the music, its length and every rest between
/// notes stay. The rests after the last note of a voice are made again to fill the bars. When the music is longer than the bars, empty bars with the time
/// signature of the last selected bar are added after it (in every track) as far as needed; when it is shorter, the bars at the end are left empty.
/// Section markers, repeats, endings, jumps, tempo and key changes and double lines go with their music (<see cref="MovedMarks"/>).
/// Refused: a voice with a tuplet or a grace note in the range, a tie that reaches out of it, a bar of the range that has no notes or rests in one of
/// its voices, a length that cannot be written. Built on <see cref="DisplaceCommand"/>; undo takes the added bars out and puts every beat back.
/// </summary>
public sealed class ArrangeIntoBarsCommand(IReadOnlyList<SelectedItem> selected) : DisplaceCommand(selected, 0, DisplaceEdge.Cut)
{
    private InsertBarsCommand? insertedBars;
    private int addedBars;
    private MovedMarks? marks;

    /// <summary>After Apply: "" or the marks that stayed on their bars because no new bar line is where they were.</summary>
    internal string MarksMessage => marks?.Message ?? "";

    public override string Description => "Arrange into bars";

    protected override string Verb => "arranged";

    protected override string CheckSettings() => "";

    protected override string CheckShift(int total) => "";

    public override EditResult Apply(Score score)
    {
        insertedBars = null;
        addedBars = 0;
        marks = null;
        if (Items.Count == 0)
        {
            return base.Apply(score);
        }

        double[] oldLengths = MusicLengths(score);
        int barsNeeded = BarsNeeded(score);
        if (barsNeeded > 0)
        {
            var insert = new InsertBarsCommand(LastBar + 1, barsNeeded);
            var inserted = insert.Apply(score);
            if (!inserted.Success)
            {
                return inserted;
            }

            insertedBars = insert;
            addedBars = barsNeeded;
            FillSelectedVoices(score, Items, LastBar + 1, barsNeeded);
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

        marks = MovedMarks.Move(score, FirstBar, oldLengths, oldLengths.Length + addedBars);
        string message = string.Join(" ", new[] { result.Message, marks.Message }.Where(sentence => sentence.Length > 0));
        return result with { Message = message };
    }

    public override void Undo(Score score)
    {
        marks?.Undo(score);
        if (insertedBars is null)
        {
            base.Undo(score);
            return;
        }

        base.Undo(score);
        insertedBars.Undo(score);
        insertedBars = null;
    }

    private int FirstBar => Items.Min(item => item.Position.Bar);

    private int LastBar => Items.Max(item => item.Position.Bar);

    protected override Beat FirstBeatOf(Beat firstSelected) => BarEdge(firstSelected, FirstBar, false) ?? firstSelected;

    protected override Beat LastBeatOf(Beat lastSelected) => BarEdge(lastSelected, LastBar + addedBars, true) ?? lastSelected;

    protected override int CapacityOf(Bar bar, IEnumerable<Beat> rangeBeatsInBar) => (int)Math.Round(bar.MasterBar.CalculateDuration());

    /// <summary>The first or last beat of the bar's voice, in the same voice as the beat; null when that bar has no music in the voice.</summary>
    private static Beat? BarEdge(Beat beat, int barIndex, bool isLast)
    {
        var voice = beat.Voice.Bar.Staff.Bars[barIndex].Voices.ElementAtOrDefault((int)beat.Voice.Index);
        if (voice is null || voice.IsEmpty)
        {
            return null;
        }

        return isLast ? voice.Beats[^1] : voice.Beats[0];
    }

    /// <summary>The music of a voice from its first beat to its last note, one after the other; rests fill what is left of the bars.</summary>
    protected override List<Span> Spans(List<Beat> beats, int total)
    {
        int lastMusic = beats.FindLastIndex(beat => !LengthenIntoGapsCommand.IsPlainRest(beat));
        var spans = new List<Span>();
        int start = 0;
        for (int index = 0; index <= lastMusic; index++)
        {
            int length = (int)Math.Round(beats[index].DisplayDuration);
            spans.Add(new Span(beats[index], start, length));
            start += length;
        }

        if (start > total)
        {
            SpanProblem = "The music does not fit the bars, so nothing was changed.";
        }

        AddRest(spans, start, total);
        return spans;
    }

    /// <summary>How long the music of each bar of the range is before it is laid out again (the longest of the arranged voices), in ticks.</summary>
    private double[] MusicLengths(Score score)
    {
        var voices = Items.Select(item => (item.Position.Track, item.Position.Staff, item.Position.Voice)).Distinct().ToList();
        return [.. Enumerable.Range(FirstBar, LastBar - FirstBar + 1).Select(barIndex => voices.Max(place =>
            score.Tracks[place.Track].Staves[place.Staff].Bars[barIndex].Voices.ElementAtOrDefault(place.Voice)?.Beats.Sum(beat => beat.DisplayDuration) ?? 0))];
    }

    /// <summary>How many bars have to be added after the last selected bar so that the music of every selected voice fits.</summary>
    private int BarsNeeded(Score score)
    {
        int needed = 0;
        foreach (var voiceItems in Items.GroupBy(item => (item.Position.Track, item.Position.Staff, item.Position.Voice)))
        {
            var staff = score.Tracks[voiceItems.Key.Track].Staves[voiceItems.Key.Staff];
            var voices = Enumerable.Range(FirstBar, LastBar - FirstBar + 1).Select(index => staff.Bars[index].Voices.ElementAtOrDefault(voiceItems.Key.Voice)).ToList();
            if (voices.Any(voice => voice is null || voice.IsEmpty))
            {
                continue;
            }

            var beats = voices.SelectMany(voice => voice!.Beats).ToList();
            int lastMusic = beats.FindLastIndex(beat => !LengthenIntoGapsCommand.IsPlainRest(beat));
            double music = beats.Take(lastMusic + 1).Sum(beat => beat.DisplayDuration);
            double room = voices.Sum(voice => voice!.Bar.MasterBar.CalculateDuration());
            double lastBarLength = voices[^1]!.Bar.MasterBar.CalculateDuration();
            needed = Math.Max(needed, music > room ? (int)Math.Ceiling((music - room) / lastBarLength) : 0);
        }

        return needed;
    }

    /// <summary>The added bars get rests in the voices that are arranged, so those voices have bars to lay music into (the other voices stay empty there).</summary>
    internal static void FillSelectedVoices(Score score, IReadOnlyList<SelectedItem> items, int firstAddedBar, int addedBars)
    {
        foreach (var voiceItems in items.GroupBy(item => (item.Position.Track, item.Position.Staff, item.Position.Voice)).Where(group => group.Key.Voice > 0))
        {
            var staff = score.Tracks[voiceItems.Key.Track].Staves[voiceItems.Key.Staff];
            foreach (var bar in Enumerable.Range(firstAddedBar, addedBars).Select(index => staff.Bars[index]))
            {
                var voice = bar.Voices.ElementAtOrDefault(voiceItems.Key.Voice);
                if (voice is null || !voice.IsEmpty)
                {
                    continue;
                }

                voice.Beats.Clear();
                foreach (var piece in BeatChunker.RestPieces((int)bar.MasterBar.CalculateDuration()))
                {
                    RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots);
                }
            }
        }
    }
}
