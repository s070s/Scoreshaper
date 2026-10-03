using GuitarProWizard.Core.Analysis;

namespace GuitarProWizard.Core.Splitting;

/// <summary>Each repeat block is a part; bars between repeat blocks form parts.</summary>
public sealed class ByRepeatsSplit : ISplitMethod
{
    public List<PartDraft> FindParts(SplitContext context)
    {
        var bars = context.KeptBars;
        var cuts = new List<Cut>();
        for (int position = 1; position < bars.Count; position++)
        {
            if (context.Boundaries.StartsRepeatBoundary(bars[position - 1], bars[position]))
            {
                cuts.Add(new Cut(position, BoundaryReason.Repeat));
            }
        }

        return SplitRules.PartsFromCuts(bars, cuts);
    }
}
