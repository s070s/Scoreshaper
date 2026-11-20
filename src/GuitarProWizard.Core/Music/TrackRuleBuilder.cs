using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// Turns ticked tracks into a track rule and back, so the tick boxes of the Tracks page and the typed rule stay in step.
/// The rule from ticked tracks is written with the track names in quotes ("Lead Guitar", "Bass"), so it applies by name to
/// every song; when names cannot say exactly the ticked tracks it falls back to track numbers ("#1, #3-4").
/// </summary>
public static class TrackRuleBuilder
{
    private const string AllText = "All";
    private const string Separator = ", ";
    private const char Quote = '"';

    /// <summary>
    /// "All" when every track is ticked, null when none is (an empty rule would mean every track), otherwise the names in quotes
    /// when they pick exactly the ticked tracks, else track numbers with runs written as "#2-4".
    /// </summary>
    public static string? FromTicked(IReadOnlyList<bool> ticked, IReadOnlyList<string> trackNames)
    {
        if (!ticked.Contains(true))
        {
            return null;
        }

        if (ticked.All(isTicked => isTicked))
        {
            return AllText;
        }

        return ByNames(ticked, trackNames) ?? ByNumbers(ticked);
    }

    /// <summary>The names of the ticked tracks, or null when a name cannot be written in quotes or would also pick a track that is not ticked.</summary>
    private static string? ByNames(IReadOnlyList<bool> ticked, IReadOnlyList<string> trackNames)
    {
        var names = new List<string>();
        for (int index = 0; index < ticked.Count; index++)
        {
            if (!ticked[index])
            {
                continue;
            }

            string name = trackNames[index].Trim();
            bool canBeQuoted = name.Length > 0 && !name.Contains(Quote) && !name.Contains(',');
            if (!canBeQuoted)
            {
                return null;
            }

            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                names.Add(name);
            }
        }

        // A quoted name matches every track whose name contains it, so the names must pick exactly the ticked tracks.
        for (int index = 0; index < ticked.Count; index++)
        {
            bool picked = names.Any(name => trackNames[index].Contains(name, StringComparison.OrdinalIgnoreCase));
            if (picked != ticked[index])
            {
                return null;
            }
        }

        return string.Join(Separator, names.Select(name => $"{Quote}{name}{Quote}"));
    }

    private static string ByNumbers(IReadOnlyList<bool> ticked)
    {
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
