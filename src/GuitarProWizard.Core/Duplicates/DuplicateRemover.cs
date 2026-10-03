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
    /// <summary>
    /// "In the whole song" (or inside one part): scan left to right; at each bar take the longest block
    /// (max → min Pattern length) matching an earlier non-overlapping block; keep the chosen copies
    /// (CopiesToKeep, First/Last) of each Pattern; a repeat block is removed only as a whole.
    /// </summary>
    public static RemovalResult RemoveRepeats(
        IReadOnlyList<int> bars, SongAnalysis analysis, MatchSettings match, DuplicateSettings duplicates) =>
        throw new NotImplementedException();

    /// <summary>
    /// "After splitting": removes repeats inside each part (updates part.Bars and part.RemovedDuplicates), then sets
    /// part.SameAs = "Part N" for parts whose music matches an earlier kept part (respecting CopiesToKeep/Keep).
    /// </summary>
    public static void RemoveAfterSplitting(
        IList<PartPlan> parts, SongAnalysis analysis, MatchSettings match, DuplicateSettings duplicates) =>
        throw new NotImplementedException();
}
