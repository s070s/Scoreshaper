using GuitarProWizard.Core.Analysis;

namespace GuitarProWizard.Core.Splitting;

/// <summary>Cut every N bars, then snap each cut to a nearby section/repeat boundary.</summary>
public sealed class EveryNBarsSplit : ISplitMethod
{
    public List<PartDraft> FindParts(SplitContext context)
    {
        var bars = context.KeptBars;
        int barsPerPart = Math.Max(1, context.Settings.BarsPerPart);
        var cuts = new List<Cut>();
        for (int position = barsPerPart; position < bars.Count; position += barsPerPart)
        {
            cuts.Add(new Cut(position, BoundaryReason.EveryN));
        }

        return SplitRules.PartsFromCuts(bars, SplitRules.Snap(context, bars, cuts));
    }
}
