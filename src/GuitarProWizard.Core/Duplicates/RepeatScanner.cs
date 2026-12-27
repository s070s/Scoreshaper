using GuitarProWizard.Core.Analysis;

namespace GuitarProWizard.Core.Duplicates;

/// <summary>All copies of one repeated block, as start positions inside the scanned bar list (song order).</summary>
internal sealed class RepeatGroup
{
    public RepeatGroup(int firstStart, int length)
    {
        Length = length;
        Starts.Add(firstStart);
    }

    public int Length { get; }
    public List<int> Starts { get; } = [];

    /// <summary>For a scan of the bar list turned round: puts the starts back into song order.</summary>
    public void TurnRound(int barCount)
    {
        for (int copy = 0; copy < Starts.Count; copy++)
        {
            Starts[copy] = barCount - Starts[copy] - Length;
        }

        Starts.Sort();
    }
}

/// <summary>
/// Spec 6.2 scan: left to right, at each position take the longest block that matches an earlier non-overlapping
/// block, then jump past it. Positions index into the bar list, which may already have gaps.
/// The copy found first always stays; every later one may be left out. A copy never takes a bar that may be left out as
/// its earlier copy, so removing one group never takes bars another group keeps. To keep the last copies, the caller
/// hands in the list turned round.
/// </summary>
internal sealed class RepeatScanner
{
    private const int ShortestAllowedBlock = 1;

    private readonly IReadOnlyList<int> bars;
    private readonly SongAnalysis analysis;
    private readonly PatternMatcher matcher;
    private readonly int[] repeatBlockBarCounts;
    private readonly bool[] mayBeLeftOut;
    private readonly List<RepeatGroup> groups = [];

    public RepeatScanner(IReadOnlyList<int> bars, SongAnalysis analysis, PatternMatcher matcher)
    {
        this.bars = bars;
        this.analysis = analysis;
        this.matcher = matcher;
        mayBeLeftOut = new bool[bars.Count];
        // How many bars of each repeat block are in the list; a removed block must take all of them or none.
        repeatBlockBarCounts = analysis.RepeatBlocks
            .Select(repeatBlock => bars.Count(repeatBlock.Contains))
            .ToArray();
    }

    public List<RepeatGroup> FindRepeatGroups()
    {
        int position = 0;
        while (position < bars.Count)
        {
            var (length, firstCopy) = FindLongestRepeatAt(position);
            if (length == 0)
            {
                position++;
                continue;
            }

            AddToGroup(firstCopy, position, length);
            Array.Fill(mayBeLeftOut, true, position, length);
            position += length;
        }

        return groups;
    }

    private (int Length, int FirstCopy) FindLongestRepeatAt(int position)
    {
        // The earlier copy must end before this block starts, so the block can be at most "position" bars long.
        int longest = Math.Min(matcher.Settings.MaximumPatternBars, Math.Min(position, bars.Count - position));
        int shortest = Math.Max(ShortestAllowedBlock, matcher.Settings.MinimumPatternBars);
        for (int length = longest; length >= shortest; length--)
        {
            if (!CanBeRemoved(position, length))
            {
                continue;
            }

            int firstCopy = FindEarlierCopy(position, length);
            if (firstCopy >= 0)
            {
                return (length, firstCopy);
            }
        }

        return (0, -1);
    }

    private int FindEarlierCopy(int position, int length)
    {
        var block = Slice(position, length);
        for (int start = 0; start + length <= position; start++)
        {
            bool usable = matcher.KeysCanMatch(PatternMatcher.AllTracks, bars, start, PatternMatcher.AllTracks, bars, position, length)
                && Array.IndexOf(mayBeLeftOut, true, start, length) < 0;
            if (!usable)
            {
                continue;
            }

            if (matcher.SameMusic(Slice(start, length), block) && PrintedWords.MayStandFor(analysis, block, Slice(start, length)))
            {
                return start;
            }
        }

        return -1;
    }

    /// <summary>Has notes, and does not cut through a repeat block.</summary>
    private bool CanBeRemoved(int start, int length)
    {
        var blockBars = Slice(start, length);
        if (blockBars.All(analysis.AnalysisMusic.IsBarEmpty))
        {
            return false;
        }

        for (int index = 0; index < analysis.RepeatBlocks.Count; index++)
        {
            int barsInside = blockBars.Count(analysis.RepeatBlocks[index].Contains);
            if (barsInside > 0 && barsInside < repeatBlockBarCounts[index])
            {
                return false;
            }
        }

        return true;
    }

    private void AddToGroup(int firstCopy, int position, int length)
    {
        var group = groups.FirstOrDefault(existing => existing.Starts[0] == firstCopy && existing.Length == length);
        if (group == null)
        {
            group = new RepeatGroup(firstCopy, length);
            groups.Add(group);
        }

        group.Starts.Add(position);
    }

    private int[] Slice(int start, int length) => bars.Skip(start).Take(length).ToArray();
}
