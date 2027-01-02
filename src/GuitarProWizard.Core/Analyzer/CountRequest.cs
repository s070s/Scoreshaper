namespace GuitarProWizard.Core.Analyzer;

/// <summary>How the numbers of a rule are put together into steps.</summary>
public enum CountGrouping
{
    /// <summary>Every value by itself.</summary>
    None,
    Tempo5,
    Tempo10,
    Tempo20,

    /// <summary>Loudness by its written mark, ppp to fff.</summary>
    LoudnessMark,

    /// <summary>A length by the nearest note value, dots and triplets included.</summary>
    NoteValue,
}

/// <summary>One column of a count: a property of the note itself (0), of the note before it (-1) or of the one after it (1) in the same track.</summary>
public sealed record CountRule(NoteProperty Property, int NoteOffset = 0, CountGrouping Grouping = CountGrouping.None);

public enum CountTest
{
    OneOf,
    NotOneOf,

    /// <summary>From the first to the second value, both included.</summary>
    Between,
    NotBetween,
}

/// <summary>"Only where" the property passes the test. A note without that value passes no test.</summary>
public sealed record CountFilter(NoteProperty Property, CountTest Test, IReadOnlyList<int> Values, int NoteOffset = 0);

/// <summary>The bars (as written, from 0, both included) and tracks that are counted; null = all of them.</summary>
public sealed record CountScope(int? FirstBar = null, int? LastBar = null, IReadOnlyList<int>? Tracks = null)
{
    public static CountScope WholeSong { get; } = new();

    public bool HoldsBar(int bar) => bar >= (FirstBar ?? 0) && bar <= (LastBar ?? int.MaxValue);

    public bool HoldsTrack(int track) => Tracks is null || Tracks.Contains(track);
}

public enum CountBy
{
    Notes,
    SoundingTime,
}

/// <summary>What is counted: one to three rules together, over the notes that pass every filter.</summary>
public sealed record CountRequest(IReadOnlyList<CountRule> Rules)
{
    public const int MostRules = 3;

    public IReadOnlyList<CountFilter> Filters { get; init; } = [];

    public CountScope Scope { get; init; } = CountScope.WholeSong;

    public CountBy By { get; init; } = CountBy.Notes;
}
