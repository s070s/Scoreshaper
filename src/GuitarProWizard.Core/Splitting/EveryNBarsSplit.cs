using GuitarProWizard.Core.Analysis;

namespace GuitarProWizard.Core.Splitting;

/// <summary>Cut exactly every N bars; a short first bar (pickup) is counted together with the next bar.</summary>
public sealed class EveryNBarsSplit : ISplitMethod
{
    public List<PartDraft> FindParts(SplitContext context)
    {
        var bars = context.KeptBars;
        int barsPerPart = Math.Max(1, context.Settings.BarsPerPart);
        var cuts = new List<Cut>();
        int firstCut = bars.Count == 0 ? barsPerPart : barsPerPart + CutRules.PickupOffset(context.Analysis, bars[0]);
        for (int position = firstCut; position < bars.Count; position += barsPerPart)
        {
            cuts.Add(new Cut(position, BoundaryReason.EveryN));
        }

        return SplitRules.PartsFromCuts(bars, cuts);
    }
}
