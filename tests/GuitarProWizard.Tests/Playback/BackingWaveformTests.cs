using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

/// <summary>The waveform numbers of a backing audio file (SS-ED4-AUDIO-WAVE): the loudest sample of each 20 ms bin, and the loudest bin of a stretch of time.</summary>
public sealed class BackingWaveformTests
{
    private const int Rate = 1000;

    [Fact]
    public void Peaks_AreTheLoudestSampleOfEachTwentyMillisecondsOfAnyChannel()
    {
        // Rate 1000: a bin is 20 frames. Bin 0 is quiet on the left and loud on the right, bin 1 is silent, bin 2 has one negative sample.
        var samples = new short[3 * 20 * 2];
        samples[(5 * 2) + 0] = 1000;
        samples[(5 * 2) + 1] = short.MaxValue;
        samples[((2 * 20) + 3) * 2] = short.MinValue;

        float[] peaks = BackingWaveform.Peaks(samples, channels: 2, Rate);

        Assert.Equal(3, peaks.Length);
        Assert.Equal(32767f / 32768f, peaks[0], 4);
        Assert.Equal(0f, peaks[1]);
        Assert.Equal(1f, peaks[2]);
    }

    [Fact]
    public void Peaks_OfNothingOrAnUnusableFormat_AreEmpty()
    {
        Assert.Empty(BackingWaveform.Peaks([], 2, Rate));
        Assert.Empty(BackingWaveform.Peaks(new short[10], 0, Rate));
        Assert.Empty(BackingWaveform.Peaks(new short[10], 2, 0));
    }

    [Fact]
    public void ALastShortBin_IsStillThere()
    {
        float[] peaks = BackingWaveform.Peaks(new short[(20 + 5) * 2], 2, Rate);

        Assert.Equal(2, peaks.Length);
    }

    [Fact]
    public void PeakBetween_IsTheLoudestBinOfTheTime_AndSilentOutsideTheFile()
    {
        float[] peaks = [0.1f, 0.9f, 0.2f, 0.3f];

        Assert.Equal(0.9f, BackingWaveform.PeakBetween(peaks, 0.0, 0.1));
        Assert.Equal(0.2f, BackingWaveform.PeakBetween(peaks, 0.045, 0.05));
        Assert.Equal(0.3f, BackingWaveform.PeakBetween(peaks, 0.065, 5));
        Assert.Equal(0.1f, BackingWaveform.PeakBetween(peaks, -3, 0.01));
        Assert.Equal(0f, BackingWaveform.PeakBetween(peaks, 1, 2));
        Assert.Equal(0f, BackingWaveform.PeakBetween(peaks, -2, -1));
        Assert.Equal(0f, BackingWaveform.PeakBetween([], 0, 1));
    }

    private static float[] HalfAndHalf(float first, float second) => [.. Enumerable.Range(0, 200).Select(bin => bin < 100 ? first : second)];

    [Fact]
    public void Heights_OfAQuietRecording_AreAgainstItsOwnLoudPlaces()
    {
        float[] heights = BackingWaveform.Heights(HalfAndHalf(0.03f, 0.015f));

        Assert.Equal(1f, heights[0], 3);
        Assert.Equal(0.5f, heights[199], 3);
    }

    [Fact]
    public void Heights_AreNotMadeFlatByOneClick()
    {
        float[] peaks = HalfAndHalf(0.03f, 0.015f);
        peaks[199] = 1;

        float[] heights = BackingWaveform.Heights(peaks);

        Assert.Equal(1f, heights[0], 3);
        Assert.Equal(0.5f, heights[198], 3);
        Assert.Equal(1f, heights[199]);
    }

    [Fact]
    public void Heights_OfSilence_AreNone_AndOfALoudRecording_AreAsItIs()
    {
        float[] loud = HalfAndHalf(0.8f, 0.2f);
        loud[0] = 1;

        Assert.All(BackingWaveform.Heights(HalfAndHalf(0f, 0.00005f)).Take(100), height => Assert.Equal(0f, height));
        Assert.Equal(loud, BackingWaveform.Heights(loud));
    }

    [Fact]
    public void TheApp_DrawsTheHeights()
    {
        Assert.Contains("BackingWaveform.Heights(", GuitarProWizard.Tests.Editing.AppSource.File("EditorWaveform.cs"));
    }
}
