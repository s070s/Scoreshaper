using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Duplicates;

namespace GuitarProWizard.Core.Splitting;

/// <summary>One output piece: an ordered list of source bars (0-based) plus what the report shows about it.</summary>
public sealed class PartPlan
{
    /// <summary>1-based, in output order.</summary>
    public int PartNumber { get; set; }

    /// <summary>Source bar indexes (0-based) in output order.</summary>
    public List<int> Bars { get; set; } = [];

    /// <summary>The song's own markers active in the part ("Intro + Verse" across sections); "" when there is none.</summary>
    public string SectionName { get; set; } = "";

    public BoundaryReason StartReason { get; set; }

    /// <summary>True when the part starts with the song's short first bar (pickup), counted together with the next bar.</summary>
    public bool StartsWithPickup { get; set; }

    /// <summary>Pattern IDs that start inside this part, or the one that covers its first bar; first = main Pattern ({pattern}).</summary>
    public List<string> PatternIds { get; set; } = [];

    /// <summary>"Part 2" when this part matches an earlier part and is dropped by duplicate removal.</summary>
    public string SameAs { get; set; } = "";

    public bool IsDropped => SameAs.Length > 0;

    /// <summary>The part's instrument families and music, for finding the same part in other songs ("" when not used).</summary>
    public string InstrumentKey { get; set; } = "";

    public string MusicKey { get; set; } = "";

    /// <summary>Repeats left out of this part.</summary>
    public List<RemovedRepeat> RemovedDuplicates { get; set; } = [];

    public List<string> Warnings { get; set; } = [];
}

public sealed class SplitResult
{
    public List<PartPlan> Parts { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}
