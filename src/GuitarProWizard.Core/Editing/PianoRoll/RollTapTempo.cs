namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Tap tempo (FR-M23): each tap is a time in milliseconds; the tempo is worked out from the gaps between the last few taps. A pause longer than
/// <see cref="ForgetAfterMilliseconds"/> starts a new count. The clock is given by the caller, so the rule is the same in a test and in the app.
/// </summary>
public sealed class RollTapTempo
{
    public const double ForgetAfterMilliseconds = 2000;

    private const int MostTaps = 8;
    private const double MillisecondsPerMinute = 60000;
    private const int Decimals = 1;

    private readonly List<double> taps = [];

    public int TapCount => taps.Count;

    /// <summary>A tap at the time; returns the tempo in beats per minute, or null for the first tap of a count (one tap has no gap). The tempo stays inside what a bar may have.</summary>
    public double? Tap(double nowMilliseconds)
    {
        bool isNewCount = taps.Count > 0 && (nowMilliseconds - taps[^1] > ForgetAfterMilliseconds || nowMilliseconds <= taps[^1]);
        if (isNewCount)
        {
            taps.Clear();
        }

        taps.Add(nowMilliseconds);
        if (taps.Count > MostTaps)
        {
            taps.RemoveAt(0);
        }

        if (taps.Count < 2)
        {
            return null;
        }

        double averageGap = (taps[^1] - taps[0]) / (taps.Count - 1);
        double tempo = Math.Round(MillisecondsPerMinute / averageGap, Decimals);
        return Math.Clamp(tempo, TempoCommand.LowestTempo, TempoCommand.HighestTempo);
    }

    public void Reset() => taps.Clear();
}
