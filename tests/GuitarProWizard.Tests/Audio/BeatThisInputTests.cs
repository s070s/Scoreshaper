using GuitarProWizard.AudioAddon;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU2-BT-INPUT: the beat_this input (log-mel spectrogram) against the official Python values, and the 30-second chunks joined into one answer.</summary>
public sealed class BeatThisInputTests
{
    private const int Rate = BeatThisInput.ModelSampleRate;
    private const double SpectrogramTolerance = 1e-3;
    private const double ClickSeconds = 0.02;
    private const double ClickHertz = 1000;
    private const double FirstClickSeconds = 0.5;
    private const double ClickToBeatSeconds = 0.06; // the model puts a beat a frame or two after the click starts
    private const double ClickTrackSeconds = 70; // three chunks

    // The sound the reference values were made from: 2 s, 440 Hz at 0.5 plus 3000 Hz at 0.25.
    private static float[] ReferenceSound()
    {
        float[] samples = new float[2 * Rate];
        for (int index = 0; index < samples.Length; index++)
        {
            double seconds = (double)index / Rate;
            samples[index] = (float)((0.5 * Math.Sin(2 * Math.PI * 440 * seconds)) + (0.25 * Math.Sin(2 * Math.PI * 3000 * seconds)));
        }

        return samples;
    }

    private static OnnxModel OpenModel() => OnnxModel.Open(Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BeatThisName), ModelFiles.BeatThisSha256);

    private static double[] ClickTimes(double seconds) =>
        [.. Enumerable.Range(0, (int)((seconds - FirstClickSeconds - 0.1) * 2)).Select(index => FirstClickSeconds + (index * 0.5))];

    // A short decaying tone every half second (120 bpm), the first of each four louder.
    private static float[] ClickTrack(double seconds)
    {
        float[] samples = new float[(int)(seconds * Rate)];
        double[] clicks = ClickTimes(seconds);
        for (int click = 0; click < clicks.Length; click++)
        {
            int first = (int)(clicks[click] * Rate);
            double loudness = click % 4 == 0 ? 1.0 : 0.6;
            for (int index = 0; index < (int)(ClickSeconds * Rate); index++)
            {
                double inClick = (double)index / Rate;
                samples[first + index] += (float)(0.8 * loudness * Math.Exp(-inClick / 0.005) * Math.Sin(2 * Math.PI * ClickHertz * inClick));
            }
        }

        return samples;
    }

    [Fact]
    public void FrontEndValues_AreTheOfficialOnes()
    {
        Assert.Equal((22050, 1024, 441, 128, 50), (BeatThisInput.ModelSampleRate, BeatThisInput.FftSize, BeatThisInput.HopSamples, BeatThisInput.MelBins, BeatThisInput.FramesPerSecond));
        Assert.Equal((30.0, 11000.0, 1000.0), (BeatThisInput.LowestHertz, BeatThisInput.HighestHertz, BeatThisInput.LogMultiplier));
        Assert.Equal((1500, 6), (BeatThisInput.ChunkFrames, BeatThisInput.BorderFrames));
    }

    [Fact]
    public void LogMelSpectrogram_MatchesThePythonReferenceValues()
    {
        // torch 2.16 / torchaudio 2.11 with beat_this b95c8ab0: LogMelSpect()(torch.tensor(sound)), frames 0, 1, 50 and 100, mel bins 0, 10, 40, 64, 100, 127.
        int[] bins = [0, 10, 40, 64, 100, 127];
        var reference = new Dictionary<int, double[]>
        {
            [0] = [5.749396800994873, 6.411646366119385, 3.645416736602783, 3.9311630725860596, 4.37342643737793, 4.104931354522705],
            [1] = [2.7285895347595215, 3.3470067977905273, 1.0313825607299805, 1.2167245149612427, 1.538277506828308, 1.331008791923523],
            [50] = [0.12670817971229553, 2.1077678203582764, 0.06199679523706436, 0.02407638356089592, 0.0019659632816910744, 0.0002552068035583943],
            [100] = [5.719923496246338, 6.392807960510254, 3.837754487991333, 3.1550936698913574, 4.042581081390381, 3.7947678565979004],
        };

        float[] spectrogram = BeatThisInput.LogMelSpectrogram(ReferenceSound());

        Assert.Equal(101 * BeatThisInput.MelBins, spectrogram.Length);
        foreach ((int frame, double[] expected) in reference)
        {
            for (int index = 0; index < bins.Length; index++)
            {
                double actual = spectrogram[(frame * BeatThisInput.MelBins) + bins[index]];
                Assert.True(Math.Abs(actual - expected[index]) < SpectrogramTolerance, $"frame {frame}, mel bin {bins[index]}: {actual} against {expected[index]}");
            }
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(440, 1)]
    [InlineData(441, 2)]
    [InlineData(44100, 101)]
    public void FrameCount_IsOnePerHopPlusOne(int sampleCount, int expectedFrames) =>
        Assert.Equal(expectedFrames, BeatThisInput.FrameCount(sampleCount));

    [Fact]
    public void LogMelSpectrogram_OfSilence_IsZero()
    {
        float[] spectrogram = BeatThisInput.LogMelSpectrogram(new float[Rate]);

        Assert.All(spectrogram, value => Assert.Equal(0, value));
    }

    [Fact]
    public void LogMelSpectrogram_OfAVeryShortSound_StillGivesOneFrame()
    {
        Assert.Equal(BeatThisInput.MelBins, BeatThisInput.LogMelSpectrogram([0.5f]).Length);
        Assert.Equal(BeatThisInput.MelBins, BeatThisInput.LogMelSpectrogram([]).Length);
    }

    [Theory]
    [InlineData(1, new[] { -6 })]
    [InlineData(1488, new[] { -6 })]
    [InlineData(1489, new[] { -6, -5 })] // the last chunk moves back to end at the end of the sound
    [InlineData(3000, new[] { -6, 1482, 1506 })]
    [InlineData(5000, new[] { -6, 1482, 2970, 3506 })]
    public void ChunkStarts_FollowTheOfficialSplit(int frameCount, int[] expectedStarts) =>
        Assert.Equal(expectedStarts, BeatThisInput.ChunkStarts(frameCount));

    [ModelFact]
    public void Run_GivesOneLogitPerFrame_AndReportsEachChunk()
    {
        using OnnxModel model = OpenModel();
        float[] samples = new float[35 * Rate];
        var progress = new List<(int Done, int All)>();

        BeatThisFrames frames = BeatThisInput.Run(model, new AudioSamples(samples, Rate), (done, all) => progress.Add((done, all)));

        int expectedFrames = BeatThisInput.FrameCount(samples.Length);
        Assert.Equal(expectedFrames, frames.Beat.Length);
        Assert.Equal(expectedFrames, frames.Downbeat.Length);
        Assert.Equal([(1, 2), (2, 2)], progress);
        Assert.DoesNotContain(frames.Beat, value => value == -1000); // every frame got an answer
    }

    [ModelFact]
    public void Run_OnAShortSound_DoesNotFail()
    {
        using OnnxModel model = OpenModel();

        BeatThisFrames frames = BeatThisInput.Run(model, new AudioSamples(new float[Rate / 2], Rate));

        Assert.Equal(BeatThisInput.FrameCount(Rate / 2), frames.Beat.Length);
    }

    [ModelFact]
    public void Run_OnAnotherSampleRate_ResamplesFirst()
    {
        using OnnxModel model = OpenModel();
        float[] samples = new float[2 * 44100];

        BeatThisFrames frames = BeatThisInput.Run(model, new AudioSamples(samples, 44100));

        Assert.Equal(BeatThisInput.FrameCount(2 * Rate), frames.Beat.Length);
    }

    [ModelFact]
    public void Run_OnAClickTrackOfThreeChunks_FindsABeatOnEveryClick_AlsoAcrossTheJoins()
    {
        using OnnxModel model = OpenModel();

        BeatThisFrames frames = BeatThisInput.Run(model, new AudioSamples(ClickTrack(ClickTrackSeconds), Rate));
        (double[] beats, _) = BeatThisTempo.PickPeaks(frames);

        Assert.Equal(3, BeatThisInput.ChunkStarts(frames.Beat.Length).Length);
        foreach (double click in ClickTimes(ClickTrackSeconds))
        {
            double nearest = beats.Min(beat => Math.Abs(beat - click));
            Assert.True(nearest < ClickToBeatSeconds, $"no beat near the click at {click} s (nearest {nearest:F3} s away)");
        }
    }
}
