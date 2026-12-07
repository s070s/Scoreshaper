using GuitarProWizard.AudioAddon;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-BEATS: the librosa-style beat tracker, on click tracks made in code.</summary>
public sealed class BeatTrackerTests
{
    private const int SampleRate = AudioFile.SampleRate;
    private const double TrackSeconds = 20;
    private const double FirstClickSeconds = 0.5;
    private const double ClickSeconds = 0.02;
    private const double ClickHertz = 2000;
    private const double TempoTolerance = 0.04;
    private const double BeatToleranceSeconds = 0.1; // the onset strength peaks a frame or two after a click
    private const double MinimumBeatShare = 0.8;

    // A short decaying tone at every beat, silence between.
    private static float[] ClickTrack(double bpm)
    {
        float[] samples = new float[(int)(TrackSeconds * SampleRate)];
        foreach (double start in ClickTimes(bpm))
        {
            int first = (int)(start * SampleRate);
            for (int index = 0; index < (int)(ClickSeconds * SampleRate); index++)
            {
                double seconds = (double)index / SampleRate;
                samples[first + index] = (float)(0.8 * Math.Exp(-seconds / (ClickSeconds / 4)) * Math.Sin(2 * Math.PI * ClickHertz * seconds));
            }
        }

        return samples;
    }

    private static double[] ClickTimes(double bpm) =>
        [.. Enumerable.Range(0, (int)Math.Ceiling((TrackSeconds - ClickSeconds - FirstClickSeconds) * bpm / 60)).Select(beat => FirstClickSeconds + (beat * 60 / bpm))];

    [Theory]
    [InlineData(60)]
    [InlineData(100)]
    [InlineData(140)]
    public void Track_ClickTrack_GivesItsTempo(double bpm)
    {
        BeatResult result = BeatTracker.Track(ClickTrack(bpm), SampleRate);

        Assert.InRange(result.Found.BeatsPerMinute, bpm * (1 - TempoTolerance), bpm * (1 + TempoTolerance));
    }

    [Theory]
    [InlineData(60)]
    [InlineData(100)]
    [InlineData(140)]
    public void Track_ClickTrack_PutsBeatsOnTheClicks(double bpm)
    {
        double[] clicks = ClickTimes(bpm);

        BeatResult result = BeatTracker.Track(ClickTrack(bpm), SampleRate);

        Assert.All(result.Found.BeatSeconds, beat => Assert.InRange(clicks.Min(click => Math.Abs(click - beat)), 0, BeatToleranceSeconds));
        Assert.True(result.Found.BeatSeconds.Count >= MinimumBeatShare * clicks.Length);
    }

    [Fact]
    public void Describe_OffersExactlyHalfAndDoubleTempo()
    {
        double[] beats = [1, 2, 3, 4, 5];

        BeatResult result = BeatTracker.Describe(beats, 0);

        Assert.Equal(60, result.Found.BeatsPerMinute);
        Assert.Equal(30, result.Half.BeatsPerMinute);
        Assert.Equal(120, result.Double.BeatsPerMinute);
        Assert.Equal([1, 3, 5], result.Half.BeatSeconds);
        Assert.Equal([1, 1.5, 2, 2.5, 3, 3.5, 4, 4.5, 5], result.Double.BeatSeconds);
    }

    [Fact]
    public void Track_ClickTrack_HalfAndDoubleAreExactlyHalfAndDouble()
    {
        BeatResult result = BeatTracker.Track(ClickTrack(100), SampleRate);

        Assert.Equal(result.Found.BeatsPerMinute / 2, result.Half.BeatsPerMinute);
        Assert.Equal(result.Found.BeatsPerMinute * 2, result.Double.BeatsPerMinute);
    }

    [Fact]
    public void Track_Silence_FindsNoBeatsAndNoTempo()
    {
        BeatResult result = BeatTracker.Track(new float[SampleRate * 5], SampleRate);

        Assert.Empty(result.Found.BeatSeconds);
        Assert.Equal(0, result.Found.BeatsPerMinute);
        Assert.Empty(result.Half.BeatSeconds);
        Assert.Empty(result.Double.BeatSeconds);
    }
}
