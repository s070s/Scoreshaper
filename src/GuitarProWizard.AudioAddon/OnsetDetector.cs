// Follows librosa 0.11.0 (ISC licence, see the librosa notice shipped with the add-on): onset.onset_detect and
// onset.onset_strength(_multi) with their defaults (mel spectrogram of a 2048 frame, hop 512, power_to_db, positive spectral
// flux averaged over the bands), util.peak_pick (and its __peak_pick), filters.mel (Slaney scale and norm) and the
// frequency helpers of core/convert.py, the Hann window and core.power_to_db.
namespace GuitarProWizard.AudioAddon;

/// <summary>Finds note starts (onsets) in a mono signal, to split notes the pitch does not split (the same pitch again).</summary>
public static class OnsetDetector
{
    public const int FrameLength = 2048;
    public const int HopLength = 512;
    private const int MelBandCount = 128;
    private const double MinPower = 1e-10;
    private const double TopDecibels = 80;
    private const double Tiny = 2.2250738585072014e-308;

    // onset_detect's peak_pick settings: pre_max 0.03 s, post_max 0 s (+1 frame), pre_avg 0.10 s, post_avg 0.10 s (+1 frame),
    // wait 0.03 s, in frames (1, 1, 4, 5, 1 at 22,050 Hz with a hop of 512), all rounded up as valid_int does.
    private const double Delta = 0.07;

    // A knock or a pulled plug jumps far higher than any note start, and as the loudest one it would be the measure for all of
    // them. So the strongest tops are left out (one for each so many seconds, at least two), and nothing counts for more than
    // half as much again as the next one.
    private const double SecondsForOneLoudNoise = 20;
    private const int LeastLoudNoises = 2;
    private const double MostTimesUsualStart = 1.5;

    // The limit is never below this many decibels, so the hiss between long notes does not become note starts.
    private const double LowestLimitDecibels = 6;

    // With fewer tops there is no usual start to measure by.
    private const int FewestTops = 4;

    // The same settings as seconds, for a hop other than 512 (the drum onsets use 256): librosa's floor division of
    // seconds * sample rate by the hop.
    private const double PreMaxSeconds = 0.03;
    private const double PostMaxSeconds = 0;
    private const double PreAverageSeconds = 0.10;
    private const double PostAverageSeconds = 0.10;
    private const double WaitSeconds = 0.03;

    // Slaney's mel scale: linear below 1000 Hz, logarithmic above.
    private const double LinearHertzPerMel = 200.0 / 3;
    private const double LogStartHertz = 1000;
    private const double LogStartMel = LogStartHertz / LinearHertzPerMel;

    /// <summary>The frames (of hop <see cref="HopLength"/>) where a note starts.</summary>
    public static List<int> FindOnsetFrames(float[] samples, int sampleRate, CancellationToken cancellation = default)
    {
        double[] strength = OnsetStrength(samples, sampleRate, cancellation: cancellation);
        LimitLoudStarts(strength, (double)samples.Length / sampleRate);
        return PickOnsetFrames(strength, sampleRate, HopLength, Delta);
    }

    private static void LimitLoudStarts(double[] strength, double seconds)
    {
        double[] tops = [.. Enumerable.Range(1, Math.Max(0, strength.Length - 2))
            .Where(frame => strength[frame] > strength[frame - 1] && strength[frame] >= strength[frame + 1])
            .Select(frame => strength[frame])
            .OrderDescending()];
        int loudNoises = Math.Max(LeastLoudNoises, (int)(seconds / SecondsForOneLoudNoise));
        if (tops.Length < FewestTops || tops.Length <= loudNoises)
        {
            return;
        }

        double limit = Math.Max(MostTimesUsualStart * tops[loudNoises], LowestLimitDecibels);
        for (int frame = 0; frame < strength.Length; frame++)
        {
            strength[frame] = Math.Min(strength[frame], limit);
        }
    }

    /// <summary>
    /// onset_detect(onset_envelope=...): normalises an onset strength curve of frames of <paramref name="hopLength"/> samples
    /// to 0..1 and picks its peaks that stand <paramref name="delta"/> above their neighbourhood.
    /// </summary>
    public static List<int> PickOnsetFrames(double[] strength, int sampleRate, int hopLength, double delta)
    {
        double lowest = strength.Min();
        double highest = strength.Max() - lowest;
        if (highest == 0)
        {
            return [];
        }

        double[] normalised = strength.Select(value => (value - lowest) / (highest + Tiny)).ToArray();
        return PickPeaks(normalised, new PeakSettings(sampleRate, hopLength, delta));
    }

    /// <summary>
    /// onset_strength(y=...) with a hop of <see cref="HopLength"/>: the mean over the bands, or the median (what beat_track asks for)
    /// when <paramref name="useMedian"/> is true.
    /// </summary>
    public static double[] OnsetStrength(float[] samples, int sampleRate, bool useMedian = false, CancellationToken cancellation = default) =>
        SpectralFlux(MelDecibels(samples, sampleRate, cancellation), HopLength, useMedian);

    /// <summary>
    /// onset_strength(S=...): the positive change of a log spectrogram (indexed [frame][band]) from one frame to the next,
    /// averaged over the bands (or their median); librosa shifts it by lag + frame / (2 hop) frames to undo the centring of the frames.
    /// </summary>
    public static double[] SpectralFlux(double[][] decibels, int hopLength, bool useMedian = false)
    {
        int shift = 1 + (FrameLength / (2 * hopLength));
        double[] strength = new double[decibels.Length];
        for (int frame = shift; frame < strength.Length; frame++)
        {
            double[] rises = new double[decibels[frame].Length];
            double sum = 0;
            for (int band = 0; band < rises.Length; band++)
            {
                rises[band] = Math.Max(0, decibels[frame - shift + 1][band] - decibels[frame - shift][band]);
                sum += rises[band];
            }

            strength[frame] = useMedian ? Median(rises) : sum / rises.Length;
        }

        return strength;
    }

    // numpy's median: the middle value, or the mean of the two middle values of an even count.
    public static double Median(double[] values)
    {
        double[] sorted = [.. values.Order()];
        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    // librosa.feature.melspectrogram (power 2) then power_to_db(ref=1, amin=1e-10, top_db=80); indexed [frame][band].
    private static double[][] MelDecibels(float[] samples, int sampleRate, CancellationToken cancellation)
    {
        double[][] filters = MelFilters(sampleRate);
        int frameCount = FrameCount(samples.Length, HopLength);
        double[][] decibels = new double[frameCount][];
        double[] power = new double[(FrameLength / 2) + 1];
        double loudest = double.NegativeInfinity;
        for (int frame = 0; frame < frameCount; frame++)
        {
            cancellation.ThrowIfCancellationRequested();
            FillPowerSpectrum(samples, frame, HopLength, power);
            decibels[frame] = new double[MelBandCount];
            for (int band = 0; band < MelBandCount; band++)
            {
                double energy = 0;
                for (int bin = 0; bin < power.Length; bin++)
                {
                    energy += filters[band][bin] * power[bin];
                }

                decibels[frame][band] = 10 * Math.Log10(Math.Max(MinPower, energy));
                loudest = Math.Max(loudest, decibels[frame][band]);
            }
        }

        foreach (double[] frame in decibels)
        {
            for (int band = 0; band < MelBandCount; band++)
            {
                frame[band] = Math.Max(frame[band], loudest - TopDecibels);
            }
        }

        return decibels;
    }

    /// <summary>The frames of stft(n_fft=2048, hop_length=<paramref name="hopLength"/>) of a signal.</summary>
    public static int FrameCount(int sampleCount, int hopLength) => 1 + (sampleCount / hopLength);

    /// <summary>
    /// One centred, Hann-windowed frame (zeros outside the signal) transformed to its power spectrum
    /// (<see cref="FrameLength"/> / 2 + 1 bins); the square root of a bin is its stft magnitude.
    /// </summary>
    public static void FillPowerSpectrum(float[] samples, int frame, int hopLength, double[] power)
    {
        double[] real = new double[FrameLength];
        double[] imaginary = new double[FrameLength];
        int start = (frame * hopLength) - (FrameLength / 2);
        for (int position = 0; position < FrameLength; position++)
        {
            int index = start + position;
            double hann = 0.5 - (0.5 * Math.Cos(2 * Math.PI * position / FrameLength));
            real[position] = index >= 0 && index < samples.Length ? samples[index] * hann : 0;
        }

        Fft.Transform(real, imaginary);
        for (int bin = 0; bin < power.Length; bin++)
        {
            power[bin] = (real[bin] * real[bin]) + (imaginary[bin] * imaginary[bin]);
        }
    }

    // filters.mel(sr, n_fft, n_mels=128): triangles on the mel scale from 0 Hz to half the sample rate, each scaled to
    // equal energy (2 / its width in Hz).
    private static double[][] MelFilters(int sampleRate)
    {
        double[] edges = new double[MelBandCount + 2];
        double highestMel = HertzToMel(sampleRate / 2.0);
        for (int index = 0; index < edges.Length; index++)
        {
            edges[index] = MelToHertz(highestMel * index / (edges.Length - 1));
        }

        double[][] filters = new double[MelBandCount][];
        for (int band = 0; band < MelBandCount; band++)
        {
            filters[band] = new double[(FrameLength / 2) + 1];
            double scale = 2.0 / (edges[band + 2] - edges[band]);
            for (int bin = 0; bin < filters[band].Length; bin++)
            {
                double hertz = (double)bin * sampleRate / FrameLength;
                double rising = (hertz - edges[band]) / (edges[band + 1] - edges[band]);
                double falling = (edges[band + 2] - hertz) / (edges[band + 2] - edges[band + 1]);
                filters[band][bin] = Math.Max(0, Math.Min(rising, falling)) * scale;
            }
        }

        return filters;
    }

    private static double HertzToMel(double hertz)
    {
        double logStep = Math.Log(6.4) / 27;
        return hertz < LogStartHertz ? hertz / LinearHertzPerMel : LogStartMel + (Math.Log(hertz / LogStartHertz) / logStep);
    }

    private static double MelToHertz(double mel)
    {
        double logStep = Math.Log(6.4) / 27;
        return mel < LogStartMel ? mel * LinearHertzPerMel : LogStartHertz * Math.Exp(logStep * (mel - LogStartMel));
    }

    // The peak_pick window sizes in frames: onset_detect's seconds divided by the hop with a floor division.
    private readonly record struct PeakSettings(int PreMax, int PostMax, int PreAverage, int PostAverage, int Wait, double Delta)
    {
        public PeakSettings(int sampleRate, int hopLength, double delta)
            : this(
                Frames(PreMaxSeconds, sampleRate, hopLength),
                Frames(PostMaxSeconds, sampleRate, hopLength) + 1,
                Frames(PreAverageSeconds, sampleRate, hopLength),
                Frames(PostAverageSeconds, sampleRate, hopLength) + 1,
                Frames(WaitSeconds, sampleRate, hopLength),
                delta)
        {
        }

        private static int Frames(double seconds, int sampleRate, int hopLength) => (int)Math.Floor(seconds * sampleRate / hopLength);
    }

    // util.peak_pick: a peak is the maximum of its neighbourhood, at least Delta above the neighbourhood's mean, and more
    // than Wait frames after the last peak.
    private static List<int> PickPeaks(double[] values, PeakSettings settings)
    {
        var peaks = new List<int>();
        int next = 1;
        if (values[0] >= Maximum(values, 0, settings.PostMax) && values[0] >= Mean(values, 0, settings.PostAverage) + settings.Delta)
        {
            peaks.Add(0);
            next = settings.Wait + 1;
        }

        for (int frame = next; frame < values.Length;)
        {
            bool isPeak = values[frame] == Maximum(values, frame - settings.PreMax, frame + settings.PostMax)
                && values[frame] >= Mean(values, frame - settings.PreAverage, frame + settings.PostAverage) + settings.Delta;
            if (!isPeak)
            {
                frame++;
                continue;
            }

            peaks.Add(frame);
            frame += settings.Wait + 1;
        }

        return peaks;
    }

    // The window [from, to) clipped to the array.
    private static double Maximum(double[] values, int from, int to) => Window(values, from, to).Max();

    private static double Mean(double[] values, int from, int to) => Window(values, from, to).Average();

    private static IEnumerable<double> Window(double[] values, int from, int to)
    {
        int start = Math.Max(0, from);
        int end = Math.Min(values.Length, to);
        return values.Skip(start).Take(end - start);
    }
}
