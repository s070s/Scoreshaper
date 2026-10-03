using GuitarProWizard.Core.Splitting;

namespace GuitarProWizard.Core.Validation;

/// <summary>Checks that no bar is lost or duplicated except by duplicate removal or "Leave out empty bars".</summary>
public static class PlanChecker
{
    /// <param name="barCount">Bars in the song.</param>
    /// <param name="parts">Final parts (dropped parts included, since their music lives on in the earlier part).</param>
    /// <param name="removedOnPurpose">Bars left out by duplicate removal.</param>
    /// <param name="emptyInOutputTracks">Bars that may be left out because they are empty in all output tracks.</param>
    public static string Check(int barCount, IReadOnlyList<PartPlan> parts, ISet<int> removedOnPurpose, bool[] emptyInOutputTracks)
    {
        var used = new HashSet<int>();
        foreach (var part in parts)
        {
            foreach (int bar in part.Bars)
            {
                if (!used.Add(bar))
                {
                    return $"Bar {bar + 1} would be written twice (part {part.PartNumber}).";
                }
            }
        }

        for (int bar = 0; bar < barCount; bar++)
        {
            bool accountedFor = used.Contains(bar) || removedOnPurpose.Contains(bar) || emptyInOutputTracks[bar];
            if (!accountedFor)
            {
                return $"Bar {bar + 1} would be lost (it has music but is in no part).";
            }
        }

        return "";
    }
}
