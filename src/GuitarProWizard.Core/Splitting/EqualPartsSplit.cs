using GuitarProWizard.Core.Analysis;

namespace GuitarProWizard.Core.Splitting;

/// <summary>N parts with near-equal bar counts, then snap each cut to a nearby section/repeat boundary.</summary>
public sealed class EqualPartsSplit : ISplitMethod
{
    public List<PartDraft> FindParts(SplitContext context)
    {
        var bars = context.KeptBars;
        int partCount = Math.Clamp(context.Settings.NumberOfParts, 1, Math.Max(1, bars.Count));
        var cuts = new List<Cut>();
        for (int partIndex = 1; partIndex < partCount; partIndex++)
        {
            // Rounded so the extra bars spread over the parts instead of piling up at the end.
            int position = (int)Math.Round(partIndex * bars.Count / (double)partCount, MidpointRounding.AwayFromZero);
            cuts.Add(new Cut(position, BoundaryReason.EqualParts));
        }

        return SplitRules.PartsFromCuts(bars, SplitRules.Snap(context, bars, cuts));
    }
}
