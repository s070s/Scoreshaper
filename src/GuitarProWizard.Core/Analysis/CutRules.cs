namespace GuitarProWizard.Core.Analysis;

/// <summary>Rules shared by section finding and part cutting.</summary>
public static class CutRules
{
    /// <summary>Phrases usually come in 4-bar groups, so a cut every 4 bars is the fallback boundary.</summary>
    public const int GridBars = 4;

    /// <summary>
    /// 1 when the given bar is the song's pickup bar (anacrusis), else 0: counting bars in groups (every N bars, the 4-bar
    /// grid) starts after the pickup, so parts begin on the first full bar of a phrase.
    /// </summary>
    public static int PickupOffset(SongAnalysis analysis, int firstBar) =>
        firstBar < analysis.Bars.Count && analysis.Bars[firstBar].IsAnacrusis ? 1 : 0;

    /// <summary>True when the length can be cut into parts that are each between the shortest and the longest.</summary>
    public static bool CanBeCut(int length, int minimum, int maximum) => (length + maximum - 1) / maximum <= length / minimum;

    /// <summary>
    /// Where to cut a stretch that has no good boundary: the length that splits it into equal pieces no longer than the
    /// maximum, so no piece ends up shorter than the minimum when that can be avoided (15 bars, 5-7 → 5, 5, 5).
    /// </summary>
    public static int EvenCutLength(int length, int minimum, int maximum)
    {
        int pieces = (length + maximum - 1) / maximum;
        int evenLength = (length + pieces - 1) / pieces;
        return Math.Clamp(evenLength, minimum, maximum);
    }
}
