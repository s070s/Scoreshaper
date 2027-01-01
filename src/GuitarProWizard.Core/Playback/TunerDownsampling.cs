namespace GuitarProWizard.Core.Playback;

/// <summary>Brings a fast microphone's sound down before the Tuner searches it for a pitch.</summary>
public static class TunerDownsampling
{
    private const int LowestSearchRate = 44100;

    /// <summary>How many samples become one: 1 up to 48 kHz, 2 at 88.2 and 96, 4 at 176.4 and 192, 8 at 384.</summary>
    public static int Factor(int sampleRate) => Math.Max(1, sampleRate / LowestSearchRate);

    /// <summary>The average of each group of <paramref name="factor"/> samples; samples left over at the end are dropped.</summary>
    public static float[] Averaged(ReadOnlySpan<float> samples, int factor)
    {
        var averaged = new float[samples.Length / factor];
        for (int index = 0; index < averaged.Length; index++)
        {
            float sum = 0;
            foreach (float sample in samples.Slice(index * factor, factor))
            {
                sum += sample;
            }

            averaged[index] = sum / factor;
        }

        return averaged;
    }
}
