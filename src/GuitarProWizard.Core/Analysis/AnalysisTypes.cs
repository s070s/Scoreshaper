using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Analysis;

/// <summary>Bars from a repeat start to its repeat end (0-based, inclusive), including alternate endings.</summary>
public sealed record RepeatBlock(int StartBar, int EndBar, int RepeatCount)
{
    public int BarCount => EndBar - StartBar + 1;

    public bool Contains(int barIndex) => barIndex >= StartBar && barIndex <= EndBar;
}

/// <summary>Why a part or section boundary was chosen (shown in preview and report).</summary>
public enum BoundaryReason { SongStart, Marker, Repeat, Music, EveryN, EmptyBars, Maximum, EqualParts }

/// <summary>The plain words the results and report show for each boundary reason.</summary>
public static class BoundaryReasonNames
{
    public static string Of(BoundaryReason reason) => reason switch
    {
        BoundaryReason.SongStart => "Song start",
        BoundaryReason.Marker => "Section marker",
        BoundaryReason.Repeat => "Repeat sign",
        BoundaryReason.Music => "Change in the music",
        BoundaryReason.EveryN => "Bar count",
        BoundaryReason.EmptyBars => "Empty bars",
        BoundaryReason.Maximum => "Longest part",
        BoundaryReason.EqualParts => "Equal parts",
        _ => reason.ToString(),
    };
}

/// <summary>Named stretch of a song (0-based, inclusive source bars).</summary>
public sealed record Section(int StartBar, int EndBar, string Name, BoundaryReason Reason, bool IsNamelessMark = false);

/// <summary>
/// One place where a Pattern occurs. IDs "P1", "P2"… by first appearance.
/// TrackIndex = -1 when the block is compared over all analysis tracks together; otherwise the score track index
/// (used with "Same music on different tracks counts as the same"). Shift = semitones from the first copy.
/// </summary>
public sealed record PatternOccurrence(string PatternId, int StartBar, int BarCount, int TrackIndex, int Shift);

/// <summary>Answers "is this the same music?" under the current match settings. Implemented by PatternMatcher.</summary>
public interface IMusicComparer
{
    /// <summary>Bar lists hold source bar indexes; lists of different length never match.</summary>
    bool SameMusic(IReadOnlyList<int> barsA, IReadOnlyList<int> barsB);
}

/// <summary>Everything found about one song before splitting.</summary>
public sealed class SongAnalysis
{
    public required IReadOnlyList<BarInfo> Bars { get; init; }
    public int BarCount => Bars.Count;

    /// <summary>Music of the analysis tracks (drives sections, empty bars, Patterns, matching, removal).</summary>
    public required SongMusic AnalysisMusic { get; init; }

    /// <summary>Music of the output tracks (drives "Trim empty bars").</summary>
    public required SongMusic OutputMusic { get; init; }

    /// <summary>Empty in the analysis tracks (used by "By empty bars" and section finding).</summary>
    public bool[] EmptyBars { get; set; } = [];

    /// <summary>Empty in all output tracks (used by "Trim empty bars").</summary>
    public bool[] EmptyInOutputTracks { get; set; } = [];

    public List<RepeatBlock> RepeatBlocks { get; set; } = [];
    public List<Section> Sections { get; set; } = [];
    public List<PatternOccurrence> Patterns { get; set; } = [];
    public required IMusicComparer Comparer { get; set; }
}
