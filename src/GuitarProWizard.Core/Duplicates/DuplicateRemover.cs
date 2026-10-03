using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;

namespace GuitarProWizard.Core.Duplicates;

public sealed class RemovalResult
{
    /// <summary>Source bar indexes that stay, in order.</summary>
    public List<int> KeptBars { get; set; } = [];

    /// <summary>Plain descriptions, e.g. "bars 9-12 left out: repeat of P1" (1-based original bar numbers).</summary>
    public List<string> Removed { get; set; } = [];
}

/// <summary>OWNER: module B. Spec 6.2. Uses analysis.AnalysisMusic, RepeatBlocks and a PatternMatcher.</summary>
public static class DuplicateRemover
{
    private const string PartNamePrefix = "Part ";
    private const int MinimumCopiesToKeep = 1;

    /// <summary>
    /// "In the whole song" (or inside one part): scan left to right; at each bar take the longest block
    /// (max → min Pattern length) matching an earlier non-overlapping block; keep the chosen copies
    /// (CopiesToKeep, First/Last) of each Pattern; a repeat block is removed only as a whole.
    /// </summary>
    public static RemovalResult RemoveRepeats(
        IReadOnlyList<int> bars, SongAnalysis analysis, MatchSettings match, DuplicateSettings duplicates)
    {
        var matcher = new PatternMatcher(analysis.AnalysisMusic, match);
        return RemoveRepeats(bars, analysis, matcher, duplicates);
    }

    /// <summary>
    /// "After splitting": removes repeats inside each part (updates part.Bars and part.RemovedDuplicates), then sets
    /// part.SameAs = "Part N" for parts whose music matches an earlier kept part (respecting CopiesToKeep/Keep).
    /// </summary>
    public static void RemoveAfterSplitting(
        IList<PartPlan> parts, SongAnalysis analysis, MatchSettings match, DuplicateSettings duplicates)
    {
        var matcher = new PatternMatcher(analysis.AnalysisMusic, match);
        foreach (var part in parts)
        {
            var result = RemoveRepeats(part.Bars, analysis, matcher, duplicates);
            part.Bars = result.KeptBars;
            part.RemovedDuplicates.AddRange(result.Removed);
        }

        MarkSameParts(parts, analysis, matcher, duplicates);
    }

    private static RemovalResult RemoveRepeats(
        IReadOnlyList<int> bars, SongAnalysis analysis, PatternMatcher matcher, DuplicateSettings duplicates)
    {
        var groups = new RepeatScanner(bars, analysis, matcher).FindRepeatGroups();
        var leftOut = new bool[bars.Count];
        var descriptions = new List<(int Position, string Text)>();
        foreach (var group in groups)
        {
            AddLeftOutCopies(group, bars, analysis, duplicates, leftOut, descriptions);
        }

        var result = new RemovalResult();
        for (int position = 0; position < bars.Count; position++)
        {
            if (!leftOut[position])
            {
                result.KeptBars.Add(bars[position]);
            }
        }

        result.Removed = descriptions.OrderBy(description => description.Position)
            .Select(description => description.Text)
            .ToList();
        return result;
    }

    private static void AddLeftOutCopies(
        RepeatGroup group,
        IReadOnlyList<int> bars,
        SongAnalysis analysis,
        DuplicateSettings duplicates,
        bool[] leftOut,
        List<(int Position, string Text)> descriptions)
    {
        var copiesLeftOut = ChooseCopiesToLeaveOut(group.Starts.Count, duplicates);
        int firstKeptStart = group.Starts[Array.IndexOf(copiesLeftOut, false)];
        string original = DescribeOriginal(group, firstKeptStart, bars, analysis);
        for (int copy = 0; copy < group.Starts.Count; copy++)
        {
            if (!copiesLeftOut[copy])
            {
                continue;
            }

            int start = group.Starts[copy];
            Array.Fill(leftOut, true, start, group.Length);
            var copyBars = bars.Skip(start).Take(group.Length).ToList();
            descriptions.Add((start, $"{DescribeBars(copyBars)} left out: repeat of {original}"));
        }
    }

    /// <summary>result[i] = copy i (in song order) is left out.</summary>
    private static bool[] ChooseCopiesToLeaveOut(int copyCount, DuplicateSettings duplicates)
    {
        int copiesToKeep = Math.Max(MinimumCopiesToKeep, duplicates.CopiesToKeep);
        var leaveOut = new bool[copyCount];
        for (int copy = 0; copy < copyCount; copy++)
        {
            bool kept = duplicates.Keep == KeepWhichCopies.First
                ? copy < copiesToKeep
                : copy >= copyCount - copiesToKeep;
            leaveOut[copy] = !kept;
        }

        return leaveOut;
    }

    /// <summary>The Pattern ID when the song's Pattern list has this block; otherwise the kept copy's bars.</summary>
    private static string DescribeOriginal(RepeatGroup group, int keptStart, IReadOnlyList<int> bars, SongAnalysis analysis)
    {
        foreach (int start in group.Starts)
        {
            string? patternId = FindPatternId(bars, start, group.Length, analysis.Patterns);
            if (patternId != null)
            {
                return patternId;
            }
        }

        return DescribeBars(bars.Skip(keptStart).Take(group.Length).ToList());
    }

    private static string? FindPatternId(
        IReadOnlyList<int> bars, int start, int length, IReadOnlyList<PatternOccurrence> patterns)
    {
        int firstBar = bars[start];
        bool contiguous = bars[start + length - 1] == firstBar + length - 1;
        if (!contiguous)
        {
            return null;
        }

        var occurrence = patterns.FirstOrDefault(pattern => pattern.StartBar == firstBar && pattern.BarCount == length);
        return occurrence?.PatternId;
    }

    /// <summary>"bar 5", "bars 9-12" or "bars 9-10, 14-15" (1-based bar numbers).</summary>
    private static string DescribeBars(IReadOnlyList<int> sourceBars)
    {
        var runs = new List<string>();
        int runStart = 0;
        for (int index = 1; index <= sourceBars.Count; index++)
        {
            bool runContinues = index < sourceBars.Count && sourceBars[index] == sourceBars[index - 1] + 1;
            if (runContinues)
            {
                continue;
            }

            int firstNumber = sourceBars[runStart] + 1;
            int lastNumber = sourceBars[index - 1] + 1;
            runs.Add(firstNumber == lastNumber ? $"{firstNumber}" : $"{firstNumber}-{lastNumber}");
            runStart = index;
        }

        string word = sourceBars.Count == 1 ? "bar" : "bars";
        return $"{word} {string.Join(", ", runs)}";
    }

    private static void MarkSameParts(
        IList<PartPlan> parts, SongAnalysis analysis, PatternMatcher matcher, DuplicateSettings duplicates)
    {
        var groups = new List<List<PartPlan>>();
        foreach (var part in parts)
        {
            // Parts that are already dropped or hold no music are never "the same as" another part.
            if (part.IsDropped || part.Bars.All(analysis.AnalysisMusic.IsBarEmpty))
            {
                continue;
            }

            var group = groups.FirstOrDefault(existing => matcher.SameMusic(existing[0].Bars, part.Bars));
            if (group == null)
            {
                groups.Add([part]);
                continue;
            }

            group.Add(part);
        }

        foreach (var group in groups)
        {
            MarkDroppedCopies(group, duplicates);
        }
    }

    private static void MarkDroppedCopies(List<PartPlan> group, DuplicateSettings duplicates)
    {
        var copiesLeftOut = ChooseCopiesToLeaveOut(group.Count, duplicates);
        var firstKept = group[Array.IndexOf(copiesLeftOut, false)];
        for (int copy = 0; copy < group.Count; copy++)
        {
            if (copiesLeftOut[copy])
            {
                group[copy].SameAs = PartNamePrefix + firstKept.PartNumber;
            }
        }
    }
}
