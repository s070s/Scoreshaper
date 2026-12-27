using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab keeps a double line in two places: MusicXML files fill only the bar of each staff, and its Guitar Pro writer reads only the flag of the
/// song's bar. An opened song gets the flag, so a save keeps the line. Not on the last bar, which always ends with the final line.
/// Afterwards the line of each staff's bar says nothing of its own, because it would be drawn before a repeat end and the final line.
/// </summary>
internal static class DoubleBarFixer
{
    public static void Fix(Score score)
    {
        if (score.Tracks.Count == 0 || score.Tracks[0].Staves.Count == 0)
        {
            return;
        }

        var bars = score.Tracks[0].Staves[0].Bars;
        for (int index = 0; index < bars.Count - 1; index++)
        {
            bool isDouble = bars[index].BarLineRight == BarLineStyle.LightLight || bars[index + 1].BarLineLeft == BarLineStyle.LightLight;
            if (isDouble)
            {
                SetBarlineCommand.SetDouble(score.MasterBars[index], true);
            }
        }

        LetTheFlagDraw(score);
    }

    // alphaTab draws the flag as a double line itself, after it has looked for a repeat end and the end of the song. A bar in free time stays.
    private static void LetTheFlagDraw(Score score)
    {
        var doubleBars = score.MasterBars.Where(masterBar => SetBarlineCommand.IsDouble(masterBar) && !masterBar.IsFreeTime);
        foreach (int index in doubleBars.Select(masterBar => (int)masterBar.Index))
        {
            var bars = score.Tracks.SelectMany(track => track.Staves).Select(staff => staff.Bars[index]);
            foreach (var bar in bars.Where(bar => bar.BarLineRight == BarLineStyle.LightLight))
            {
                bar.BarLineRight = BarLineStyle.Automatic;
            }
        }
    }
}
