using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Analysis;

// Contracts for modules A and B. Each owner moves its class into its own file and replaces the body.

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
