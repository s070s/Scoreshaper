using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A .gp5 file keeps the beam groups of each new time signature, which alphaTab passes over, so 7/8 written as 2+2+3 was beamed 4+3. Groups that fill the bar and
/// differ from the usual ones are given to the bar. Once a bar has its own, a later new time signature with the usual ones says so, else the old groups would run on.
/// </summary>
internal static class OldBeamGroupFixer
{
    private const int Eighth = 8;

    public static void Fix(Score score, OldFileSong song)
    {
        bool hasOwnGroups = false;
        foreach (var (masterBar, groups) in score.MasterBars.Zip(song.BeamGroups).Where(pair => pair.Second.Length > 0))
        {
            var sizes = groups.Where(size => size > 0).Select(size => (double)size).ToList();
            bool fillsTheBar = sizes.Sum() * (int)masterBar.TimeSignatureDenominator == (int)masterBar.TimeSignatureNumerator * Eighth;
            if (fillsTheBar && !sizes.SequenceEqual(UsualEighths(masterBar)))
            {
                masterBar.BeamingRules = RulesOf(sizes);
                hasOwnGroups = true;
            }
            else if (hasOwnGroups)
            {
                masterBar.BeamingRules = BeamGroups.Standard(masterBar);
            }
        }

        if (hasOwnGroups)
        {
            PassTheGroupsOn(score);
        }
    }

    private static List<double> UsualEighths(MasterBar masterBar)
    {
        int unit = Math.Max((int)masterBar.TimeSignatureDenominator, Eighth);
        var usual = BeamGroups.Standard(masterBar).Groups.Get((Duration)unit)!;
        return usual.Select(size => size * Eighth / unit).ToList();
    }

    private static BeamingRules RulesOf(List<double> sizes)
    {
        var rules = new BeamingRules();
        rules.Groups.Set(Duration.Eighth, [.. sizes]);
        return rules;
    }

    // As alphaTab does when it finishes a song, for the master bars alone: a bar without groups of its own takes those before it.
    private static void PassTheGroupsOn(Score score)
    {
        var inForce = new AlphaTab.Collections.Map<string, object?>();
        foreach (var masterBar in score.MasterBars)
        {
            double start = masterBar.Start;
            masterBar.Finish(inForce);
            masterBar.Start = start;
        }
    }
}
