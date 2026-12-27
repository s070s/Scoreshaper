// Follows librosa 1.0.1 (ISC licence, see the librosa notice shipped with the add-on): constantq.cqt and vqt (with gamma 0:
// the constant-Q transform with filter scale 1, a Hann window, norm 1, sparsity 0.01, scale on, zero padding), the helpers
// __vqt_filter_fft, __cqt_response and __trim_stack, filters.wavelet and wavelet_lengths, util.sparsify_rows and the recursive
// halving of the sample rate per octave (audio.resample 2 -> 1 with scale, done here by the add-on's Resampler instead of soxr).
namespace GuitarProWizard.AudioAddon;

/// <summary>The constant-Q transform of a mono signal: the size of the signal at semitone-spaced frequencies.</summary>
public static class Cqt
{
    private const double Sparsity = 0.01;
    private const double ResampleGain = 1.4142135623730951; // sqrt(2): audio.resample(scale=True) when the rate halves
    private const double HannBandwidth = 1.5; // the window's equivalent noise bandwidth in FFT bins (filters.window_bandwidth)
    private const double DownsampleRatio = 5; // the next octave's top frequency must lie below a fifth of the sample rate

    /// <summary>
    /// The magnitude of the constant-Q transform, indexed [bin][frame]. Bin 0 is <paramref name="lowestHertz"/>, each bin is
    /// 1 / <paramref name="binsPerOctave"/> octave higher; frame f is centred on sample f * <paramref name="hopLength"/>.
    /// </summary>
    public static double[][] Magnitudes(float[] samples, int sampleRate, int hopLength, double lowestHertz, int binCount, int binsPerOctave, CancellationToken cancellation = default)
    {
        double[] frequencies = Enumerable.Range(0, binCount).Select(bin => lowestHertz * Math.Pow(2, (double)bin / binsPerOctave)).ToArray();
        double quality = 1 / RelativeBandwidth(binsPerOctave);
        double nyquist = sampleRate / 2.0;
        double cutoff = frequencies[^1] * (1 + (0.5 * HannBandwidth / quality));
        if (cutoff > nyquist)
        {
            throw new ArgumentException("The highest constant-Q bin would exceed the Nyquist frequency.");
        }

        int octaveCount = (binCount + binsPerOctave - 1) / binsPerOctave;
        if (EarlyDownsampleCount(nyquist, cutoff, hopLength, octaveCount) > 0)
        {
            throw new NotSupportedException("librosa's early downsampling of the whole signal is not ported: it needs a lower top bin.");
        }

        var octaves = new List<(int FirstBin, double[][] Rows)>();
        float[] octaveSamples = samples;
        double octaveRate = sampleRate;
        int octaveHop = hopLength;
        for (int octave = 0; octave < octaveCount; octave++)
        {
            int endBin = binCount - (binsPerOctave * octave);
            int firstBin = Math.Max(0, endBin - binsPerOctave);
            double[] octaveFrequencies = frequencies[firstBin..endBin];
            SparseFilter[] filters = BuildFilters(octaveFrequencies, octaveRate, quality, Math.Sqrt(sampleRate / octaveRate), out int fftSize);
            cancellation.ThrowIfCancellationRequested();
            octaves.Add((firstBin, Respond(octaveSamples, fftSize, octaveHop, filters, cancellation)));

            bool isLastOctave = octave == octaveCount - 1;
            if (!isLastOctave && octaveHop % 2 == 0 && frequencies[firstBin - 1] <= octaveRate / DownsampleRatio)
            {
                octaveHop /= 2;
                octaveRate /= 2;
                octaveSamples = HalveRate(octaveSamples, cancellation);
            }
        }

        return Stack(octaves, binCount, frequencies, quality, sampleRate);
    }

    /// <summary>How many samples long the window is that measures a frequency: the lower the frequency, the longer.</summary>
    public static double WindowSamples(double hertz, int sampleRate, int binsPerOctave) => sampleRate / hertz / RelativeBandwidth(binsPerOctave);

    // __early_downsample_count: how many times librosa would halve the rate of the whole signal before the first octave.
    private static int EarlyDownsampleCount(double nyquist, double cutoff, int hopLength, int octaveCount)
    {
        int byCutoff = Math.Max(0, (int)Math.Ceiling(Math.Log2(nyquist / cutoff)) - 2);
        int factorsOfTwo = 0;
        for (int rest = hopLength; rest > 0 && rest % 2 == 0; rest /= 2)
        {
            factorsOfTwo++;
        }

        return Math.Min(byCutoff, Math.Max(0, factorsOfTwo - octaveCount + 1));
    }

    // filters._relative_bandwidth for bins that are evenly spaced on the log scale.
    private static double RelativeBandwidth(int binsPerOctave)
    {
        double step = Math.Pow(2, 2.0 / binsPerOctave);
        return (step - 1) / (step + 1);
    }

    // __trim_stack: every octave keeps as many frames as the shortest one; the result is divided by the square root of the
    // filter length at the full sample rate (scale=True).
    private static double[][] Stack(List<(int FirstBin, double[][] Rows)> octaves, int binCount, double[] frequencies, double quality, int sampleRate)
    {
        int frameCount = octaves.Min(octave => octave.Rows[0].Length);
        double[][] result = new double[binCount][];
        foreach ((int firstBin, double[][] rows) in octaves)
        {
            for (int row = 0; row < rows.Length; row++)
            {
                int bin = firstBin + row;
                double length = quality * sampleRate / frequencies[bin];
                double divisor = Math.Sqrt(length);
                result[bin] = rows[row].Take(frameCount).Select(value => value / divisor).ToArray();
            }
        }

        return result;
    }

    // audio.resample(y, orig_sr=2, target_sr=1, scale=True): ceil(n / 2) samples, louder by sqrt(2).
    private static float[] HalveRate(float[] samples, CancellationToken cancellation)
    {
        float[] padded = samples.Length % 2 == 0 ? samples : [.. samples, 0f];
        float[] halved = Resampler.Resample(padded, 2, 1, cancellation);
        for (int index = 0; index < halved.Length; index++)
        {
            halved[index] *= (float)ResampleGain;
        }

        return halved;
    }

    // The frequency-domain filters of one octave as librosa's __vqt_filter_fft builds them: a windowed complex sinusoid per
    // bin, normalised to a sum of 1, centred in a power-of-two block, transformed, then thinned to its loudest bins.
    private static SparseFilter[] BuildFilters(double[] frequencies, double sampleRate, double quality, double gain, out int fftSize)
    {
        double[] lengths = frequencies.Select(frequency => quality * sampleRate / frequency).ToArray();
        int size = Fft.NextPowerOfTwo((int)Math.Ceiling(lengths.Max()));
        fftSize = size;
        return frequencies.Select((frequency, index) => BuildFilter(frequency, lengths[index], sampleRate, size, gain)).ToArray();
    }

    private static SparseFilter BuildFilter(double frequency, double length, double sampleRate, int fftSize, double gain)
    {
        int first = (int)Math.Floor(-length / 2);
        int count = (int)Math.Floor(length / 2) - first;
        double[] real = new double[fftSize];
        double[] imaginary = new double[fftSize];
        int padLeft = (fftSize - count) / 2;
        double total = 0;
        for (int tap = 0; tap < count; tap++)
        {
            double angle = 2 * Math.PI * frequency / sampleRate * (first + tap);
            double window = 0.5 - (0.5 * Math.Cos(2 * Math.PI * tap / count));
            real[padLeft + tap] = Math.Cos(angle) * window;
            imaginary[padLeft + tap] = Math.Sin(angle) * window;
            total += Math.Sqrt((real[padLeft + tap] * real[padLeft + tap]) + (imaginary[padLeft + tap] * imaginary[padLeft + tap]));
        }

        double scale = length / fftSize / total * gain;
        Fft.Transform(real, imaginary);
        return Thin(real, imaginary, fftSize / 2 + 1, scale);
    }

    // util.sparsify_rows: drops the smallest bins as long as they hold under 1 % of the sum of all magnitudes.
    private static SparseFilter Thin(double[] real, double[] imaginary, int binCount, double scale)
    {
        double[] magnitudes = Enumerable.Range(0, binCount).Select(bin => Math.Sqrt((real[bin] * real[bin]) + (imaginary[bin] * imaginary[bin]))).ToArray();
        double sum = magnitudes.Sum();
        double[] sorted = [.. magnitudes.Order()];
        double cumulative = 0;
        int thresholdIndex = 0;
        for (int index = 0; index < sorted.Length; index++)
        {
            cumulative += sorted[index] / sum;
            if (cumulative >= Sparsity)
            {
                thresholdIndex = index;
                break;
            }
        }

        int[] kept = Enumerable.Range(0, binCount).Where(bin => magnitudes[bin] >= sorted[thresholdIndex]).ToArray();
        return new SparseFilter(kept, kept.Select(bin => real[bin] * scale).ToArray(), kept.Select(bin => imaginary[bin] * scale).ToArray());
    }

    // __cqt_response: an unwindowed, zero-padded, centred STFT, each frame multiplied with every filter; returns [filter][frame].
    private static double[][] Respond(float[] samples, int fftSize, int hopLength, SparseFilter[] filters, CancellationToken cancellation)
    {
        int frameCount = 1 + (samples.Length / hopLength);
        double[][] rows = filters.Select(_ => new double[frameCount]).ToArray();
        double[] real = new double[fftSize];
        double[] imaginary = new double[fftSize];
        for (int frame = 0; frame < frameCount; frame++)
        {
            cancellation.ThrowIfCancellationRequested();
            int start = (frame * hopLength) - (fftSize / 2);
            for (int position = 0; position < fftSize; position++)
            {
                int index = start + position;
                real[position] = index >= 0 && index < samples.Length ? samples[index] : 0;
                imaginary[position] = 0;
            }

            Fft.Transform(real, imaginary);
            for (int row = 0; row < filters.Length; row++)
            {
                rows[row][frame] = filters[row].Magnitude(real, imaginary);
            }
        }

        return rows;
    }

    // One filter's non-zero frequency bins.
    private sealed record SparseFilter(int[] Bins, double[] Real, double[] Imaginary)
    {
        public double Magnitude(double[] spectrumReal, double[] spectrumImaginary)
        {
            double sumReal = 0;
            double sumImaginary = 0;
            for (int index = 0; index < Bins.Length; index++)
            {
                int bin = Bins[index];
                sumReal += (Real[index] * spectrumReal[bin]) - (Imaginary[index] * spectrumImaginary[bin]);
                sumImaginary += (Real[index] * spectrumImaginary[bin]) + (Imaginary[index] * spectrumReal[bin]);
            }

            return Math.Sqrt((sumReal * sumReal) + (sumImaginary * sumImaginary));
        }
    }
}
