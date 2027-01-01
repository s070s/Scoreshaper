using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Some files mark a full first bar as a pickup. A pickup is as long as its music, so a part of instruments that only rest there (one whole-bar rest)
/// would get a first bar of no length. A first bar as long as its time signature is no pickup.
/// </summary>
internal static class FullPickupFixer
{
    public static void Fix(Score score)
    {
        if (score.MasterBars.Count == 0 || !score.MasterBars[0].IsAnacrusis)
        {
            return;
        }

        var masterBar = score.MasterBars[0];
        var beats = score.Tracks.SelectMany(track => track.Staves)
            .SelectMany(staff => staff.Bars[0].Voices)
            .Where(voice => !voice.IsEmpty)
            .SelectMany(voice => voice.Beats)
            .ToList();
        // A whole-bar rest is as long as its bar, so it says nothing about the length of a pickup.
        double music = beats.Where(beat => !beat.IsFullBarRest)
            .GroupBy(beat => beat.Voice)
            .Select(voice => voice.Sum(BarRules.WrittenLength))
            .DefaultIfEmpty(0)
            .Max();
        var wholeBarRests = beats.Where(beat => beat.IsFullBarRest).ToList();
        bool hasOnlyRests = music == 0 && wholeBarRests.Count > 0;
        if (!hasOnlyRests && Math.Round(music) < masterBar.CalculateDuration(respectAnacrusis: false))
        {
            return;
        }

        masterBar.IsAnacrusis = false;
        wholeBarRests.ForEach(rest => rest.UpdateDurations());
        BarLayout.SetStarts(score);
    }
}
