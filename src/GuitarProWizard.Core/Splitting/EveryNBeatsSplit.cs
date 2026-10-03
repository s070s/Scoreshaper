using GuitarProWizard.Core.Analysis;

namespace GuitarProWizard.Core.Splitting;

/// <summary>
/// Every N beats: the song was already cut into short bars of N beats (see Building.BeatChunker), so each of those
/// bars is one part.
/// </summary>
public sealed class EveryNBeatsSplit : ISplitMethod
{
    public List<PartDraft> FindParts(SplitContext context) =>
        context.KeptBars.Select(bar => new PartDraft([bar], BoundaryReason.EveryN)).ToList();
}
