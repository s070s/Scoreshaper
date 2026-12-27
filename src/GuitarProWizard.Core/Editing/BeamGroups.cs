using System.Reflection;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The beam groups a Guitar Pro 7 or 8 song keeps with its bars (6/8: eighths 3,3). A bar without its own groups uses those of an earlier bar, and they belong to that
/// bar's time signature, so every command that changes a time signature or adds a bar gives the bars it touches their own. A song without groups gets none.
/// A command keeps the old objects: its Undo puts them back, and the saved file is as before.
/// </summary>
internal static class BeamGroups
{
    // alphaTab's groups in force at a bar, its own or the ones it got from an earlier bar; alphaTab only reads them when a file is opened.
    private static readonly PropertyInfo? ActualRules = typeof(MasterBar).GetProperty("ActualBeamingRules", BindingFlags.Instance | BindingFlags.NonPublic);

    private sealed record Kept(MasterBar Bar, BeamingRules? Own, BeamingRules? InForce);

    /// <summary>The groups in force at the bar; null when it has none.</summary>
    public static BeamingRules? InForce(MasterBar masterBar) => ActualRules?.GetValue(masterBar) as BeamingRules;

    /// <summary>
    /// The <paramref name="changed"/> bars (in song order) have their new time signatures: each that had groups gets the standard ones of its signature, and the bar
    /// after them keeps its own old ones. Returns what takes this back.
    /// </summary>
    public static Action Give(Score score, IReadOnlyList<MasterBar> changed)
    {
        var next = score.MasterBars.ElementAtOrDefault(score.MasterBars.IndexOf(changed[^1]) + 1);
        List<MasterBar> touched = next is null ? [.. changed] : [.. changed, next];
        var kept = touched.Select(Keep).ToList();
        if (next is not null)
        {
            KeepOwn(next);
        }

        foreach (var masterBar in changed.Where(masterBar => InForce(masterBar) is not null))
        {
            Set(masterBar, Standard(masterBar));
        }

        return () => kept.ForEach(PutBack);
    }

    /// <summary>
    /// The bar <paramref name="to"/> is a copy of <paramref name="from"/> or was made after it: it gets the same groups, or the standard ones when its time signature
    /// is another. Nothing when <paramref name="from"/> has none.
    /// </summary>
    public static void Copy(MasterBar from, MasterBar to)
    {
        if (InForce(from) is not { } rules)
        {
            return;
        }

        bool isSameSignature = from.TimeSignatureNumerator == to.TimeSignatureNumerator && from.TimeSignatureDenominator == to.TimeSignatureDenominator;
        Set(to, isSameSignature ? CopyOf(rules) : Standard(to));
    }

    /// <summary>
    /// Music goes in before the bar: a bar that used the groups of an earlier one gets them as its own, so it keeps them when the file is opened again.
    /// Returns what takes this back.
    /// </summary>
    public static Action KeepOwnOf(MasterBar masterBar)
    {
        var kept = Keep(masterBar);
        KeepOwn(masterBar);
        return () => PutBack(kept);
    }

    /// <summary>
    /// Every bar that uses the groups of an earlier one gets them as its own, so it keeps them when it is moved into another song or
    /// cut. For a song that was just finished as a whole; the next finish takes the doubles off again.
    /// </summary>
    public static void KeepOwnOnEveryBar(Score score)
    {
        foreach (var masterBar in score.MasterBars)
        {
            KeepOwn(masterBar);
        }
    }

    private static void KeepOwn(MasterBar masterBar)
    {
        if (masterBar.BeamingRules is null && InForce(masterBar) is { } rules)
        {
            Set(masterBar, CopyOf(rules));
        }
    }

    private static Kept Keep(MasterBar masterBar) => new(masterBar, masterBar.BeamingRules, InForce(masterBar));

    private static void PutBack(Kept kept)
    {
        kept.Bar.BeamingRules = kept.Own;
        ActualRules?.SetValue(kept.Bar, kept.InForce);
    }

    // Only for a bar that is given its own groups: finishing any other bar by itself would empty the groups in force.
    private static void Set(MasterBar masterBar, BeamingRules rules)
    {
        masterBar.BeamingRules = rules;
        // Finishing also works out where the bar starts, from links that may be old here; the command links the bars itself.
        double start = masterBar.Start;
        masterBar.Finish(new AlphaTab.Collections.Map<string, object?>());
        masterBar.Start = start;
    }

    private static BeamingRules CopyOf(BeamingRules rules)
    {
        var copy = new BeamingRules();
        foreach (var duration in Enum.GetValues<Duration>().Where(rules.Groups.Has))
        {
            copy.Groups.Set(duration, [.. rules.Groups.Get(duration)!]);
        }

        return copy;
    }

    /// <summary>
    /// The usual groups: the quarter meters in pairs of eighths, 3/8, 6/8, 9/8 and 12/8 in threes, 5/8 as 3+2, 7/8 as 4+3. A signature in shorter notes counts in them.
    /// </summary>
    public static BeamingRules Standard(MasterBar masterBar)
    {
        int denominator = (int)masterBar.TimeSignatureDenominator;
        int unit = Math.Max(denominator, (int)Duration.Eighth);
        var rules = new BeamingRules();
        rules.Groups.Set((Duration)unit, StandardSizes((int)masterBar.TimeSignatureNumerator * unit / denominator, denominator, unit));
        return rules;
    }

    private static List<double> StandardSizes(int count, int denominator, int unit)
    {
        if (denominator == 8 && count is 5 or 7)
        {
            return count == 5 ? [3, 2] : [4, 3];
        }

        // Else threes where they fit a short unit, or the notes of one quarter.
        int size = denominator >= 8 && count % 3 == 0 ? 3 : unit / 4;
        var sizes = Enumerable.Repeat((double)size, count / size).ToList();
        if (count % size > 0)
        {
            sizes.Add(count % size);
        }

        return sizes;
    }
}
