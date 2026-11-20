using System.Globalization;
using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;

namespace GuitarProWizard.Core.Duplicates;

/// <summary>
/// One left-out copy: its bars and what it repeats (a Pattern ID, or the kept copy's bars). Bars are the song's working
/// bar indexes; the report turns them into original bar numbers when it writes the text.
/// </summary>
public sealed record RemovedRepeat(IReadOnlyList<int> Bars, IReadOnlyList<int> CopyOf, string PatternId)
{
    /// <summary>
    /// One clause per repeated block, with each bar index turned into a song bar by toOriginal: copies of the same block
    /// are merged, like "bars 5-24 left out (5 copies of bars 1-4)" (a Pattern ID names the block when there is one).
    /// </summary>
    public static List<string> DescribeMerged(IEnumerable<RemovedRepeat> repeats, Func<int, int> toOriginal)
    {
        var clauses = new List<string>();
        foreach (var copies in repeats.GroupBy(repeat => repeat.BlockName(toOriginal)))
        {
            string leftOut = BarRanges.Describe(BarsOf(copies, toOriginal));
            string copyText = copies.Count() == 1 ? "copy" : $"{copies.Count()} copies";
            clauses.Add($"{leftOut} left out ({copyText} of {copies.Key})");
        }

        return clauses;
    }

    /// <summary>One short sentence for the Notes column: "20 bars left out: 5 repeats of bars 1-4", or "" when nothing was left out.</summary>
    public static string Summarize(IEnumerable<RemovedRepeat> repeats, Func<int, int> toOriginal)
    {
        var repeatList = repeats.ToList();
        if (repeatList.Count == 0)
        {
            return "";
        }

        var blocks = repeatList
            .GroupBy(repeat => BarRanges.Describe(repeat.CopyOf.Select(toOriginal).ToList()))
            .Select(copies => $"{Count(copies.Count(), "repeat", "repeats")} of {copies.Key}");
        int barCount = repeatList.SelectMany(repeat => repeat.Bars).Distinct().Count();
        return $"{Count(barCount, "bar", "bars")} left out: {string.Join(", ", blocks)}";
    }

    private string BlockName(Func<int, int> toOriginal) =>
        PatternId.Length > 0 ? PatternId : BarRanges.Describe(CopyOf.Select(toOriginal).ToList());

    private static List<int> BarsOf(IEnumerable<RemovedRepeat> copies, Func<int, int> toOriginal) =>
        copies.SelectMany(copy => copy.Bars.Select(toOriginal)).Distinct().Order().ToList();

    private static string Count(int count, string singular, string plural) => $"{count} {(count == 1 ? singular : plural)}";
}

public sealed class RemovalResult
{
    /// <summary>Source bar indexes that stay, in order.</summary>
    public List<int> KeptBars { get; set; } = [];

    /// <summary>Left-out copies, in song order.</summary>
    public List<RemovedRepeat> Removed { get; set; } = [];

    /// <summary>Plain descriptions with bar numbers as they are (no write-out or beat parts).</summary>
    public List<string> Descriptions => RemovedRepeat.DescribeMerged(Removed, bar => bar);
}

/// <summary>OWNER: module B. Spec 6.2. Uses analysis.AnalysisMusic, RepeatBlocks and a PatternMatcher.</summary>
public static class DuplicateRemover
{
    /// <summary>How a part is named in "Same music as Part 3".</summary>
    public const string PartNamePrefix = "Part ";
    private const int MinimumCopiesToKeep = 1;

    /// <summary>
    /// "Whole song" (or inside one part): scan left to right; at each bar take the longest block
    /// (max → min Pattern length) matching an earlier non-overlapping block; keep the chosen copies
    /// (CopiesToKeep, First/Last) of each Pattern; a repeat block is removed only as a whole.
    /// </summary>
    public static RemovalResult RemoveRepeats(
        IReadOnlyList<int> bars, SongAnalysis analysis, MatchSettings match, DuplicateSettings duplicates)
    {
        return RemoveRepeats(bars, analysis, MatcherFor(analysis, match), duplicates);
    }

    /// <summary>The song's own matcher when it compares under these settings, so its bar keys are built only once.</summary>
    private static PatternMatcher MatcherFor(SongAnalysis analysis, MatchSettings match) =>
        analysis.Comparer is PatternMatcher matcher && matcher.Settings == match
            ? matcher
            : new PatternMatcher(analysis.AnalysisMusic, match);

    /// <summary>
    /// "After split": removes repeats inside each part when insideParts is true (updates part.Bars and
    /// part.RemovedDuplicates), then sets part.SameAs = "Part N" for parts whose music matches an earlier kept part
    /// (respecting CopiesToKeep/Keep).
    /// </summary>
    public static void RemoveAfterSplitting(
        IList<PartPlan> parts, SongAnalysis analysis, MatchSettings match, DuplicateSettings duplicates, bool insideParts = true)
    {
        var matcher = MatcherFor(analysis, match);
        if (insideParts)
        {
            RemoveInsideParts(parts, analysis, matcher, duplicates);
        }

        MarkSameParts(parts, analysis, matcher, duplicates);
    }

    private static void RemoveInsideParts(
        IList<PartPlan> parts, SongAnalysis analysis, PatternMatcher matcher, DuplicateSettings duplicates)
    {
        foreach (var part in parts)
        {
            var result = RemoveRepeats(part.Bars, analysis, matcher, duplicates);
            part.Bars = result.KeptBars;
            part.RemovedDuplicates.AddRange(result.Removed);
        }
    }

    private static RemovalResult RemoveRepeats(
        IReadOnlyList<int> bars, SongAnalysis analysis, PatternMatcher matcher, DuplicateSettings duplicates)
    {
        bool earlierCopyIsKept = duplicates.Keep == KeepWhichCopies.First;
        var groups = new RepeatScanner(bars, analysis, matcher, earlierCopyIsKept).FindRepeatGroups();
        var leftOut = new bool[bars.Count];
        var removed = new List<(int Position, RemovedRepeat Repeat)>();
        foreach (var group in groups)
        {
            AddLeftOutCopies(group, bars, analysis, duplicates, leftOut, removed);
        }

        var result = new RemovalResult();
        for (int position = 0; position < bars.Count; position++)
        {
            if (!leftOut[position])
            {
                result.KeptBars.Add(bars[position]);
            }
        }

        result.Removed = removed.OrderBy(copy => copy.Position).Select(copy => copy.Repeat).ToList();
        return result;
    }

    private static void AddLeftOutCopies(
        RepeatGroup group,
        IReadOnlyList<int> bars,
        SongAnalysis analysis,
        DuplicateSettings duplicates,
        bool[] leftOut,
        List<(int Position, RemovedRepeat Repeat)> removed)
    {
        var copiesLeftOut = ChooseCopiesToLeaveOut(group.Starts.Count, duplicates);
        int firstKeptStart = group.Starts[Array.IndexOf(copiesLeftOut, false)];
        var keptBars = bars.Skip(firstKeptStart).Take(group.Length).ToList();
        string patternId = FindGroupPatternId(group, bars, analysis);
        for (int copy = 0; copy < group.Starts.Count; copy++)
        {
            if (!copiesLeftOut[copy])
            {
                continue;
            }

            int start = group.Starts[copy];
            Array.Fill(leftOut, true, start, group.Length);
            var copyBars = bars.Skip(start).Take(group.Length).ToList();
            removed.Add((start, new RemovedRepeat(copyBars, keptBars, patternId)));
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

    /// <summary>The Pattern ID when the song's Pattern list has this block; otherwise "".</summary>
    private static string FindGroupPatternId(RepeatGroup group, IReadOnlyList<int> bars, SongAnalysis analysis)
    {
        foreach (int start in group.Starts)
        {
            string? patternId = FindPatternId(bars, start, group.Length, analysis.Patterns);
            if (patternId != null)
            {
                return patternId;
            }
        }

        return "";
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

    /// <summary>
    /// Numbers only the parts that stay (1, 2, 3 ...), so the numbers match the written files and have no gaps. A part
    /// left out as a copy gets no number (0) and keeps pointing to the part it repeats, under that part's new number.
    /// </summary>
    public static void NumberWrittenParts(IList<PartPlan> parts)
    {
        var newNumbers = new Dictionary<int, int>();
        foreach (var part in parts.Where(part => !part.IsDropped))
        {
            newNumbers[part.PartNumber] = newNumbers.Count + 1;
        }

        foreach (var part in parts)
        {
            if (!part.IsDropped)
            {
                part.PartNumber = newNumbers[part.PartNumber];
                continue;
            }

            int keptNumber = int.Parse(part.SameAs[PartNamePrefix.Length..], CultureInfo.InvariantCulture);
            part.SameAs = PartNamePrefix + newNumbers[keptNumber];
            part.PartNumber = 0;
        }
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
