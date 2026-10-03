using GuitarProWizard.Core.Analysis;

namespace GuitarProWizard.Core.Splitting;

/// <summary>One part per song.</summary>
public sealed class WholeSongSplit : ISplitMethod
{
    public List<PartDraft> FindParts(SplitContext context)
    {
        if (context.KeptBars.Count == 0)
        {
            return [];
        }

        return [new PartDraft([.. context.KeptBars], BoundaryReason.SongStart)];
    }
}
