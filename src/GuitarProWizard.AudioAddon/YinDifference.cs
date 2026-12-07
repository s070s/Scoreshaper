// Follows librosa 0.11.0 (ISC licence, see the librosa notice shipped with the add-on): _cumulative_mean_normalized_difference
// (with audio.autocorrelate, here done with this add-on's own FFT), _parabolic_interpolation and _pi_stencil in librosa/core/pitch.py.
namespace GuitarProWizard.AudioAddon;

/// <summary>The YIN steps on one frame of samples: the difference function and the refinement of its minima.</summary>
public static class YinDifference
{
    // librosa adds util.tiny (the smallest normal float64) to the denominator so a silent frame gives 0, not 0 / 0.
    private const double Tiny = 2.2250738585072014e-308;

    /// <summary>
    /// The cumulative mean normalised difference function (equation 8 of the YIN paper) for the periods
    /// <paramref name="minPeriod"/> to <paramref name="maxPeriod"/>: the result at index i belongs to period minPeriod + i.
    /// </summary>
    public static double[] CumulativeMeanNormalizedDifference(double[] frame, int minPeriod, int maxPeriod)
    {
        if (minPeriod < 1 || maxPeriod < minPeriod || maxPeriod >= frame.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPeriod), "The periods must satisfy 1 <= min <= max < frame length.");
        }

        double[] autocorrelation = Autocorrelate(frame, maxPeriod + 1);
        double[] difference = DifferenceFunction(frame, autocorrelation, maxPeriod);

        double[] result = new double[maxPeriod - minPeriod + 1];
        double runningSum = 0;
        for (int period = 1; period <= maxPeriod; period++)
        {
            runningSum += difference[period];
            if (period >= minPeriod)
            {
                double cumulativeMean = runningSum / period;
                result[period - minPeriod] = difference[period] / (cumulativeMean + Tiny);
            }
        }

        return result;
    }

    /// <summary>
    /// For each index the offset (in bins, between -1 and 1) of the top of the parabola through the point and its two
    /// neighbours; 0 at both ends and where the top would lie outside the neighbours.
    /// </summary>
    public static double[] ParabolicShifts(double[] values)
    {
        double[] shifts = new double[values.Length];
        for (int index = 1; index < values.Length - 1; index++)
        {
            double curvature = values[index + 1] + values[index - 1] - (2 * values[index]);
            double slope = (values[index + 1] - values[index - 1]) / 2;
            if (Math.Abs(slope) >= Math.Abs(curvature))
            {
                continue;
            }

            shifts[index] = -slope / curvature;
        }

        return shifts;
    }

    // d(k) = 2 * (ACF(0) - ACF(k)) - sum of squares of the first k samples, and d(0) = 0 (as in librosa).
    private static double[] DifferenceFunction(double[] frame, double[] autocorrelation, int maxPeriod)
    {
        double[] difference = new double[maxPeriod + 1];
        double sumOfSquares = 0;
        for (int period = 1; period <= maxPeriod; period++)
        {
            sumOfSquares += frame[period - 1] * frame[period - 1];
            difference[period] = (2 * (autocorrelation[0] - autocorrelation[period])) - sumOfSquares;
        }

        return difference;
    }

    // The autocorrelation for lags 0 .. size - 1 through the power spectrum, zero-padded so the lags do not wrap round.
    // The power spectrum is real and even, so its forward transform equals the inverse transform times the length.
    private static double[] Autocorrelate(double[] frame, int size)
    {
        int fftSize = Fft.NextPowerOfTwo((2 * frame.Length) - 1);
        double[] real = new double[fftSize];
        double[] imaginary = new double[fftSize];
        Array.Copy(frame, real, frame.Length);

        Fft.Transform(real, imaginary);
        for (int bin = 0; bin < fftSize; bin++)
        {
            real[bin] = (real[bin] * real[bin]) + (imaginary[bin] * imaginary[bin]);
            imaginary[bin] = 0;
        }

        Fft.Transform(real, imaginary);

        double[] autocorrelation = new double[size];
        for (int lag = 0; lag < size; lag++)
        {
            autocorrelation[lag] = real[lag] / fftSize;
        }

        return autocorrelation;
    }
}
