using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Analysis;

// Contracts for modules A and B. Each owner moves its class into its own file and replaces the body.

/// <summary>OWNER: module A. result[i] = bar i is empty in every track of the music.</summary>
public static class EmptyBarFinder
{
    public static bool[] Find(SongMusic music) => throw new NotImplementedException();
}

/// <summary>OWNER: module A. Repeat blocks from repeat start/end signs (a repeat end without start starts at bar 0 or after the previous block).</summary>
public static class RepeatBlockFinder
{
    public static List<RepeatBlock> Find(IReadOnlyList<BarInfo> bars) => throw new NotImplementedException();
}

/// <summary>
/// OWNER: module A. Spec 5.3. Needs analysis.Bars, EmptyBars, RepeatBlocks, Patterns and Comparer filled in.
/// Returns sections covering every bar 0..BarCount-1 in order, named per 5.3 step 4.
/// </summary>
public static class SectionFinder
{
    public static List<Section> Find(SongAnalysis analysis, SplitSettings split, MatchSettings match) =>
        throw new NotImplementedException();
}

/// <summary>OWNER: module B. Spec 6.1. Implements matching under the match settings.</summary>
public sealed class PatternMatcher : IMusicComparer
{
    public PatternMatcher(SongMusic music, MatchSettings settings)
    {
        Music = music;
        Settings = settings;
    }

    public SongMusic Music { get; }
    public MatchSettings Settings { get; }

    public bool SameMusic(IReadOnlyList<int> barsA, IReadOnlyList<int> barsB) => throw new NotImplementedException();
}

/// <summary>OWNER: module B. Finds all Pattern occurrences (IDs by first appearance). Always runs.</summary>
public static class PatternFinder
{
    public static List<PatternOccurrence> Find(SongMusic music, MatchSettings settings) =>
        throw new NotImplementedException();
}
