namespace GuitarProWizard.Core.Splitting;

/// <summary>One part per section (analysis.Sections).</summary>
public sealed class BySectionsSplit : ISplitMethod
{
    public List<PartDraft> FindParts(SplitContext context)
    {
        var bars = context.KeptBars;
        var cuts = new List<Cut>();
        for (int position = 1; position < bars.Count; position++)
        {
            if (context.Boundaries.StartsSection(bars[position - 1], bars[position]))
            {
                cuts.Add(new Cut(position, context.Boundaries.SectionReason(bars[position])));
            }
        }

        return SplitRules.PartsFromCuts(bars, cuts);
    }
}
