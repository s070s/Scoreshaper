namespace GuitarProWizard.Core.Audio;

/// <summary>
/// The sound the Tuner reads: the last <see cref="TunerPitch.FrameLength"/> samples of every input of the recording device, and which input is listened to. A guitar is often in input 2
/// of an audio interface. It starts with input 1 and keeps the chosen one until another is clearly louder. Each input has its own samples, so one reading never mixes two.
/// </summary>
public sealed class TunerInput
{
    // Another input is taken when it has this many times the energy (6 dB) of the chosen one over a whole frame, so two microphones about as loud do not take turns.
    private const double ClearlyLouderEnergy = 4;

    // An interface may record at 192 kHz, and the work of one reading grows with the square of the rate: a faster sound is averaged down to about this.
    private const int LowestThinnedRate = 44100;

    private readonly int channelCount;
    private readonly int thinning;
    private readonly float[][] frames;
    private readonly double[] sums;
    private int summed;
    private int filled;

    public TunerInput(int sampleRate, int channelCount)
    {
        this.channelCount = channelCount;
        thinning = Math.Max(1, sampleRate / LowestThinnedRate);
        SampleRate = sampleRate / thinning;
        frames = [.. Enumerable.Range(0, channelCount).Select(_ => new float[TunerPitch.FrameLength(SampleRate)])];
        sums = new double[channelCount];
    }

    /// <summary>The input listened to, counted from 0.</summary>
    public int Channel { get; private set; }

    /// <summary>The samples a second of what <see cref="Pitch"/> reads; lower than the device's for a fast one.</summary>
    public int SampleRate { get; }

    /// <summary>True once a whole frame of sound has arrived.</summary>
    public bool IsFull => filled == frames[0].Length;

    /// <summary>True when every input holds nothing but zeros.</summary>
    public bool IsSilent => frames.All(frame => frame.All(sample => sample == 0));

    /// <summary>Takes the next sound of the device: one sample of each input after the other.</summary>
    public void Add(ReadOnlySpan<float> interleaved)
    {
        float[][] blocks = Thinned(interleaved);
        for (int channel = 0; channel < channelCount; channel++)
        {
            Append(frames[channel], blocks[channel]);
        }

        filled = Math.Min(frames[0].Length, filled + blocks[0].Length);
        ChooseChannel();
    }

    /// <summary>The pitch in hertz on the chosen input, or null when no clear note is heard.</summary>
    public double? Pitch() => TunerPitch.Find(frames[Channel], SampleRate);

    /// <summary>The sound of each input by itself, averaged down where the device is fast.</summary>
    private float[][] Thinned(ReadOnlySpan<float> interleaved)
    {
        int count = interleaved.Length / channelCount;
        int length = (summed + count) / thinning;
        float[][] blocks = [.. Enumerable.Range(0, channelCount).Select(_ => new float[length])];
        int written = 0;
        for (int index = 0; index < count; index++)
        {
            for (int channel = 0; channel < channelCount; channel++)
            {
                sums[channel] += interleaved[(index * channelCount) + channel];
            }

            summed++;
            if (summed == thinning)
            {
                TakeAverages(blocks, written++);
            }
        }

        return blocks;
    }

    private void TakeAverages(float[][] blocks, int index)
    {
        for (int channel = 0; channel < channelCount; channel++)
        {
            blocks[channel][index] = (float)(sums[channel] / thinning);
            sums[channel] = 0;
        }

        summed = 0;
    }

    private static void Append(float[] frame, float[] block)
    {
        int taken = Math.Min(block.Length, frame.Length);
        Array.Copy(frame, taken, frame, 0, frame.Length - taken);
        Array.Copy(block, block.Length - taken, frame, frame.Length - taken, taken);
    }

    private void ChooseChannel()
    {
        if (!IsFull || channelCount == 1)
        {
            return;
        }

        double[] energies = [.. frames.Select(Energy)];
        int loudest = Array.IndexOf(energies, energies.Max());
        bool isLoudEnoughForANote = Math.Sqrt(energies[loudest] / frames[0].Length) >= TunerPitch.QuietLevel;
        if (isLoudEnoughForANote && energies[loudest] >= ClearlyLouderEnergy * energies[Channel])
        {
            Channel = loudest;
        }
    }

    private static double Energy(float[] frame)
    {
        double sumOfSquares = 0;
        foreach (float sample in frame)
        {
            sumOfSquares += sample * (double)sample;
        }

        return sumOfSquares;
    }
}
