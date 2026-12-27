using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Splitting;

/// <summary>One split method from spec 5.1. Returns the parts before the shared rules run.</summary>
public interface ISplitMethod
{
    List<PartDraft> FindParts(SplitContext context);
}

/// <summary>A part while splitting: its source bars and why it starts where it does.</summary>
public sealed class PartDraft
{
    public PartDraft(List<int> bars, BoundaryReason startReason)
    {
        Bars = bars;
        StartReason = startReason;
    }

    public List<int> Bars { get; }
    public BoundaryReason StartReason { get; set; }

    /// <summary>True when "At empty bars" left bars of the song out between the part before and this one.</summary>
    public bool FollowsLeftOutBars { get; set; }
}

/// <summary>A cut before bars[Position] of a bar list.</summary>
public readonly record struct Cut(int Position, BoundaryReason Reason);

/// <summary>Everything a split method needs.</summary>
public sealed class SplitContext
{
    public required SongAnalysis Analysis { get; init; }
    public required SplitSettings Settings { get; init; }

    /// <summary>Bars given to the splitter (before "Trim empty bars").</summary>
    public required IReadOnlyList<int> AllBars { get; init; }

    /// <summary>Bars that go to the output (after "Trim empty bars").</summary>
    public required IReadOnlyList<int> KeptBars { get; init; }

    public required SplitBoundaries Boundaries { get; init; }
}
