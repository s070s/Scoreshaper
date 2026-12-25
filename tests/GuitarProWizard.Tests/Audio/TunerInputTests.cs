using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-QB-C12-B05 and B07: which input of an audio interface the Tuner listens to, on made sample blocks (no sound device).</summary>
public sealed class TunerInputTests
{
    private const int Rate = 48000;
    private const int BlockFrames = 480;
    private const double Hertz = 110;

    [Fact]
    public void SilenceOnTheFirstInput_AndAToneOnTheSecond_GivesTheTone()
    {
        var input = new TunerInput(Rate, 2);

        List<double?> readings = Play(input, Rate / 2, _ => 0, time => Tone(time, 0.3));

        Assert.Equal(1, input.Channel);
        Assert.InRange(CentsFromTheTone(readings[^1]!.Value), -1, 1);
    }

    [Fact]
    public void TwoEquallyLoudInputs_KeepTheFirst_AndEveryReadingIsWithinOneCent()
    {
        var input = new TunerInput(Rate, 2);

        List<double?> readings = Play(input, Rate, time => Tone(time, 0.3), time => Tone(time - 0.00015, 0.3));

        Assert.Equal(0, input.Channel);
        Assert.All(readings, reading => Assert.InRange(CentsFromTheTone(reading!.Value), -1, 1));
    }

    [Theory]
    [InlineData(0.15, 0)]
    [InlineData(0.25, 1)]
    public void OnlyAClearlyLouderInput_IsTaken(double secondLoudness, int expected)
    {
        var input = new TunerInput(Rate, 2);

        Play(input, Rate / 2, time => Tone(time, 0.1), time => Tone(time, secondLoudness));

        Assert.Equal(expected, input.Channel);
    }

    [Fact]
    public void RoomNoiseBetweenTwoNotes_ChangesNothing()
    {
        var input = new TunerInput(Rate, 2);
        var random = new Random(7);
        Play(input, Rate / 2, _ => 0, time => Tone(time, 0.3));
        Assert.Equal(1, input.Channel);

        Play(input, Rate / 2, _ => (random.NextDouble() - 0.5) * 0.008, _ => 0);

        Assert.Equal(1, input.Channel);
        List<double?> second = Play(input, Rate / 2, _ => 0, time => Tone(time, 0.3));
        Assert.InRange(CentsFromTheTone(second[^1]!.Value), -1, 1);
    }

    [Fact]
    public void AFastInterface_IsThinnedOut_SoTheWorkStaysSmall()
    {
        var input = new TunerInput(192000, 1);

        for (int block = 0; block < 100; block++)
        {
            input.Add(Enumerable.Range(block * 1920, 1920).Select(index => (float)Tone(index / 192000.0, 0.3)).ToArray());
        }

        Assert.Equal(48000, input.SampleRate);
        Assert.InRange(CentsFromTheTone(input.Pitch()!.Value), -1, 1);
    }

    [Fact]
    public void NothingButZerosOnEveryInput_IsSilence()
    {
        var input = new TunerInput(Rate, 2);
        Play(input, Rate / 2, _ => 0, _ => 0);
        Assert.True(input.IsSilent);

        Play(input, Rate / 2, _ => 0, time => Tone(time, 0.001));

        Assert.False(input.IsSilent);
    }

    private static double Tone(double seconds, double loudness) => loudness * Math.Sin(2 * Math.PI * Hertz * seconds);

    private static double CentsFromTheTone(double found) => 1200 * Math.Log2(found / Hertz);

    /// <summary>Feeds two inputs block by block, as a sound card does, and returns the reading after each block once a whole frame is there.</summary>
    private static List<double?> Play(TunerInput input, int frames, Func<double, double> first, Func<double, double> second)
    {
        var readings = new List<double?>();
        for (int start = 0; start < frames; start += BlockFrames)
        {
            float[] block = new float[BlockFrames * 2];
            for (int index = 0; index < BlockFrames; index++)
            {
                double seconds = (start + index) / (double)Rate;
                block[index * 2] = (float)first(seconds);
                block[(index * 2) + 1] = (float)second(seconds);
            }

            input.Add(block);
            if (input.IsFull)
            {
                readings.Add(input.Pitch());
            }
        }

        return readings;
    }
}
