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

    // onset_detect's peak_pick settings in frames at 22,050 Hz with a hop of 512: pre_max 0.03 s, post_max 0 s (+1 frame),
    // pre_avg 0.10 s, post_avg 0.10 s (+1 frame), wait 0.03 s, all rounded up as valid_int does.
    private const int PreMax = 1;
    private const int PostMax = 1;
    private const int PreAverage = 4;
    private const int PostAverage = 5;
    private const int Wait = 1;
    private const double Delta = 0.07;

    // Slaney's mel scale: linear below 1000 Hz, logarithmic above.
    private const double LinearHertzPerMel = 200.0 / 3;
    private const double LogStartHertz = 1000;
    private const double LogStartMel = LogStartHertz / LinearHertzPerMel;

    /// <summary>The frames (of hop <see cref="HopLength"/>) where a note starts.</summary>
    public static List<int> FindOnsetFrames(float[] samples, int sampleRate)
    {
        double[] strength = OnsetStrength(samples, sampleRate);
        double lowest = strength.Min();
        double highest = strength.Max() - lowest;
        if (highest == 0)
        {
            return [];
        }

        double[] normalised = strength.Select(value => (value - lowest) / (highest + Tiny)).ToArray();
        return PickPeaks(normalised);
    }

    // The positive change of the log mel spectrum from one frame to the next, averaged over the bands; librosa shifts it
    // by lag + frame / (2 hop) = 3 frames to undo the centring of the frames.
    private static double[] OnsetStrength(float[] samples, int sampleRate)
    {
        double[][] decibels = MelDecibels(samples, sampleRate);
        const int shift = 1 + (FrameLength / (2 * HopLength));
        double[] strength = new double[decibels.Length];
        for (int frame = shift; frame < strength.Length; frame++)
        {
            double sum = 0;
            for (int band = 0; band < MelBandCount; band++)
            {
                sum += Math.Max(0, decibels[frame - shift + 1][band] - decibels[frame - shift][band]);
            }

            strength[frame] = sum / MelBandCount;
        }

        return strength;
    }

    // librosa.feature.melspectrogram (power 2) then power_to_db(ref=1, amin=1e-10, top_db=80); indexed [frame][band].
    private static double[][] MelDecibels(float[] samples, int sampleRate)
    {
        double[][] filters = MelFilters(sampleRate);
        int frameCount = 1 + (samples.Length / HopLength);
        double[][] decibels = new double[frameCount][];
        double[] power = new double[(FrameLength / 2) + 1];
        double loudest = double.NegativeInfinity;
        for (int frame = 0; frame < frameCount; frame++)
        {
            FillPowerSpectrum(samples, frame, power);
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

    // One centred, Hann-windowed frame (zeros outside the signal) transformed to its power spectrum.
    private static void FillPowerSpectrum(float[] samples, int frame, double[] power)
    {
        double[] real = new double[FrameLength];
        double[] imaginary = new double[FrameLength];
        int start = (frame * HopLength) - (FrameLength / 2);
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

    // util.peak_pick: a peak is the maximum of its neighbourhood, at least Delta above the neighbourhood's mean, and more
    // than Wait frames after the last peak.
    private static List<int> PickPeaks(double[] values)
    {
        var peaks = new List<int>();
        int next = 1;
        if (values[0] >= Maximum(values, 0, PostMax) && values[0] >= Mean(values, 0, PostAverage) + Delta)
        {
            peaks.Add(0);
            next = Wait + 1;
        }

        for (int frame = next; frame < values.Length;)
        {
            bool isPeak = values[frame] == Maximum(values, frame - PreMax, frame + PostMax)
                && values[frame] >= Mean(values, frame - PreAverage, frame + PostAverage) + Delta;
            if (!isPeak)
            {
                frame++;
                continue;
            }

            peaks.Add(frame);
            frame += Wait + 1;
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
