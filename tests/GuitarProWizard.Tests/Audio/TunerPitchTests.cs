using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-ED4-TUNER-PITCH: the Tuner's pitch finding on made sine and guitar-like waves (no sound device), within 3 cents from 70 to 1000 Hz.</summary>
public sealed class TunerPitchTests
{
    private const double MostCents = 3;

    // The open strings of a guitar and a bass, then notes up the neck to 1000 Hz.
    private static readonly double[] Pitches = [70, 82.41, 98, 110, 146.83, 196, 246.94, 329.63, 440, 523.25, 659.26, 880, 987.77, 1000];

    // How loud each harmonic is, the fundamental first: a plucked string, a string with a weak fundamental, and a bright one.
    private static readonly double[][] Voices =
    [
        [1],
        [1, 0.6, 0.4, 0.3, 0.2, 0.1],
        [0.35, 1, 0.8, 0.5, 0.25],
        [1, 0.9, 0.9, 0.8, 0.7, 0.6, 0.5, 0.4],
    ];

    public static TheoryData<int, double, int> Cases()
    {
        var data = new TheoryData<int, double, int>();
        foreach (int rate in new[] { 44100, 48000 })
        {
            foreach (double hertz in Pitches)
            {
                for (int voice = 0; voice < Voices.Length; voice++)
                {
                    data.Add(rate, hertz, voice);
                }
            }
        }

        return data;
    }

    private static float[] Tone(double hertz, double[] harmonics, int rate, double phase = 0.3)
    {
        float[] samples = new float[TunerPitch.FrameLength(rate)];
        double loudest = harmonics.Sum();
        for (int index = 0; index < samples.Length; index++)
        {
            double sum = 0;
            for (int number = 0; number < harmonics.Length; number++)
            {
                sum += harmonics[number] * Math.Sin((2 * Math.PI * hertz * (number + 1) * index / rate) + phase + number);
            }

            samples[index] = (float)(0.5 * sum / loudest);
        }

        return samples;
    }

    private static double CentsBetween(double found, double expected) => 1200 * Math.Log2(found / expected);

    [Theory]
    [MemberData(nameof(Cases))]
    public void ASteadyTone_IsFoundWithin3Cents(int rate, double hertz, int voice)
    {
        double? found = TunerPitch.Find(Tone(hertz, Voices[voice], rate), rate);

        Assert.NotNull(found);
        Assert.InRange(CentsBetween(found.Value, hertz), -MostCents, MostCents);
    }

    [Theory]
    [InlineData(30.87)]
    [InlineData(41.2)]
    [InlineData(55)]
    public void ABassStringBelow70Hz_IsFoundWithin3Cents(double hertz)
    {
        double? found = TunerPitch.Find(Tone(hertz, Voices[1], 48000), 48000);

        Assert.NotNull(found);
        Assert.InRange(CentsBetween(found.Value, hertz), -MostCents, MostCents);
    }

    [Theory]
    [InlineData(29.14)]
    [InlineData(27.5)]
    [InlineData(25.96)]
    [InlineData(24.5)]
    [InlineData(21.83)]
    [InlineData(20.60)]
    public void TheLowestStringOfALowBass_IsFoundWithin5Cents(double hertz)
    {
        double? found = TunerPitch.Find(Tone(hertz, Voices[1], 48000), 48000);

        Assert.NotNull(found);
        Assert.InRange(CentsBetween(found.Value, hertz), -5, 5);
    }

    // A string sound exactly in tune with even hiss so many decibels below it: 24 notes, each at another place of its wave.
    private static List<double> CentsOfNotesInHiss(double hertz, double decibelsBelow)
    {
        var random = new Random(7);
        var cents = new List<double>();
        for (int note = 0; note < 24; note++)
        {
            float[] samples = Tone(hertz, Voices[1], 48000, phase: note * 0.26);
            double loudness = Math.Sqrt(samples.Average(sample => sample * (double)sample));
            double peak = loudness * Math.Pow(10, -decibelsBelow / 20) * Math.Sqrt(3);
            for (int index = 0; index < samples.Length; index++)
            {
                samples[index] += (float)(peak * ((2 * random.NextDouble()) - 1));
            }

            double? found = TunerPitch.Find(samples, 48000);
            Assert.NotNull(found);
            cents.Add(CentsBetween(found.Value, hertz));
        }

        cents.Sort();
        return cents;
    }

    [Theory]
    [InlineData(30.87)]
    [InlineData(41.2)]
    [InlineData(55)]
    [InlineData(82.41)]
    public void ALowStringInHiss15DecibelsBelow_IsInTheMiddleWithin3Cents(double hertz)
    {
        List<double> cents = CentsOfNotesInHiss(hertz, 15);

        Assert.InRange((cents[11] + cents[12]) / 2, -MostCents, MostCents);
    }

    [Theory]
    [InlineData(30.87)]
    [InlineData(41.2)]
    [InlineData(55)]
    [InlineData(82.41)]
    public void ALowStringInHiss12DecibelsBelow_IsNeverMoreThan25CentsOff(double hertz)
    {
        Assert.All(CentsOfNotesInHiss(hertz, 12), cents => Assert.InRange(cents, -25, 25));
    }

    [Theory]
    [InlineData(1318.51)]
    [InlineData(1760)]
    [InlineData(2093)]
    public void ANoteFromE6Up_IsNeverShownAnOctaveLow(double hertz)
    {
        double? found = TunerPitch.Find(Tone(hertz, Voices[0], 48000), 48000);

        Assert.True(found is null || Math.Abs(CentsBetween(found.Value, hertz)) <= MostCents, $"{hertz} Hz was shown as {found}");
    }

    [Fact]
    public void ADetunedNote_IsFoundWhereItIs_SoTheNeedleCanShowTheDifference()
    {
        double sharp = 110 * Math.Pow(2, 20 / 1200.0);

        double? found = TunerPitch.Find(Tone(sharp, Voices[1], 48000), 48000);

        Assert.InRange(CentsBetween(found!.Value, 110), 17, 23);
    }

    [Fact]
    public void Silence_HasNoPitch()
    {
        Assert.Null(TunerPitch.Find(new float[TunerPitch.FrameLength(48000)], 48000));
    }

    [Fact]
    public void RoomNoise_HasNoPitch()
    {
        var random = new Random(7);
        float[] noise = new float[TunerPitch.FrameLength(48000)];
        for (int index = 0; index < noise.Length; index++)
        {
            noise[index] = (float)((random.NextDouble() - 0.5) * 0.4);
        }

        Assert.Null(TunerPitch.Find(noise, 48000));
    }

    [Fact]
    public void ATooShortPieceOfSound_HasNoPitch()
    {
        Assert.Null(TunerPitch.Find(Tone(220, Voices[0], 48000).AsSpan(0, 500), 48000));
    }

    // Never the same note an octave or two lower: E6 at the 24th fret used to be shown as E5, in tune.
    [Theory]
    [InlineData(1319)]
    [InlineData(1480)]
    [InlineData(1760)]
    [InlineData(2500)]
    public void ANoteAboveTheHighestPitchLookedFor_HasNoPitch(double hertz)
    {
        Assert.Null(TunerPitch.Find(Tone(hertz, Voices[0], 48000), 48000));
    }

    [Fact]
    public void ASoundRate_OfZero_HasNoPitch()
    {
        Assert.Null(TunerPitch.Find(new float[4096], 0));
    }
    [Theory]
    [InlineData(96000, 41.2)]
    [InlineData(96000, 988)]
    [InlineData(192000, 82.41)]
    [InlineData(192000, 329.6)]
    public void AToneFromAFastMicrophone_IsFoundWithin3Cents(int rate, double hertz)
    {
        double? found = TunerPitch.Find(Tone(hertz, Voices[1], rate), rate);

        Assert.NotNull(found);
        Assert.InRange(CentsBetween(found.Value, hertz), -MostCents, MostCents);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 1)]
    [InlineData(96000, 2)]
    [InlineData(192000, 4)]
    [InlineData(384000, 8)]
    public void AFastRate_IsBroughtDownBeforeTheSearch(int rate, int factor)
    {
        Assert.Equal(factor, TunerDownsampling.Factor(rate));
        Assert.Equal([2f, 5f], TunerDownsampling.Averaged([1, 3, 4, 6, 9], 2));
        Assert.InRange(TunerDownsampling.Averaged(new float[TunerPitch.FrameLength(rate)], factor).Length,
            TunerPitch.FrameLength(rate / factor), TunerPitch.FrameLength(rate / factor) + factor);
    }

}
