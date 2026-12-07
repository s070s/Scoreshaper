namespace GuitarProWizard.AudioAddon;

/// <summary>
/// Changes the sample rate of a mono signal with a windowed-sinc low-pass filter. The filter is a sinc (the ideal low-pass)
/// that falls from 91 % of the lower of the two Nyquist frequencies to 100 %, shaped by a Kaiser window: beta 10 keeps everything above
/// the Nyquist frequency about 100 dB down, and the passband (to 91 %) stays flat. This is close to what
/// librosa's soxr_hq resampler does, which the research's numbers were made with.
/// </summary>
public static class Resampler
{
    private const double StopbandDecibels = 100;
    private const double KaiserBeta = 0.1102 * (StopbandDecibels - 8.7); // Kaiser's formula for that stopband
    private const double TransitionShare = 0.09; // of the lower Nyquist frequency: the filter falls from 91 % to 100 % of it
    private const double CutoffShare = 1 - (TransitionShare / 2); // the middle of that fall
    private const double BesselConvergence = 1e-12;

    // An odd rate pair (44,101 -> 22,050) needs one filter per phase, up to 22,050 of them. Above this many phases the
    // filters are built for this many evenly spaced positions only and the two nearest are blended (linear interpolation:
    // the error is about 4e-6 of the signal, 108 dB down), so the table stays a few MB for any pair.
    private const int MaxExactPhases = 1024;
    private const int CancellationCheckSamples = 4096;

    /// <summary>The samples at <paramref name="outputRate"/>; the same array content when the rates are equal.</summary>
    public static float[] Resample(float[] input, int inputRate, int outputRate, CancellationToken cancellation = default)
    {
        if (inputRate <= 0 || outputRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(inputRate), "Sample rates must be positive.");
        }

        if (inputRate == outputRate)
        {
            return (float[])input.Clone();
        }

        // Output sample o sits at input position o * inputRate / outputRate. That position's fraction repeats every
        // outputRate / gcd outputs, so the filter is worked out once per fraction ("phase") and reused.
        int divisor = (int)GreatestCommonDivisor(inputRate, outputRate);
        int phaseCount = outputRate / divisor;
        bool interpolate = phaseCount > MaxExactPhases;
        int tablePhases = interpolate ? MaxExactPhases : phaseCount;
        double cutoff = CutoffShare * 0.5 * Math.Min(inputRate, outputRate) / inputRate; // cycles per input sample
        int halfLength = HalfLength(inputRate, outputRate);

        // When interpolating, one more filter (for the position one input sample on) closes the last gap.
        int filterCount = interpolate ? tablePhases + 1 : tablePhases;
        double[][] filters = Enumerable.Range(0, filterCount).Select(phase => BuildFilter(cutoff, halfLength, (double)phase / tablePhases)).ToArray();

        float[] output = new float[(int)((long)input.Length * outputRate / inputRate)];
        for (int index = 0; index < output.Length; index++)
        {
            if (index % CancellationCheckSamples == 0)
            {
                cancellation.ThrowIfCancellationRequested();
            }

            long numerator = (long)index * inputRate;
            int centre = (int)(numerator / outputRate);
            long remainder = numerator % outputRate;
            if (!interpolate)
            {
                double[] exact = filters[(int)(remainder / divisor)];
                output[index] = ApplyFilter(input, centre, halfLength, exact, exact, 0);
                continue;
            }

            double position = (double)remainder / outputRate * tablePhases;
            int lower = (int)position;
            output[index] = ApplyFilter(input, centre, halfLength, filters[lower], filters[lower + 1], position - lower);
        }

        return output;
    }

    // Kaiser's estimate of the filter length for the stopband and the transition width, in input samples on each side.
    private static int HalfLength(int inputRate, int outputRate)
    {
        double transitionWidth = TransitionShare * 0.5 * Math.Min(inputRate, outputRate) / inputRate; // cycles per input sample
        double length = (StopbandDecibels - 7.95) / (2.285 * 2 * Math.PI * transitionWidth);
        return (int)Math.Ceiling(length / 2);
    }

    // The weights for the input samples centre - halfLength + 1 .. centre + halfLength, when the output sits at
    // centre + fraction. They sum to 1, so a constant signal keeps its level.
    private static double[] BuildFilter(double cutoff, int halfLength, double fraction)
    {
        double[] weights = new double[2 * halfLength];
        double sum = 0;
        for (int tap = 0; tap < weights.Length; tap++)
        {
            double distance = tap - halfLength + 1 - fraction;
            weights[tap] = Sinc(2 * cutoff * distance) * KaiserWindow(distance / halfLength);
            sum += weights[tap];
        }

        for (int tap = 0; tap < weights.Length; tap++)
        {
            weights[tap] /= sum;
        }

        return weights;
    }

    // The weights are those of <paramref name="weights"/> plus <paramref name="mix"/> (0 to 1) of the way to <paramref name="nextWeights"/>.
    // Outside the signal the input counts as silence.
    private static float ApplyFilter(float[] input, int centre, int halfLength, double[] weights, double[] nextWeights, double mix)
    {
        double sum = 0;
        int first = centre - halfLength + 1;
        for (int tap = 0; tap < weights.Length; tap++)
        {
            int position = first + tap;
            if (position >= 0 && position < input.Length)
            {
                sum += (weights[tap] + (mix * (nextWeights[tap] - weights[tap]))) * input[position];
            }
        }

        return (float)sum;
    }

    private static double Sinc(double x) => x == 0 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);

    // The Kaiser window for a position from -1 to 1 (0 outside).
    private static double KaiserWindow(double position)
    {
        if (Math.Abs(position) >= 1)
        {
            return 0;
        }

        return BesselI0(KaiserBeta * Math.Sqrt(1 - (position * position))) / BesselI0(KaiserBeta);
    }

    // The modified Bessel function of order 0, from its power series.
    private static double BesselI0(double x)
    {
        double term = 1;
        double sum = 1;
        for (int k = 1; term > BesselConvergence * sum; k++)
        {
            double factor = x / (2 * k);
            term *= factor * factor;
            sum += term;
        }

        return sum;
    }

    private static long GreatestCommonDivisor(long a, long b) => b == 0 ? a : GreatestCommonDivisor(b, a % b);
}
