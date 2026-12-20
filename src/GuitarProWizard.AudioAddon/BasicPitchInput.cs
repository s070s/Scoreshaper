using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// What Basic Pitch says about a whole sound, one row per frame (256 samples, 11.6 ms): how strongly each of the 88 piano notes
/// (from A0, MIDI 21) sounds, and how likely a note starts. Both arrays are flat, frame by frame.
/// </summary>
public sealed record BasicPitchFrames(float[] Notes, float[] Onsets, int FrameCount);

/// <summary>
/// Feeds a sound to the Basic Pitch model and joins the answers. The model takes exactly 2 seconds (43,844 samples at 22,050 Hz,
/// mono, no loudness change: it was trained on normal levels), so a longer sound is cut into windows that overlap by about 1 second.
/// Each window's answer is blurred at both ends, so only its middle frames are kept and the pieces are laid end to end: the
/// joined answer is one picture of the whole sound, and a note that crosses a join is still one note when the notes are made from it.
/// Only one window of samples is copied at a time; the result holds two small arrays of frames.
/// </summary>
public static class BasicPitchInput
{
    public const int ModelSampleRate = 22050;
    public const int WindowSamples = 43844;
    public const int FrameSamples = 256;
    public const int WindowFrames = 172;
    public const int NoteBins = 88;
    public const int LowestMidi = 21;

    /// <summary>The frames kept from each window: its middle ones. The windows start this many frames apart.</summary>
    public const int KeptFrames = 85;

    /// <summary>The blurred frames dropped before the kept ones; the window starts this many frames before its first kept frame.</summary>
    public const int EdgeFrames = (WindowFrames - KeptFrames) / 2;

    public const string InputName = "serving_default_input_2:0";
    public const string NoteOutputName = "StatefulPartitionedCall:1";
    public const string OnsetOutputName = "StatefulPartitionedCall:2";

    private const int HopSamples = KeptFrames * FrameSamples;

    /// <summary>The overlap of two windows in seconds (a little over 1 second).</summary>
    public static double OverlapSeconds => (double)(WindowSamples - HopSamples) / ModelSampleRate;

    /// <summary>How many windows a sound of this many samples (at the model's rate) needs.</summary>
    public static int WindowCount(int sampleCount) => (FrameCount(sampleCount) + KeptFrames - 1) / KeptFrames;

    /// <summary>The frames of a sound of this many samples: one per 256 samples, at least one.</summary>
    public static int FrameCount(int sampleCount) => Math.Max(1, sampleCount / FrameSamples);

    /// <summary>The time in seconds of a frame.</summary>
    public static double FrameToSeconds(int frame) => (double)frame * FrameSamples / ModelSampleRate;

    /// <summary>
    /// Runs the model over the whole sound. <paramref name="windowDone"/> gets (windows done, windows in all) after each window; the
    /// token is checked before each window, so a stop ends the run within the time of one window.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static BasicPitchFrames Run(OnnxModel model, AudioSamples audio, Action<int, int>? windowDone = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(audio);

        float[] samples = audio.SampleRate == ModelSampleRate
            ? audio.Samples
            : Resampler.Resample(audio.Samples, audio.SampleRate, ModelSampleRate, cancellation);
        int frameCount = FrameCount(samples.Length);
        int windowCount = WindowCount(samples.Length);
        float[] notes = new float[frameCount * NoteBins];
        float[] onsets = new float[frameCount * NoteBins];
        float[] window = new float[WindowSamples];

        for (int windowIndex = 0; windowIndex < windowCount; windowIndex++)
        {
            cancellation.ThrowIfCancellationRequested();
            FillWindow(window, samples, windowIndex);
            IReadOnlyDictionary<string, float[]> answer = model.Run(InputName, window, [1, WindowSamples, 1]);
            KeepMiddleFrames(answer[NoteOutputName], notes, windowIndex, frameCount);
            KeepMiddleFrames(answer[OnsetOutputName], onsets, windowIndex, frameCount);
            windowDone?.Invoke(windowIndex + 1, windowCount);
        }

        return new BasicPitchFrames(notes, onsets, frameCount);
    }

    // The window's first sample is EdgeFrames before the first frame it keeps; what lies outside the sound is silence.
    private static void FillWindow(float[] window, float[] samples, int windowIndex)
    {
        long firstSample = ((long)windowIndex * HopSamples) - (EdgeFrames * FrameSamples);
        long copyFrom = Math.Max(0, firstSample);
        long copyTo = Math.Min(samples.Length, firstSample + WindowSamples);
        Array.Clear(window);
        if (copyTo > copyFrom)
        {
            Array.Copy(samples, copyFrom, window, copyFrom - firstSample, copyTo - copyFrom);
        }
    }

    private static void KeepMiddleFrames(float[] answer, float[] joined, int windowIndex, int frameCount)
    {
        for (int kept = 0; kept < KeptFrames; kept++)
        {
            int frame = (windowIndex * KeptFrames) + kept;
            if (frame >= frameCount)
            {
                return;
            }

            Array.Copy(answer, (EdgeFrames + kept) * NoteBins, joined, frame * NoteBins, NoteBins);
        }
    }
}
