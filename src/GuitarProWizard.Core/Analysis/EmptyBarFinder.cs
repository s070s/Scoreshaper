using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Analysis;

/// <summary>result[i] = bar i is empty in every track of the music.</summary>
public static class EmptyBarFinder
{
    public static bool[] Find(SongMusic music)
    {
        var emptyBars = new bool[music.BarCount];
        for (int barIndex = 0; barIndex < music.BarCount; barIndex++)
        {
            emptyBars[barIndex] = music.IsBarEmpty(barIndex);
        }

        return emptyBars;
    }
}
