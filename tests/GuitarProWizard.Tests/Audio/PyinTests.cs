using System.Diagnostics;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Audio;

/// <summary>pYIN step 1 (SS-AU-PYIN-A): pitch candidates on tones made in code, the beta helper, the pitch ranges and the frame count.</summary>
public sealed class PyinTests(ITestOutputHelper output)
{
    private const int SampleRate = AudioFile.SampleRate;
    private const double ToneSeconds = 0.6;
    private const double ToneAmplitude = 0.5;
    private const int LowestToneMidi = 28; // E1
    private const int HighestToneMidi = 88; // E6
    private const double MaxCentsError = 10;
    private const double LowSineMaxCentsError = 20;
    private const double CentsRoundingSlack = 1e-6; // the pitch grid is 10 cents wide, so an error is a whole number of 10 cents
    private const int FirstSineMidiWithinTenCents = 34; // A#1
    private const double SilentSeconds = 1.0;

    // Wide enough for E1 to E6 (the ranges per instrument are for the app): C1 up to C7.
    private static readonly PitchRange ToneTestRange = new(LowestMidi: 24, HighestMidi: 96);

    private static float[] SineTone(double hertz, double seconds)
    {
        float[] samples = new float[(int)(seconds * SampleRate)];
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] = (float)(ToneAmplitude * Math.Sin(2 * Math.PI * hertz * index / SampleRate));
        }

        return samples;
    }

    // A sawtooth made of its harmonics below the Nyquist frequency, so nothing folds back (aliases) into the tone.
    private static float[] SawtoothTone(double hertz, double seconds)
    {
        int harmonicCount = (int)Math.Floor(SampleRate / 2.0 / hertz);
        float[] samples = new float[(int)(seconds * SampleRate)];
        for (int index = 0; index < samples.Length; index++)
        {
            double sum = 0;
            for (int harmonic = 1; harmonic <= harmonicCount; harmonic++)
            {
                sum += Math.Sin(2 * Math.PI * hertz * harmonic * index / SampleRate) / harmonic;
            }

            samples[index] = (float)(ToneAmplitude * 2 / Math.PI * sum);
        }

        return samples;
    }

    // The best candidate of a frame is the pitch bin with the highest probability.
    private static double BestCandidateHertz(PyinCandidates candidates, PyinFrame frame)
    {
        int best = Array.IndexOf(frame.Probabilities, frame.Probabilities.Max());
        return candidates.BinToHertz(frame.Bins[best]);
    }

    // Frames at the start and end of a tone also hold silence (the frame is 2048 samples wide), which biases their pitch:
    // only frames whose whole window lies inside the tone are measured.
    private static bool IsInsideTone(int frameIndex, int sampleCount)
    {
        int centre = frameIndex * Pyin.HopLength;
        return centre >= Pyin.FrameLength / 2 && centre + (Pyin.FrameLength / 2) <= sampleCount;
    }

    // The decision step 2 makes for one pitch state, without the transitions: a frame is voiced when its best candidate is
    // more likely than the unvoiced observation of a single pitch state, (1 - voiced probability) / bin count.
    private static bool IsVoiced(PyinCandidates candidates, PyinFrame frame)
    {
        if (frame.Probabilities.Length == 0)
        {
            return false;
        }

        double unvoicedPerState = (1 - frame.VoicedProbability) / candidates.BinCount;
        return frame.Probabilities.Max() > unvoicedPerState;
    }

    // Returns the worst error in cents over all voiced frames of the tone, and how many frames were voiced.
    private static (double WorstCents, int VoicedFrames, int Frames) MeasureTone(float[] samples, double hertz)
    {
        PyinCandidates candidates = Pyin.FindCandidates(samples, SampleRate, ToneTestRange);
        double worstCents = 0;
        int voicedFrames = 0;
        for (int index = 0; index < candidates.Frames.Length; index++)
        {
            PyinFrame frame = candidates.Frames[index];
            if (!IsInsideTone(index, samples.Length) || !IsVoiced(candidates, frame))
            {
                continue;
            }

            voicedFrames++;
            double cents = Math.Abs(1200 * Math.Log2(BestCandidateHertz(candidates, frame) / hertz));
            worstCents = Math.Max(worstCents, cents);
        }

        return (worstCents, voicedFrames, candidates.Frames.Length);
    }

    private void AssertTones(string name, Func<double, double, float[]> makeTone, int lowestMidi, int highestMidi, double allowedCents)
    {
        double worstOverall = 0;
        for (int midi = lowestMidi; midi <= highestMidi; midi++)
        {
            double hertz = PitchRange.MidiToHertz(midi);
            (double worstCents, int voicedFrames, int frames) = MeasureTone(makeTone(hertz, ToneSeconds), hertz);

            Assert.True(voicedFrames * 2 > frames, $"{name} MIDI {midi}: only {voicedFrames} of {frames} frames voiced");
            Assert.True(worstCents <= allowedCents + CentsRoundingSlack, $"{name} MIDI {midi}: {worstCents:F1} cents off");
            worstOverall = Math.Max(worstOverall, worstCents);
        }

        output.WriteLine($"{name}, MIDI {lowestMidi}-{highestMidi}, every semitone: worst error {worstOverall:F2} cents");
    }

    [Fact]
    public void SawtoothTonesE1ToE6_AreFoundWithinTenCents() =>
        AssertTones("sawtooth", SawtoothTone, LowestToneMidi, HighestToneMidi, MaxCentsError);

    [Fact]
    public void SineTonesASharp1ToE6_AreFoundWithinTenCents() =>
        AssertTones("sine", SineTone, FirstSineMidiWithinTenCents, HighestToneMidi, MaxCentsError);

    // librosa's own difference function is biased for a pure low tone in a 2048 frame (checked with a numpy copy of its
    // formulas: E1 comes out 16.5 cents sharp before the 0.1 semitone bin rounding), so E1 to A1 stay within two bins.
    [Fact]
    public void SineTonesE1ToA1_AreFoundWithinTwentyCents() =>
        AssertTones("sine", SineTone, LowestToneMidi, FirstSineMidiWithinTenCents - 1, LowSineMaxCentsError);

    [Fact]
    public void Silence_GivesNoVoicedCandidate()
    {
        PyinCandidates candidates = Pyin.FindCandidates(new float[(int)(SilentSeconds * SampleRate)], SampleRate, ToneTestRange);

        Assert.All(candidates.Frames, frame =>
        {
            Assert.Empty(frame.Bins);
            Assert.Equal(0, frame.VoicedProbability);
        });
    }

    [Theory]
    [InlineData(0.5, 0.99996185302734375)] // 1 - 20 / 2^19
    [InlineData(0.1, 0.5797350213)] // 1 - 0.9^19 - 19 * 0.1 * 0.9^18, worked out by hand
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public void BetaCdf_TwoEighteen_MatchesTheClosedForm(double x, double expected)
    {
        Assert.Equal(expected, BetaDistribution.Cdf(x, 2, 18), 8);
    }

    [Theory]
    [InlineData(1, 1, 0.3, 0.3)] // beta(1, 1) is the uniform distribution
    [InlineData(2, 1, 0.3, 0.09)] // beta(2, 1) has the cumulative distribution x^2
    [InlineData(1, 2, 0.3, 0.51)] // beta(1, 2): 1 - (1 - x)^2
    public void BetaCdf_OtherShapes_MatchTheClosedForm(int alpha, int beta, double x, double expected)
    {
        Assert.Equal(expected, BetaDistribution.Cdf(x, alpha, beta), 10);
    }

    [Theory]
    [InlineData(22050, 44)] // librosa: 1 + (22050 + 2048 - 2048) // 512
    [InlineData(512, 2)]
    [InlineData(511, 1)]
    [InlineData(1323000, 2584)] // 60 seconds
    public void FrameCount_FollowsLibrosasFormula(int sampleCount, int expectedFrames)
    {
        Assert.Equal(expectedFrames, Pyin.FrameCount(sampleCount));
        if (sampleCount <= SampleRate)
        {
            Assert.Equal(expectedFrames, Pyin.FindCandidates(new float[sampleCount], SampleRate, ToneTestRange).Frames.Length);
        }
    }

    [Fact]
    public void PitchRanges_HaveTheLowestNoteOfEachInstrument_AndDrumsHaveNone()
    {
        Assert.Equal(40, PitchRanges.LowestNote(AudioKind.Guitar)); // E2
        Assert.Equal(23, PitchRanges.LowestNote(AudioKind.Bass)); // B0
        Assert.Equal(36, PitchRanges.LowestNote(AudioKind.Voice)); // C2
        Assert.Null(PitchRanges.LowestNote(AudioKind.Drums));
    }

    [Theory]
    [InlineData(AudioKind.Guitar, 41.20)] // E1: a guitar tuned far down
    [InlineData(AudioKind.Bass, 30.87)] // B0: the low B of a five-string bass
    [InlineData(AudioKind.Voice, 41.20)]
    public void SearchRange_GoesDownToTheLowestNoteOfTheInstrument(AudioKind kind, double lowestHertz)
    {
        Assert.Equal(lowestHertz, PitchRanges.SearchRange(kind).LowestHertz, 2);
        Assert.Equal(2093.00, PitchRanges.SearchRange(kind).HighestHertz, 2); // C7
    }

    [Fact]
    public void EveryInstrumentRange_IsAcceptedByThePitchFinder()
    {
        foreach (AudioKind kind in new[] { AudioKind.Guitar, AudioKind.Bass, AudioKind.Voice })
        {
            PyinCandidates candidates = Pyin.FindCandidates(new float[SampleRate], SampleRate, PitchRanges.SearchRange(kind));
            Assert.NotEmpty(candidates.Frames);
        }
    }

    [Fact]
    public void SixtySecondsOfAudio_ReportsItsTime()
    {
        float[] samples = SineTone(PitchRange.MidiToHertz(45), 60);
        Stopwatch stopwatch = Stopwatch.StartNew();

        PyinCandidates candidates = Pyin.FindCandidates(samples, SampleRate, new PitchRange(LowestMidi: 40, HighestMidi: 88));

        output.WriteLine($"60 s of audio: {candidates.Frames.Length} frames in {stopwatch.Elapsed.TotalSeconds:F2} s");
        Assert.Equal(Pyin.FrameCount(samples.Length), candidates.Frames.Length);
    }
}
