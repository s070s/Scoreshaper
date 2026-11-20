using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// Turns ticked tracks into a track rule and back, so the tick boxes of the Tracks page and the typed rule stay in step.
/// The rule from ticked tracks is written with track numbers ("#1, #3-4"), which TrackRule reads like any typed rule.
/// </summary>
public static class TrackRuleBuilder
{
    private const string AllText = "All";
    private const string Separator = ", ";

    /// <summary>"All" when every track is ticked, "" when none is, otherwise track numbers with runs written as "#2-4".</summary>
    public static string FromTicked(IReadOnlyList<bool> ticked)
    {
        if (ticked.Count > 0 && ticked.All(isTicked => isTicked))
        {
            return AllText;
        }

        var parts = new List<string>();
        int index = 0;
        while (index < ticked.Count)
        {
            if (!ticked[index])
            {
                index++;
                continue;
            }

            int last = index;
            while (last + 1 < ticked.Count && ticked[last + 1])
            {
                last++;
            }

            // Track numbers start at 1.
            parts.Add(last == index ? $"#{index + 1}" : $"#{index + 1}-{last + 1}");
            index = last + 1;
        }

        return string.Join(Separator, parts);
    }

    /// <summary>
    /// Which tracks of the score the typed rule takes (true = ticked); null when the text is not a valid rule, so the boxes
    /// keep their last state until the text is fixed.
    /// </summary>
    public static IReadOnlyList<bool>? TickedBy(string? ruleText, Score score)
    {
        if (!TrackRule.TryParse(ruleText, out TrackRule rule, out _))
        {
            return null;
        }

        var selected = rule.Select(score).ToHashSet();
        return Enumerable.Range(0, score.Tracks.Count).Select(selected.Contains).ToList();
    }
}
