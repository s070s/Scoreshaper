namespace GuitarProWizard.Core.Analysis;

/// <summary>Rules shared by section finding and part cutting.</summary>
public static class CutRules
{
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
