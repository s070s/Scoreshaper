using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab keeps a double line in two places: MusicXML files fill only the bar of each staff, and its Guitar Pro writer reads only the flag of the
/// song's bar. An opened song gets the flag, so a save keeps the line. Not on the last bar, which always ends with the final line.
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
    }
}
