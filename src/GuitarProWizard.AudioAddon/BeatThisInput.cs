// Follows beat_this (CPJKU/beat_this, MIT licence, commit b95c8ab0, see release/model-sources.md): preprocessing.py LogMelSpect (the
// torchaudio MelSpectrogram with sample rate 22050, n_fft 1024, hop 441, 30 to 11000 Hz, 128 mel bins, Slaney scale, power 1,
// "frame_length" normalisation, then log1p(1000 x)) and inference.py split_piece / aggregate_prediction (chunks of 1500 frames,
// 6 border frames, the last chunk moved back to end at the end, the earlier chunk wins where two overlap).
namespace GuitarProWizard.AudioAddon;

/// <summary>What beat_this says about a whole sound, one logit per frame (50 frames a second): positive means a beat (or a downbeat) there.</summary>
public sealed record BeatThisFrames(float[] Beat, float[] Downbeat);

/// <summary>
/// Makes the beat_this input from a sound and runs the model over it. The input is the log-mel spectrogram the model was trained
/// on (50 frames a second, 128 values each), made with the existing <see cref="Fft"/>. The model was trained on 30-second excerpts, so
/// a longer sound is cut into chunks of 1,500 frames that overlap by 12 frames; the 6 frames at each end of a chunk are dropped from
/// its answer (the model is not trained there) and the pieces are laid end to end. Only one chunk is copied at a time.
/// </summary>
public static class BeatThisInput
{
    public const int ModelSampleRate = 22050;
    public const int FftSize = 1024;
    public const int HopSamples = 441;
    public const int MelBins = 128;
    public const double LowestHertz = 30;
    public const double HighestHertz = 11000;
    public const double LogMultiplier = 1000;
    public const int FramesPerSecond = ModelSampleRate / HopSamples;

    /// <summary>The frames the model was trained on and each chunk holds (30 seconds).</summary>
    public const int ChunkFrames = 1500;

    /// <summary>The frames at each end of a chunk's answer that are not used.</summary>
    public const int BorderFrames = 6;

    public const string InputName = "spectrogram";
    public const string BeatOutputName = "beat";
    public const string DownbeatOutputName = "downbeat";

    private const int FftBins = (FftSize / 2) + 1;
    private const double MelSpacingHertz = 200.0 / 3; // the Slaney scale is linear up to 1000 Hz
    private const double MelLogStartHertz = 1000;
    private const double MelLogStartMel = MelLogStartHertz / MelSpacingHertz;
    private const double SilenceLogit = -1000; // what torch fills the answer with before the chunks are laid in

    // The weights of every mel bin: the first FFT bin they apply to and the triangle's values from there.
    private static readonly Lazy<(int First, double[] Weights)[]> MelFilters = new(MakeMelFilters);

    // torch.hann_window(1024): the periodic one.
    private static readonly Lazy<double[]> Window = new(() => [.. Enumerable.Range(0, FftSize).Select(index => 0.5 - (0.5 * Math.Cos(2 * Math.PI * index / FftSize)))]);

    /// <summary>The frames of a sound of this many samples at 22,050 Hz: one per 441 samples, plus one (the frames are centred).</summary>
    public static int FrameCount(int sampleCount) => 1 + (sampleCount / HopSamples);

    /// <summary>The time in seconds of a frame.</summary>
    public static double FrameToSeconds(double frame) => frame / FramesPerSecond;

    /// <summary>The first frame of each chunk (the first is before the sound: its border frames are silence). The last one is moved back so it ends where the sound ends.</summary>
    public static int[] ChunkStarts(int frameCount)
    {
        int step = ChunkFrames - (2 * BorderFrames);
        var starts = new List<int>();
        for (int start = -BorderFrames; start < frameCount - BorderFrames; start += step)
        {
            starts.Add(start);
        }

        if (frameCount > step && starts.Count > 0)
        {
            starts[^1] = frameCount - (ChunkFrames - BorderFrames);
        }

        return [.. starts];
    }

    /// <summary>The log-mel spectrogram, frame after frame (<see cref="MelBins"/> values each), of a mono sound at 22,050 Hz.</summary>
    public static float[] LogMelSpectrogram(float[] samples, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(samples);

        int frameCount = FrameCount(samples.Length);
        samples = samples.Length == 0 ? new float[1] : samples; // an empty sound is one frame of silence
        float[] result = new float[frameCount * MelBins];
        double[] window = Window.Value;
        (int First, double[] Weights)[] filters = MelFilters.Value;
        double[] real = new double[FftSize];
        double[] imaginary = new double[FftSize];
        double[] magnitude = new double[FftBins];
        double scale = 1.0 / Math.Sqrt(FftSize); // normalized="frame_length"

        for (int frame = 0; frame < frameCount; frame++)
        {
            cancellation.ThrowIfCancellationRequested();
            int firstSample = (frame * HopSamples) - (FftSize / 2);
            for (int index = 0; index < FftSize; index++)
            {
                real[index] = samples[ReflectedIndex(firstSample + index, samples.Length)] * window[index];
                imaginary[index] = 0;
            }

            Fft.Transform(real, imaginary);
            for (int bin = 0; bin < FftBins; bin++)
            {
                magnitude[bin] = Math.Sqrt((real[bin] * real[bin]) + (imaginary[bin] * imaginary[bin])) * scale;
            }

            for (int mel = 0; mel < MelBins; mel++)
            {
                (int first, double[] weights) = filters[mel];
                double sum = 0;
                for (int offset = 0; offset < weights.Length; offset++)
                {
                    sum += magnitude[first + offset] * weights[offset];
                }

                result[(frame * MelBins) + mel] = (float)Math.Log(1 + (LogMultiplier * sum));
            }
        }

        return result;
    }

    /// <summary>
    /// Runs the model over the whole sound. <paramref name="chunkDone"/> gets (chunks done, chunks in all) after each chunk; the token is
    /// checked before each chunk, so a stop ends the run within the time of one chunk.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static BeatThisFrames Run(OnnxModel model, AudioSamples audio, Action<int, int>? chunkDone = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(audio);

        float[] samples = audio.SampleRate == ModelSampleRate
            ? audio.Samples
            : Resampler.Resample(audio.Samples, audio.SampleRate, ModelSampleRate, cancellation);
        float[] spectrogram = LogMelSpectrogram(samples, cancellation);
        int frameCount = spectrogram.Length / MelBins;
        int[] starts = ChunkStarts(frameCount);
        float[] beat = Enumerable.Repeat((float)SilenceLogit, frameCount).ToArray();
        float[] downbeat = Enumerable.Repeat((float)SilenceLogit, frameCount).ToArray();
        int nextFrame = 0; // the earlier chunk wins where two overlap, so a later chunk only fills what is still empty

        for (int chunkIndex = 0; chunkIndex < starts.Length; chunkIndex++)
        {
            cancellation.ThrowIfCancellationRequested();
            int start = starts[chunkIndex];
            float[] chunk = Chunk(spectrogram, frameCount, start, out int chunkLength);
            IReadOnlyDictionary<string, float[]> answer = model.Run(InputName, chunk, [1, chunkLength, MelBins]);

            int keptFirst = Math.Max(start + BorderFrames, nextFrame);
            int keptEnd = Math.Min(start + chunkLength - BorderFrames, frameCount);
            for (int frame = keptFirst; frame < keptEnd; frame++)
            {
                int inAnswer = frame - start;
                beat[frame] = answer[BeatOutputName][inAnswer];
                downbeat[frame] = answer[DownbeatOutputName][inAnswer];
            }

            nextFrame = Math.Max(nextFrame, keptEnd);
            chunkDone?.Invoke(chunkIndex + 1, starts.Length);
        }

        return new BeatThisFrames(beat, downbeat);
    }

    // The frames of one chunk; what lies before the sound, and the border after its end, is zeros.
    private static float[] Chunk(float[] spectrogram, int frameCount, int start, out int chunkLength)
    {
        int copyFrom = Math.Max(start, 0);
        int copyTo = Math.Min(start + ChunkFrames, frameCount);
        int before = Math.Max(0, -start);
        int after = Math.Max(0, Math.Min(BorderFrames, start + ChunkFrames - frameCount));
        chunkLength = before + (copyTo - copyFrom) + after;

        float[] chunk = new float[chunkLength * MelBins];
        Array.Copy(spectrogram, copyFrom * MelBins, chunk, before * MelBins, (copyTo - copyFrom) * MelBins);
        return chunk;
    }

    // torch.stft's pad_mode "reflect": the sound is mirrored around its first and last sample (without repeating them).
    private static int ReflectedIndex(int index, int length)
    {
        if (length == 1)
        {
            return 0;
        }

        int period = 2 * (length - 1);
        int wrapped = ((index % period) + period) % period;
        return wrapped < length ? wrapped : period - wrapped;
    }

    // torchaudio.functional.melscale_fbanks(513, 30, 11000, 128, 22050, norm=None, mel_scale="slaney"), worked out in double and kept only where not zero.
    private static (int First, double[] Weights)[] MakeMelFilters()
    {
        double lowestMel = HertzToMel(LowestHertz);
        double highestMel = HertzToMel(HighestHertz);
        double[] edges = new double[MelBins + 2];
        for (int index = 0; index < edges.Length; index++)
        {
            edges[index] = MelToHertz(lowestMel + ((highestMel - lowestMel) * index / (MelBins + 1)));
        }

        double binHertz = (double)ModelSampleRate / 2 / (FftBins - 1);
        var filters = new (int First, double[] Weights)[MelBins];
        for (int mel = 0; mel < MelBins; mel++)
        {
            double[] full = new double[FftBins];
            for (int bin = 0; bin < FftBins; bin++)
            {
                double hertz = bin * binHertz;
                double rising = (hertz - edges[mel]) / (edges[mel + 1] - edges[mel]);
                double falling = (edges[mel + 2] - hertz) / (edges[mel + 2] - edges[mel + 1]);
                full[bin] = Math.Max(0, Math.Min(rising, falling));
            }

            int first = Array.FindIndex(full, weight => weight > 0);
            int last = Array.FindLastIndex(full, weight => weight > 0);
            filters[mel] = first < 0 ? (0, []) : (first, full[first..(last + 1)]);
        }

        return filters;
    }

    private static double HertzToMel(double hertz) =>
        hertz < MelLogStartHertz
            ? hertz / MelSpacingHertz
            : MelLogStartMel + (Math.Log(hertz / MelLogStartHertz) / (Math.Log(6.4) / 27));

    private static double MelToHertz(double mel) =>
        mel < MelLogStartMel
            ? mel * MelSpacingHertz
            : MelLogStartHertz * Math.Exp(Math.Log(6.4) / 27 * (mel - MelLogStartMel));
}
