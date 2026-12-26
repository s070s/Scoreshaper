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
/// A tuplet group, and a grace note with its main note, move as one piece. Refused: a new bar line that would cut such a piece, a tuplet group that is
/// not complete, a tie that reaches out of the range, a bar of the range that has no notes or rests in one of its voices, a length that cannot be written. Built on <see cref="DisplaceCommand"/>; undo takes the added bars out and puts every beat back.
/// </summary>
public sealed class ArrangeIntoBarsCommand(IReadOnlyList<SelectedItem> selected) : DisplaceCommand(selected, 0, DisplaceEdge.Cut)
{
    protected override bool KeepsChangesAtTheirTime => false;

    private InsertBarsCommand? insertedBars;
    private int addedBars;
    private MovedMarks? marks;
    private List<SimileWriter.WrittenOutBar> writtenOut = [];
    private SilentVoiceBars? shortBars;

    /// <summary>Over several tracks or voices a short bar gets rests at its end first. A new time signature turns this off: it has evened the bars itself.</summary>
    internal bool FillsShortBars { get; init; } = true;

    /// <summary>After Apply: "" or the marks that stayed on their bars because no new bar line is where they were.</summary>
    internal string MarksMessage => marks?.Message ?? "";

    /// <summary>After a refused Apply: true when a tuplet or a grace note stood in the way, so the bars must not change around it.</summary>
    internal bool CutsAGroup { get; private set; }

    /// <summary>After Apply: how many bars went in after the last selected one.</summary>
    internal int AddedBars => addedBars;

    public override string Description => "Arrange into bars";

    protected override bool MovesGroupsWhole => true;

    protected override string Verb => "arranged";

    protected override string CheckSettings() => "";

    protected override string CheckShift(int total) => "";

    public override EditResult Apply(Score score)
    {
        insertedBars = null;
        addedBars = 0;
        marks = null;
        CutsAGroup = false;
        if (Items.Count == 0)
        {
            return base.Apply(score);
        }

        var staves = Items.Select(item => score.Tracks[item.Position.Track].Staves[item.Position.Staff]).Distinct().ToList();
        string gap = BarChoice.GapProblem(Items, staves);
        if (gap.Length > 0)
        {
            return EditResult.Refused(gap);
        }

        FillSilentBars(score);
        Prepare(score);
        double[] oldLengths = MusicLengths(score);
        int barsNeeded = BarsNeeded(score);
        if (barsNeeded > 0)
        {
            var insert = new InsertBarsCommand(LastBar + 1, barsNeeded);
            var inserted = insert.Apply(score);
            if (!inserted.Success)
            {
                TakeBackPreparation();
                TakeBackSilentBars();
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
            TakeBackPreparation();
            return result;
        }

        marks = MovedMarks.Move(score, FirstBar, oldLengths, oldLengths.Length + addedBars);
        string message = string.Join(" ", new[] { result.Message, marks.Message }.Where(sentence => sentence.Length > 0));
        return result with { Message = message };
    }

    public override void Undo(Score score)
    {
        marks?.Undo(score);
        base.Undo(score);
        insertedBars?.Undo(score);
        insertedBars = null;
        TakeBackPreparation();
    }

    /// <summary>Writes out the bars with a repeat-the-bar sign and, over several tracks or voices, fills the short bars.</summary>
    private void Prepare(Score score)
    {
        var run = score.MasterBars.Skip(FirstBar).Take(LastBar - FirstBar + 1).ToList();
        var staves = Items.Select(item => score.Tracks[item.Position.Track].Staves[item.Position.Staff]).Distinct().ToList();
        writtenOut = SimileWriter.WriteOutForLayout(staves, FirstBar, LastBar);
        bool isSeveral = Items.Select(item => (item.Position.Track, item.Position.Staff, item.Position.Voice)).Distinct().Count() > 1;
        shortBars = FillsShortBars && isSeveral ? SilentVoiceBars.Of(score, Items) : null;
        shortBars?.FillShortBars(run);
    }

    private void TakeBackPreparation()
    {
        if (shortBars is not null)
        {
            shortBars.UndoFilling();
            BarRules.Finish(shortBars.FilledBars.Distinct().ToList());
            NoteCommand.RefreshBars(shortBars.FilledBars.Distinct().ToList());
            shortBars = null;
        }

        SimileWriter.PutBack(writtenOut);
        writtenOut = [];
    }

    private int FirstBar => Items.Min(item => item.Position.Bar);

    private int LastBar => Items.Max(item => item.Position.Bar);

    protected override (int First, int Last) BarsToFill(Score score, int firstSelectedBar, int lastSelectedBar) => (FirstBar, LastBar);

    protected override Beat FirstBeatOf(Beat firstSelected) => BarEdge(firstSelected, FirstBar, false) ?? firstSelected;

    protected override Beat LastBeatOf(Beat lastSelected) => BarEdge(lastSelected, LastBar + addedBars, true) ?? lastSelected;

    protected override int CapacityOf(Bar bar, IEnumerable<Beat> rangeBeatsInBar) => (int)Math.Round(BarRules.LengthOf(bar.MasterBar));

    protected override string GroupProblem(List<Beat> beats, List<Bar> rangeBars)
    {
        var barEnds = new List<int>();
        foreach (var bar in rangeBars)
        {
            barEnds.Add(barEnds.LastOrDefault() + CapacityOf(bar, []));
        }

        int start = 0;
        foreach (var block in MusicBlocks(beats))
        {
            int length = LengthOfBlock(block);
            bool isCut = barEnds.Any(end => end > start && end < start + length);
            string problem = IsWhole(block) ? BlockProblem(block, isCut) : "";
            if (problem.Length > 0)
            {
                CutsAGroup = true;
                return problem;
            }

            start += length;
        }

        return "";
    }

    /// <summary>The track's name as a sentence says it.</summary>
    internal static string NameOf(Track track) => string.IsNullOrWhiteSpace(track.Name) ? $"track {track.Index + 1}" : track.Name;

    /// <summary>"" or why this tuplet group or grace note cannot move whole.</summary>
    private static string BlockProblem(List<Beat> block, bool isCut)
    {
        var bar = block[0].Voice.Bar;
        string place = $"in bar {bar.Index + 1} of {NameOf(bar.Staff.Track)}";
        var group = block.Where(beat => beat.GraceType == GraceType.None).ToList();
        bool isTuplet = group.Count > 0 && VoiceFlow.IsTuplet(group[0]);
        if (isTuplet && !TupletGroups.IsComplete(group))
        {
            return $"A tuplet {place} is incomplete, so nothing was changed: complete it or make its notes plain first.";
        }

        string what = isTuplet ? "A tuplet" : "A grace note";
        return isCut ? $"{what} {place} would be cut by a new bar line, so nothing was changed: move or delete it first." : "";
    }

    /// <summary>
    /// The beats in order as the pieces that stay together: a tuplet group, grace notes with the note after them, or one plain beat. Only a plain beat
    /// may be cut at a bar line.
    /// </summary>
    private static List<List<Beat>> Blocks(IEnumerable<Beat> beats)
    {
        var blocks = new List<List<Beat>>();
        foreach (var barBeats in beats.GroupBy(beat => beat.Voice.Bar))
        {
            var groups = TupletGroups.Of(barBeats);
            var block = new List<Beat>();
            foreach (var beat in barBeats)
            {
                block.Add(beat);
                bool goesOn = beat.GraceType != GraceType.None || groups.Any(group => group.Contains(beat) && group[^1] != beat);
                if (!goesOn)
                {
                    blocks.Add(block);
                    block = [];
                }
            }

            if (block.Count > 0)
            {
                blocks.Add(block);
            }
        }

        return blocks;
    }

    /// <summary>The blocks from the first beat to the last block with a note or a tuplet: the plain rests after it are made again.</summary>
    private static List<List<Beat>> MusicBlocks(IEnumerable<Beat> beats)
    {
        var blocks = Blocks(beats);
        int lastMusic = blocks.FindLastIndex(block => !block.All(LengthenIntoGapsCommand.IsPlainRest));
        return blocks.GetRange(0, lastMusic + 1);
    }

    private static bool IsWhole(List<Beat> block) => block.Count > 1 || VoiceFlow.IsTuplet(block[0]) || block[0].GraceType != GraceType.None;

    /// <summary>A grace note counts nothing; a tuplet group is rounded once, so its cut ticks do not add up to a gap.</summary>
    private static int LengthOfBlock(List<Beat> block) => (int)Math.Round(block.Sum(beat => BarRules.WrittenLength(beat)));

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
        var spans = new List<Span>();
        int start = 0;
        foreach (var block in MusicBlocks(beats))
        {
            int length = LengthOfBlock(block);
            spans.Add(new Span(block[0], start, length, IsWhole(block) ? block : null));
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
            score.Tracks[place.Track].Staves[place.Staff].Bars[barIndex].Voices.ElementAtOrDefault(place.Voice) is { } voice ? BarRules.WrittenLength(voice) : 0))];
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

            double music = MusicBlocks(voices.SelectMany(voice => voice!.Beats)).Sum(LengthOfBlock);
            double room = voices.Sum(voice => CapacityOf(voice!.Bar, []));
            double lastBarLength = CapacityOf(voices[^1]!.Bar, []);
            needed = Math.Max(needed, music > room ? (int)Math.Ceiling((music - room) / lastBarLength) : 0);
        }

        return needed;
    }

    /// <summary>The added bars get rests in the voices that are arranged, so those voices have bars to lay music into (the other voices stay empty there).</summary>
    internal static void FillSelectedVoices(Score score, IReadOnlyList<SelectedItem> items, int firstAddedBar, int addedBars)
    {
        var ids = new IdSource(score);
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
                    RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, ids);
                }

                // Finishing tells the voice that it is used now.
                BarRules.Finish([bar]);
            }
        }
    }
}
