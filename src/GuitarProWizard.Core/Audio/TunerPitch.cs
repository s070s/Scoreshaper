using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Audio;

/// <summary>
/// Finds the pitch of one steady note in a short piece of sound for the Tuner window. It is the YIN method (de Cheveigne and Kawahara, 2002), written out plainly: how much the
/// sound differs from itself shifted by each distance, the first clear dip of that difference, and a curve through the dip for a position between two whole steps.
/// </summary>
public static class TunerPitch
{
    /// <summary>The lowest pitch it looks for: under the low E (20.6 Hz) of the lowest basses.</summary>
    public const double LowestHertz = 20;

    /// <summary>The highest pitch it looks for: above the 24th fret of the top guitar string (1319 Hz) would only find harmonics.</summary>
    public const double HighestHertz = 1200;

    // A dip of the normalised difference below this is a period; the paper's 0.1 to 0.15 range, the higher end because a plucked string's sound has a little noise.
    private const double ClearDip = 0.15;

    // Sound quieter than this (root mean square, full scale 1) is room noise, not a note.
    internal const double QuietLevel = 0.003;

    /// <summary>How many samples <see cref="Find"/> needs: twice the longest period it looks for, so even the lowest note is seen through at least one full period.</summary>
    public static int FrameLength(int sampleRate) => 2 * (int)Math.Ceiling(sampleRate / LowestHertz);

    /// <summary>
    /// The pitch in hertz of the note in <paramref name="samples"/> (mono, -1 to 1), or null when the sound is too quiet, has no clear pitch (noise, several notes) or is shorter than
    /// <see cref="FrameLength"/>. Feeding the steady part of a note, the result is within 1 cent of the true pitch from 70 to 1000 Hz.
    /// </summary>
    public static double? Find(ReadOnlySpan<float> samples, int sampleRate)
    {
        // The search runs at 44.1 to 48 kHz: enough for every pitch it looks for, and a fraction of the work of a high rate.
        if (TunerDownsampling.Factor(sampleRate) is var factor && factor > 1)
        {
            return Find(TunerDownsampling.Averaged(samples, factor), sampleRate / factor);
        }

        if (sampleRate <= 0 || samples.Length < FrameLength(sampleRate) || IsQuiet(samples))
        {
            return null;
        }

        int shortestPeriod = Math.Max(2, (int)(sampleRate / HighestHertz));
        int longestPeriod = Math.Min(samples.Length / 2, (int)Math.Ceiling(sampleRate / LowestHertz));
        double[] normalised = NormalisedDifference(samples, longestPeriod, shortestPeriod, out int period);
        if (period == 0)
        {
            return null;
        }

        return sampleRate / (period + CurveOffset(normalised[period - 1], normalised[period], normalised[period + 1]));
    }

    private static bool IsQuiet(ReadOnlySpan<float> samples)
    {
        double sumOfSquares = 0;
        foreach (float sample in samples)
        {
            sumOfSquares += sample * (double)sample;
        }

        return Math.Sqrt(sumOfSquares / samples.Length) < QuietLevel;
    }

    /// <summary>
    /// The difference of the sound from itself shifted by each distance, divided by its running average (so the shift 0 does not win); <paramref name="period"/> is the lowest
    /// value of the first valley that goes below <see cref="ClearDip"/> (the valley ends above twice that), or 0 when there is none or its lowest value lies outside
    /// <paramref name="shortestPeriod"/> to <paramref name="longestPeriod"/>. The array holds the value after the lowest one.
    /// </summary>
    private static double[] NormalisedDifference(ReadOnlySpan<float> samples, int longestPeriod, int shortestPeriod, out int period)
    {
        int windowLength = samples.Length - longestPeriod;
        double[] normalised = new double[longestPeriod + 1];
        normalised[0] = 1;
        double runningSum = 0;
        int lowest = 0;
        period = 0;
        for (int shift = 1; shift <= longestPeriod; shift++)
        {
            double difference = 0;
            for (int index = 0; index < windowLength; index++)
            {
                double step = samples[index] - (double)samples[index + shift];
                difference += step * step;
            }

            runningSum += difference;
            normalised[shift] = runningSum > 0 ? difference * shift / runningSum : 1;
            bool isFirstClearValue = lowest == 0 && normalised[shift] < ClearDip;
            bool isLowerInTheValley = lowest != 0 && normalised[shift] < normalised[lowest];
            if (isFirstClearValue || isLowerInTheValley)
            {
                lowest = shift;
            }
            else if (lowest != 0 && normalised[shift] > 2 * ClearDip)
            {
                // Hiss moves the edge of a wide valley up and down, so only twice the line ends it.
                break;
            }
        }

        // A lowest place before the shortest period is a pitch above the highest one looked for.
        period = lowest >= shortestPeriod && lowest < longestPeriod ? lowest : 0;
        return normalised;
    }

    /// <summary>How far the bottom of the curve through three neighbouring values lies from the middle one, in steps (-0.5 to 0.5).</summary>
    private static double CurveOffset(double before, double middle, double after)
    {
        double bend = before - (2 * middle) + after;
        return bend > 0 ? 0.5 * (before - after) / bend : 0;
    }
}
