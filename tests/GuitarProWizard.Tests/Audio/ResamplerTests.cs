using GuitarProWizard.AudioAddon;

namespace GuitarProWizard.Tests.Audio;

/// <summary>The windowed-sinc resampler: pitch, length and level of sines, the stopband, and the no-change case.</summary>
public sealed class ResamplerTests
{
    private const int OutputRate = AudioFile.SampleRate;
    private const double Seconds = 2;
    private const double Amplitude = 0.5;
    private const double EdgeSeconds = 0.1; // the filter sees silence beyond the ends, so the ends are left out
    private const double MaxLevelErrorDecibels = 0.1;
    private const double MaxSampleError = 1e-3;
    private const double MinStopbandDecibels = 60;

    private static float[] Sine(double hertz, int rate)
    {
        float[] samples = new float[(int)(Seconds * rate)];
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] = (float)(Amplitude * Math.Sin(2 * Math.PI * hertz * index / rate));
        }

        return samples;
    }

    private static double RmsDecibels(float[] samples, int rate)
    {
        int edge = (int)(EdgeSeconds * rate);
        double sum = 0;
        for (int index = edge; index < samples.Length - edge; index++)
        {
            sum += samples[index] * samples[index];
        }

        return 10 * Math.Log10(sum / (samples.Length - (2 * edge)));
    }

    [Theory]
    [InlineData(44100, 1000)]
    [InlineData(44100, 9000)]
    [InlineData(48000, 440)]
    [InlineData(48000, 9000)]
    [InlineData(32000, 3000)]
    [InlineData(96000, 5000)]
    [InlineData(16000, 1000)] // upsampling takes the general path too
    public void Sine_KeepsItsPitchLengthAndLevel(int inputRate, double hertz)
    {
        float[] output = Resampler.Resample(Sine(hertz, inputRate), inputRate, OutputRate);

        Assert.Equal((int)(Seconds * inputRate) * (long)OutputRate / inputRate, output.Length);
        float[] expected = Sine(hertz, OutputRate);
        int edge = (int)(EdgeSeconds * OutputRate);
        for (int index = edge; index < output.Length - edge; index++)
        {
            Assert.InRange(Math.Abs(output[index] - expected[index]), 0, MaxSampleError);
        }

        Assert.InRange(Math.Abs(RmsDecibels(output, OutputRate) - RmsDecibels(expected, OutputRate)), 0, MaxLevelErrorDecibels);
    }

    [Fact]
    public void ToneAboveHalfTheOutputRate_IsAtLeastSixtyDecibelsDown()
    {
        float[] input = Sine(15000, 44100);

        float[] output = Resampler.Resample(input, 44100, OutputRate);

        double drop = RmsDecibels(input, 44100) - RmsDecibels(output, OutputRate);
        Assert.True(drop >= MinStopbandDecibels, $"only {drop:F1} dB down");
    }

    [Fact]
    public void SameRate_PassesThroughUnchanged()
    {
        float[] input = Sine(1000, OutputRate);

        float[] output = Resampler.Resample(input, OutputRate, OutputRate);

        Assert.Equal(input, output);
    }
}
