using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// MusicXML and Capella mark short bars anywhere in a song as pickups, but a Guitar Pro file keeps that mark for the first bar only. A later one gets the
/// time signature of its length, or it would be saved as a full bar with silence after its notes.
/// </summary>
internal static class LaterPickupFixer
{
    private static readonly ConditionalWeakTable<Score, List<string>> FullBars = new();

    public static void Fix(Score score)
    {
        var pickups = score.MasterBars.Skip(1).Where(masterBar => masterBar.IsAnacrusis).ToList();
        if (pickups.Count == 0)
        {
            return;
        }

        foreach (var masterBar in pickups)
        {
            GiveRealLength(score, masterBar);
        }

        // alphaTab counts where a bar starts when the bar is added, so the later starts are counted again.
        BarLayout.SetStarts(score);
    }

    /// <summary>The sentences about the bars that had to become full bars.</summary>
    public static IReadOnlyList<string> WarningsFor(Score score) => FullBars.TryGetValue(score, out var warnings) ? warnings : [];

    private static void GiveRealLength(Score score, MasterBar masterBar)
    {
        // Read while the bar is still marked: that is when its length is that of its notes.
        int length = (int)Math.Round(BarRules.LengthOf(masterBar));
        masterBar.IsAnacrusis = false;
        if (length == (int)masterBar.CalculateDuration())
        {
            return;
        }

        var signature = BeatChunker.TimeSignatureFor(length, (int)masterBar.TimeSignatureDenominator);
        if (signature is null)
        {
            FullBars.GetOrCreateValue(score).Add(
                $"Bar {masterBar.Index + 1} is shorter than its time signature and no time signature can show its length, so it is a full bar.");
            return;
        }

        SetSignature(masterBar, signature.Value);
    }

    /// <summary>A time signature of the bar's own, with the beaming that goes with it.</summary>
    internal static void SetSignature(MasterBar masterBar, (int Numerator, int Denominator) signature)
    {
        masterBar.TimeSignatureNumerator = signature.Numerator;
        masterBar.TimeSignatureDenominator = signature.Denominator;
        masterBar.TimeSignatureCommon = false;
        masterBar.BeamingRules = null;
    }
}
