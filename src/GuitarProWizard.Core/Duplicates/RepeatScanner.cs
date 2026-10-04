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
}

/// <summary>
/// Spec 6.2 scan: left to right, at each position take the longest block that matches an earlier non-overlapping
/// block, then jump past it. Positions index into the bar list, which may already have gaps.
/// An earlier copy never overlaps a copy of another group, so removing one group never takes bars another group keeps.
/// </summary>
internal sealed class RepeatScanner
{
    private const int ShortestAllowedBlock = 1;

    private readonly IReadOnlyList<int> bars;
    private readonly SongAnalysis analysis;
    private readonly PatternMatcher matcher;
    private readonly int[] repeatBlockBarCounts;
    private readonly bool earlierCopyIsKept;
    private readonly bool[] inGroup;
    private readonly List<RepeatGroup> groups = [];

    /// <param name="earlierCopyIsKept">True when the first copy always stays (keep first copies), so it may sit inside a repeat block.</param>
    public RepeatScanner(IReadOnlyList<int> bars, SongAnalysis analysis, PatternMatcher matcher, bool earlierCopyIsKept)
    {
        this.bars = bars;
        this.analysis = analysis;
        this.matcher = matcher;
        this.earlierCopyIsKept = earlierCopyIsKept;
        inGroup = new bool[bars.Count];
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
            Array.Fill(inGroup, true, firstCopy, length);
            Array.Fill(inGroup, true, position, length);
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
            bool usable = KeysCanMatch(start, position, length) && (earlierCopyIsKept || CanBeRemoved(start, length))
                && !OverlapsOtherGroup(start, length);
            if (!usable)
            {
                continue;
            }

            if (matcher.SameMusic(Slice(start, length), block))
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

    /// <summary>True when the block shares bars with an already found copy, unless it is exactly a group's first copy.</summary>
    private bool OverlapsOtherGroup(int start, int length)
    {
        bool isGroupStart = groups.Any(group => group.Starts[0] == start && group.Length == length);
        return !isGroupStart && Array.IndexOf(inGroup, true, start, length) >= 0;
    }

    private bool KeysCanMatch(int startA, int startB, int length)
    {
        if (!matcher.CanUseBarKeys)
        {
            return true;
        }

        for (int offset = 0; offset < length; offset++)
        {
            int keyA = matcher.BarKey(PatternMatcher.AllTracks, bars[startA + offset]);
            int keyB = matcher.BarKey(PatternMatcher.AllTracks, bars[startB + offset]);
            if (keyA != keyB)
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
