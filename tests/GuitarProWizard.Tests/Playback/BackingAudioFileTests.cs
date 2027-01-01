using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Playback;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace GuitarProWizard.Tests.Playback;

/// <summary>
/// Reading a backing audio file (SS-ED4-AUDIO-READ, SS-ED4-AUDIO-WAVE): a small tone made in the test is written as WAV (and as MP3 with Windows Media Foundation), read back as stereo
/// frames at the speakers' rate with its waveform, and refused with a plain sentence when it is damaged. No sound device is used. FLAC goes through the same Media Foundation reader, and
/// its decoding is checked by the Audio Add-on's own FLAC test (AudioFileTests.Flac_ReadsBack).
/// </summary>
public sealed class BackingAudioFileTests : IDisposable
{
    private const int SourceRate = 44100;
    private const int PlayRate = 48000;
    private const double ToneHertz = 440;
    private const double ToneSeconds = 2;
    private const double ToneGain = 0.5;
    private const double LengthToleranceSeconds = 0.15;
    private const int Mp3BitsPerSecond = 128000;

    private readonly string folder = Path.Combine(Path.GetTempPath(), "claude", "backing-audio-tests-" + Guid.NewGuid().ToString("N"));

    public BackingAudioFileTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static ISampleProvider Tone(int channels) =>
        new SignalGenerator(SourceRate, channels) { Frequency = ToneHertz, Gain = ToneGain, Type = SignalGeneratorType.Sin }.Take(TimeSpan.FromSeconds(ToneSeconds));

    private string MakeWav(int channels)
    {
        string path = Path.Combine(folder, $"tone{channels}.wav");
        WaveFileWriter.CreateWaveFile16(path, Tone(channels));
        return path;
    }

    // Each channel has its own level; 0 is an empty input.
    private string MakeLevelWav(string name, params float[] levels)
    {
        string path = Path.Combine(folder, name);
        using var writer = new WaveFileWriter(path, new WaveFormat(SourceRate, 16, levels.Length));
        for (int frame = 0; frame < SourceRate / 2; frame++)
        {
            float wave = MathF.Sin((float)(2 * Math.PI * ToneHertz * frame / SourceRate));
            foreach (float level in levels)
            {
                writer.WriteSample(wave * level);
            }
        }

        return path;
    }

    [Fact]
    public void EightChannels_AToneOnChannel5_IsHeardOnBothSidesAndSeen()
    {
        var data = BackingAudioFile.Load(MakeLevelWav("five.wav", 0, 0, 0, 0, 0.5f, 0, 0, 0), SourceRate);

        Assert.InRange(data.Peaks.Max(), 0.34, 0.36);
        Assert.Equal(data.Samples[100], data.Samples[101]);
    }

    [Fact]
    public void EightChannels_WithOnlyAPairOn1And2_SoundAsTheStereoFile()
    {
        var eight = BackingAudioFile.Load(MakeLevelWav("eight.wav", 0.5f, 0.25f, 0, 0, 0, 0, 0, 0), SourceRate);
        var two = BackingAudioFile.Load(MakeLevelWav("two.wav", 0.5f, 0.25f), SourceRate);

        Assert.Equal(two.Samples.Take((int)two.Frames * 2), eight.Samples.Take((int)eight.Frames * 2));
    }

    [Fact]
    public void Wav_ReadsAsStereoFramesAtThePlayRate_WithItsWaveform()
    {
        var data = BackingAudioFile.Load(MakeWav(2), PlayRate);

        Assert.Equal(PlayRate, data.SampleRate);
        Assert.Equal(0, data.Samples.Length % BackingAudioData.Channels);
        Assert.InRange(data.Seconds, ToneSeconds - LengthToleranceSeconds, ToneSeconds + LengthToleranceSeconds);
        Assert.InRange(data.Peaks.Count, (int)((ToneSeconds - LengthToleranceSeconds) * 50), (int)((ToneSeconds + LengthToleranceSeconds) * 50) + 1);
        Assert.InRange(data.Peaks.Max(), ToneGain - 0.05, ToneGain + 0.05);
        Assert.InRange(data.Peaks.Skip(5).Take(50).Min(), ToneGain - 0.1, ToneGain + 0.05);
    }

    [Fact]
    public void WavAtTheSpeakersOwnRate_IsNotResampled()
    {
        var data = BackingAudioFile.Load(MakeWav(2), SourceRate);

        Assert.Equal((long)(ToneSeconds * SourceRate), data.Frames);
    }

    [Fact]
    public void AShortFile_IsReadIntoOneArray_WithTheSamplesAndPeaksOfTheFile()
    {
        string path = MakeWav(2);
        var expected = new List<short>();
        using (var reader = new MediaFoundationReader(path))
        {
            var source = reader.ToSampleProvider();
            var buffer = new float[8192];
            int count;
            while ((count = source.Read(buffer)) > 0)
            {
                expected.AddRange(buffer.Take(count).Select(value => (short)MathF.Round(value * short.MaxValue)));
            }
        }

        var data = BackingAudioFile.Load(path, SourceRate);

        Assert.Equal(expected.Count, data.Frames * BackingAudioData.Channels);
        Assert.Equal(expected, data.Samples.Take(expected.Count));
        Assert.Equal(BackingWaveform.Peaks(expected.ToArray(), BackingAudioData.Channels, SourceRate), data.Peaks);
    }

    [Fact]
    public void AMonoFile_SoundsOnBothSides()
    {
        var data = BackingAudioFile.Load(MakeWav(1), PlayRate);

        for (int frame = 0; frame < data.Frames; frame++)
        {
            Assert.Equal(data.Samples[frame * 2], data.Samples[(frame * 2) + 1]);
        }
    }

    [Fact]
    public void Mp3_MadeWithMediaFoundation_ReadsBack()
    {
        string path = Path.Combine(folder, "tone.mp3");
        MediaFoundationEncoder.EncodeToMp3(new SampleToWaveProvider16(Tone(2)), path, Mp3BitsPerSecond);

        var data = BackingAudioFile.Load(path, PlayRate);

        // Lossy encoders add a little silence at the start and end.
        Assert.InRange(data.Seconds, ToneSeconds - LengthToleranceSeconds, ToneSeconds + LengthToleranceSeconds);
        Assert.InRange(data.Peaks.Max(), ToneGain - 0.1, ToneGain + 0.1);
    }

    [Theory]
    [InlineData("damaged.mp3")]
    [InlineData("damaged.wav")]
    [InlineData("damaged.flac")]
    [InlineData("notes.txt")]
    public void ADamagedOrUnknownFile_GivesOnePlainSentence(string fileName)
    {
        string path = Path.Combine(folder, fileName);
        File.WriteAllBytes(path, [.. Enumerable.Range(0, 2000).Select(index => (byte)((index * 31) % 251))]);

        var error = Assert.Throws<InvalidDataException>(() => BackingAudioFile.Load(path, PlayRate));

        Assert.Contains(error.Message, new[] { AudioFailures.Damaged, AudioFailures.UnknownFormat, SoundFileFailures.WrongKind });
    }

    [Fact]
    public void AWavThatAnotherProgramHolds_IsSaidToBeInUse_NotDamaged()
    {
        string path = MakeWav(2);
        using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

        var error = Assert.Throws<InvalidDataException>(() => BackingAudioFile.Load(path, PlayRate));

        Assert.Equal(ReadFailures.InUse(Path.GetFileName(path)), error.Message);
    }

    [Fact]
    public void AnEmptyOrMissingFile_GivesTheDamagedSentence()
    {
        string empty = Path.Combine(folder, "empty.wav");
        File.WriteAllBytes(empty, []);

        Assert.Equal(AudioFailures.Damaged, Assert.Throws<InvalidDataException>(() => BackingAudioFile.Load(empty, PlayRate)).Message);
        Assert.Equal(AudioFailures.Damaged, Assert.Throws<InvalidDataException>(() => BackingAudioFile.Load(Path.Combine(folder, "gone.wav"), PlayRate)).Message);
    }

    [Fact]
    public void ACancelledRead_StopsWithNoResult()
    {
        string path = MakeWav(2);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.Throws<OperationCanceledException>(() => BackingAudioFile.Load(path, PlayRate, cancel.Token));
    }

    [Theory]
    [InlineData("song.wav", true)]
    [InlineData("SONG.MP3", true)]
    [InlineData("take.flac", true)]
    [InlineData("take.m4a", true)]
    [InlineData("song.gp", false)]
    [InlineData("noending", false)]
    public void OnlyTheKindsTheAudioPageReads_ArePlayedAlongWith(string path, bool expected) => Assert.Equal(expected, BackingAudioFile.IsAudioFile(path));

    [Fact]
    public void TheSpeakersRate_IsAUsableRate_EvenWithoutSpeakers()
    {
        // With no sound device Windows cannot say, and the fallback rate stands in; either way the number is one a sound file is read at.
        Assert.InRange(BackingAudioFile.SpeakersSampleRate(), 8000, 384000);
    }
    [Fact]
    public void AnM4a_IsReadIntoFrames()
    {
        string path = Path.Combine(folder, "tone.m4a");
        MediaFoundationEncoder.EncodeToAac(new SampleToWaveProvider16(Tone(2)), path, Mp3BitsPerSecond);

        var data = BackingAudioFile.Load(path, PlayRate);

        Assert.InRange(data.Seconds, ToneSeconds - LengthToleranceSeconds, ToneSeconds + LengthToleranceSeconds);
    }

}
