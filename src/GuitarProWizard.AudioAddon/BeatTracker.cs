// Follows librosa 1.0.1 (ISC licence, see the librosa notice shipped with the add-on): beat.beat_track with its defaults
// (hop 512, start_bpm 120, tightness 100, trim) and its helpers __beat_tracker, __normalize_onsets, __beat_local_score,
// __beat_track_dp, __trim_beats, __last_beat; feature.tempo (start_bpm 120, std_bpm 1, ac_size 8 s, max_tempo 320, mean
// aggregate) with feature.tempogram (windowed autocorrelation of the onset strength, normalised by its maximum),
// core.autocorrelate, util.localmax, util.normalize and convert.tempo_frequencies; onset.onset_strength comes from
// OnsetDetector (with the median over the bands, as beat_track asks for).
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// The beats found, the tempo read from them (60 / the average of the gaps near the median one), and the half and double tempo
/// as ready alternatives for the Half / Double fix. Nothing found (silence) is an empty result with tempo 0.
/// </summary>
public sealed record BeatResult(TempoChoice Found, TempoChoice Half, TempoChoice Double)
{
    public static BeatResult None { get; } = new(Empty, Empty, Empty);

    private static TempoChoice Empty => new(0, []);
}

/// <summary>The librosa beat tracker: onset strength, a tempo estimate, then dynamic programming for the beat positions.</summary>
public static class BeatTracker
{
    private const int HopLength = OnsetDetector.HopLength;
    private const double StartBpm = 120;
    private const double StdBpm = 1;
    private const double MaxBpm = 320;
    private const double AutocorrelationSeconds = 8;
    private const double Tightness = 100;
    private const double FirstBeatShare = 0.01;
    private const double TrimShare = 0.5;
    private const double LastBeatShare = 0.5;
    private const double LogScale = 1e6;
    private const double WindowSpread = 32;
    private const double Tiny = 2.2250738585072014e-308;
    private const double SecondsPerMinute = 60;

    // Gaps further than this share from the middle one are missed or extra beats, not the tempo.
    private const double SteadyGapShare = 0.2;

    // np.hanning(5), the smoothing of the beat envelope before trimming.
    private static readonly double[] TrimWindow = [0, 0.5, 1, 0.5, 0];

    /// <summary>Finds the beats of a mono signal.</summary>
    public static BeatResult Track(float[] samples, int sampleRate, CancellationToken cancellation = default)
    {
        double[] strength = OnsetDetector.OnsetStrength(samples, sampleRate, useMedian: true, cancellation);
        if (!strength.Any(value => value != 0))
        {
            return BeatResult.None;
        }

        double frameRate = (double)sampleRate / HopLength;
        double estimate = EstimateTempo(strength, sampleRate, cancellation);
        int[] frames = BeatFrames(strength, estimate, frameRate, cancellation);
        double[] beatSeconds = [.. frames.Select(frame => (double)frame * HopLength / sampleRate)];
        return Describe(beatSeconds, estimate);
    }

    /// <summary>The found tempo (60 / the typical gap; the estimate when fewer than two beats) with its half and double.</summary>
    public static BeatResult Describe(double[] beatSeconds, double estimatedTempo)
    {
        double tempo = beatSeconds.Length < 2 ? estimatedTempo : SecondsPerMinute / TypicalGap(beatSeconds);
        var found = new TempoChoice(tempo, beatSeconds);
        var half = new TempoChoice(tempo / 2, [.. beatSeconds.Where((_, index) => index % 2 == 0)]);
        var twice = new TempoChoice(tempo * 2, WithMidpoints(beatSeconds));
        return new BeatResult(found, half, twice);
    }

    // The average of the gaps near the middle one. The middle one alone is a whole number of the finder's steps, so it jumps
    // by some percent from one step size to another.
    private static double TypicalGap(double[] beatSeconds)
    {
        double[] gaps = [.. beatSeconds.Zip(beatSeconds.Skip(1), (first, second) => second - first)];
        double middle = Median(gaps);
        double[] steady = [.. gaps.Where(gap => Math.Abs(gap - middle) <= SteadyGapShare * middle)];
        // Two kinds of gaps far apart, in equal numbers, have a middle that is near none of them.
        return steady.Length > 0 ? steady.Average() : middle;
    }

    // Every beat followed by the point halfway to the next beat.
    private static double[] WithMidpoints(double[] beatSeconds)
    {
        var doubled = new List<double>();
        for (int index = 0; index < beatSeconds.Length; index++)
        {
            doubled.Add(beatSeconds[index]);
            if (index + 1 < beatSeconds.Length)
            {
                doubled.Add((beatSeconds[index] + beatSeconds[index + 1]) / 2);
            }
        }

        return [.. doubled];
    }

    // feature.tempo: the mean tempogram weighted by a log-normal prior around 120 bpm, below 320 bpm.
    private static double EstimateTempo(double[] strength, int sampleRate, CancellationToken cancellation)
    {
        int windowLength = (int)Math.Floor(AutocorrelationSeconds * sampleRate / HopLength);
        double[] meanCorrelation = MeanTempogram(strength, windowLength, cancellation);
        int firstAllowedLag = 1;
        while (BeatsPerMinute(firstAllowedLag, sampleRate) >= MaxBpm)
        {
            firstAllowedLag++;
        }

        int bestLag = firstAllowedLag;
        double bestScore = double.NegativeInfinity;
        for (int lag = firstAllowedLag; lag < windowLength; lag++)
        {
            double offset = (Math.Log2(BeatsPerMinute(lag, sampleRate)) - Math.Log2(StartBpm)) / StdBpm;
            double score = Math.Log(1 + (LogScale * meanCorrelation[lag])) - (0.5 * offset * offset);
            if (score > bestScore)
            {
                bestScore = score;
                bestLag = lag;
            }
        }

        return BeatsPerMinute(bestLag, sampleRate);
    }

    // convert.tempo_frequencies for one lag bin (lag 0 is skipped by the callers).
    private static double BeatsPerMinute(int lag, int sampleRate) => SecondsPerMinute * sampleRate / (HopLength * lag);

    // feature.tempogram averaged over time: each frame is the onset strength in a Hann window (centred, with the ends
    // ramped down to 0), its autocorrelation divided by its maximum.
    private static double[] MeanTempogram(double[] strength, int windowLength, CancellationToken cancellation)
    {
        int edge = windowLength / 2;
        double[] padded = RampPad(strength, edge);
        double[] window = [.. Enumerable.Range(0, windowLength).Select(index => 0.5 - (0.5 * Math.Cos(2 * Math.PI * index / windowLength)))];
        int fftSize = Fft.NextPowerOfTwo((2 * windowLength) - 1);
        double[] mean = new double[windowLength];
        for (int frame = 0; frame < strength.Length; frame++)
        {
            cancellation.ThrowIfCancellationRequested();
            double[] correlation = Autocorrelate(padded, frame, window, fftSize);
            double largest = correlation.Max(Math.Abs);
            double divisor = largest < Tiny ? 1 : largest;
            for (int lag = 0; lag < windowLength; lag++)
            {
                mean[lag] += correlation[lag] / divisor / strength.Length;
            }
        }

        return mean;
    }

    // np.pad(mode="linear_ramp", end_values=0): the ends ramp from 0 up to the first and last value.
    private static double[] RampPad(double[] values, int width)
    {
        double[] padded = new double[values.Length + (2 * width)];
        for (int index = 0; index < width; index++)
        {
            padded[index] = values[0] * index / width;
            padded[padded.Length - 1 - index] = values[^1] * index / width;
        }

        Array.Copy(values, 0, padded, width, values.Length);
        return padded;
    }

    // core.autocorrelate of one windowed frame: the inverse transform of the power spectrum, which for a real, symmetric
    // spectrum is the forward transform again (up to the length, which the maximum normalisation removes).
    private static double[] Autocorrelate(double[] padded, int start, double[] window, int fftSize)
    {
        double[] real = new double[fftSize];
        double[] imaginary = new double[fftSize];
        for (int index = 0; index < window.Length; index++)
        {
            real[index] = padded[start + index] * window[index];
        }

        Fft.Transform(real, imaginary);
        for (int bin = 0; bin < fftSize; bin++)
        {
            real[bin] = (real[bin] * real[bin]) + (imaginary[bin] * imaginary[bin]);
            imaginary[bin] = 0;
        }

        Fft.Transform(real, imaginary);
        return real[..window.Length];
    }

    // __beat_tracker: the beat frames for a tempo.
    private static int[] BeatFrames(double[] strength, double bpm, double frameRate, CancellationToken cancellation)
    {
        int framesPerBeat = (int)Math.Round(frameRate * SecondsPerMinute / bpm);
        double[] localScore = LocalScore(Normalise(strength), framesPerBeat);
        (int[] backlink, double[] cumulative) = FollowBeats(localScore, framesPerBeat, cancellation);

        bool[] isBeat = new bool[strength.Length];
        for (int frame = LastBeat(cumulative); frame >= 0; frame = backlink[frame])
        {
            isBeat[frame] = true;
        }

        return Trim(localScore, isBeat);
    }

    // __normalize_onsets: divide by the standard deviation (n - 1).
    private static double[] Normalise(double[] strength)
    {
        double mean = strength.Average();
        double variance = strength.Sum(value => (value - mean) * (value - mean)) / (strength.Length - 1);
        double divisor = Math.Sqrt(variance) + Tiny;
        return [.. strength.Select(value => value / divisor)];
    }

    // __beat_local_score: a same-mode convolution with a Gaussian one beat wide (librosa's loop leaves out the very first
    // value of the envelope, so does this).
    private static double[] LocalScore(double[] strength, int framesPerBeat)
    {
        double[] window = [.. Enumerable.Range(-framesPerBeat, (2 * framesPerBeat) + 1)
            .Select(offset => Math.Exp(-0.5 * Math.Pow(offset * WindowSpread / framesPerBeat, 2)))];
        double[] score = new double[strength.Length];
        for (int frame = 0; frame < strength.Length; frame++)
        {
            int firstTap = Math.Max(0, frame + framesPerBeat - strength.Length + 1);
            int endTap = Math.Min(frame + framesPerBeat, window.Length);
            for (int tap = firstTap; tap < endTap; tap++)
            {
                score[frame] += window[tap] * strength[frame + framesPerBeat - tap];
            }
        }

        return score;
    }

    // __beat_track_dp: the best earlier beat for every frame, penalising gaps that differ from one beat (in log scale).
    private static (int[] Backlink, double[] Cumulative) FollowBeats(double[] localScore, int framesPerBeat, CancellationToken cancellation)
    {
        double firstBeatThreshold = FirstBeatShare * localScore.Max();
        int[] backlink = new int[localScore.Length];
        double[] cumulative = new double[localScore.Length];
        backlink[0] = -1;
        cumulative[0] = localScore[0];
        bool firstBeat = true;
        int nearest = (int)Math.Round(framesPerBeat / 2.0);
        int farthest = (2 * framesPerBeat) + 1;
        for (int frame = 0; frame < localScore.Length; frame++)
        {
            cancellation.ThrowIfCancellationRequested();
            double bestScore = double.NegativeInfinity;
            int bestLocation = -1;
            for (int location = frame - nearest; location > frame - farthest && location >= 0; location--)
            {
                double gapError = Math.Log(frame - location) - Math.Log(framesPerBeat);
                double score = cumulative[location] - (Tightness * gapError * gapError);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestLocation = location;
                }
            }

            cumulative[frame] = bestLocation >= 0 ? localScore[frame] + bestScore : localScore[frame];
            if (firstBeat && localScore[frame] < firstBeatThreshold)
            {
                backlink[frame] = -1;
                continue;
            }

            backlink[frame] = bestLocation;
            firstBeat = false;
        }

        return (backlink, cumulative);
    }

    // __last_beat: the last local maximum of the cumulative score that reaches half the median of the local maxima.
    private static int LastBeat(double[] cumulative)
    {
        bool[] isLocalMaximum = LocalMaxima(cumulative);
        double[] maxima = [.. cumulative.Where((_, frame) => isLocalMaximum[frame])];
        double threshold = maxima.Length == 0 ? 0 : LastBeatShare * Median(maxima);
        for (int frame = cumulative.Length - 1; frame >= 0; frame--)
        {
            if (isLocalMaximum[frame] && cumulative[frame] >= threshold)
            {
                return frame;
            }
        }

        return cumulative.Length - 1;
    }

    // util.localmax (the first value never counts: librosa's stencil leaves it False).
    private static bool[] LocalMaxima(double[] values)
    {
        bool[] result = new bool[values.Length];
        for (int index = 1; index < values.Length - 1; index++)
        {
            result[index] = values[index] > values[index - 1] && values[index] >= values[index + 1];
        }

        result[^1] = values.Length > 1 && values[^1] > values[^2];
        return result;
    }

    // __trim_beats: drop the leading and trailing frames whose score is at most half the RMS of the smoothed beat scores.
    private static int[] Trim(double[] localScore, bool[] isBeat)
    {
        double[] beatScores = [.. localScore.Where((_, frame) => isBeat[frame])];
        double[] smoothed = SmoothSameMode(beatScores, localScore.Length);
        double threshold = TrimShare * Math.Sqrt(smoothed.Sum(value => value * value) / smoothed.Length);
        bool[] kept = [.. isBeat];
        for (int frame = 0; frame < kept.Length && localScore[frame] <= threshold; frame++)
        {
            kept[frame] = false;
        }

        for (int frame = kept.Length - 1; frame >= 0 && localScore[frame] <= threshold; frame--)
        {
            kept[frame] = false;
        }

        return [.. Enumerable.Range(0, kept.Length).Where(frame => kept[frame])];
    }

    // np.convolve(scores, hanning(5))[2 : length + 2]
    private static double[] SmoothSameMode(double[] scores, int length)
    {
        int middle = TrimWindow.Length / 2;
        int fullLength = scores.Length + TrimWindow.Length - 1;
        double[] full = new double[fullLength];
        for (int index = 0; index < scores.Length; index++)
        {
            for (int tap = 0; tap < TrimWindow.Length; tap++)
            {
                full[index + tap] += scores[index] * TrimWindow[tap];
            }
        }

        return full[middle..Math.Min(length + middle, fullLength)];
    }

    private static double Median(double[] values) => OnsetDetector.Median(values);
}
