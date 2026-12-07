using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace GuitarProWizard.Tests.Audio;

/// <summary>Reading sound files: tones made in the test (never real music) are written, read back and measured.</summary>
public sealed class AudioFileTests : IDisposable
{
    private const double ToneHertz = 440;
    private const double ToneSeconds = 2;
    private const int SourceRate = 44100;
    private const int SourceChannels = 2;
    private const int Mp3BitsPerSecond = 128000;

    // Lossy encoders add a little silence at the start and end.
    private const double LengthToleranceSeconds = 0.15;
    private const double PitchToleranceHertz = 5;

    private static readonly Guid FlacFormat = new("0000F1AC-0000-0010-8000-00AA00389B71");

    private readonly string folder = Path.Combine(Path.GetTempPath(), "claude", "audio-file-tests-" + Guid.NewGuid().ToString("N"));

    public AudioFileTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void Wav_ReadsBackAtTheRightLengthAndPitch()
    {
        string path = MakeWav();

        AudioSamples samples = AudioFile.Read(path);

        AssertToneLengthAndPitch(samples);
        Assert.Equal(AudioFile.SampleRate, samples.SampleRate);
    }

    [Fact]
    public void Length_IsKnownBeforeReading()
    {
        double seconds = AudioFile.ReadSeconds(MakeWav());

        Assert.InRange(seconds, ToneSeconds - LengthToleranceSeconds, ToneSeconds + LengthToleranceSeconds);
    }

    [Fact]
    public void Mp3_MadeWithMediaFoundation_ReadsBack()
    {
        string path = Path.Combine(folder, "tone.mp3");
        MediaFoundationEncoder.EncodeToMp3(ToneAsPcm16(), path, Mp3BitsPerSecond);

        AssertToneLengthAndPitch(AudioFile.Read(path));
    }

    [Fact]
    public void M4a_MadeWithMediaFoundation_ReadsBack()
    {
        string path = Path.Combine(folder, "tone.m4a");
        MediaFoundationEncoder.EncodeToAac(ToneAsPcm16(), path, Mp3BitsPerSecond);

        AssertToneLengthAndPitch(AudioFile.Read(path));
    }

    [Fact]
    public void Flac_IsReadBack_WhenThisWindowsCanEncodeIt()
    {
        MediaFoundationApi.Startup();
        var pcm = ToneAsPcm16();
        var type = MediaFoundationEncoder.SelectMediaType(FlacFormat, pcm.WaveFormat, 0);
        if (type == null)
        {
            // Windows has no usable FLAC encoder here: the live check with a real FLAC file covers this case.
            return;
        }

        string path = Path.Combine(folder, "tone.flac");
        using var encoder = new MediaFoundationEncoder(type);
        try
        {
            encoder.Encode(path, pcm);
        }
        catch (MediaFoundationException)
        {
            // The FLAC encoder is listed but Windows has no FLAC file writer for it (measured here): the live check covers this case.
            return;
        }

        AssertToneLengthAndPitch(AudioFile.Read(path));
    }

    [Theory]
    [InlineData("damaged.mp3")]
    [InlineData("damaged.wav")]
    [InlineData("damaged.m4a")]
    [InlineData("notes.txt")]
    public void DamagedOrUnknownFile_GivesOnePlainSentence(string fileName)
    {
        string path = Path.Combine(folder, fileName);
        File.WriteAllBytes(path, [.. Enumerable.Range(0, 2000).Select(index => (byte)((index * 31) % 251))]);

        var error = Assert.Throws<InvalidDataException>(() => AudioFile.Read(path));

        Assert.Contains(error.Message, new[] { AudioFailures.Damaged, AudioFailures.UnknownFormat });
    }

    [Fact]
    public void EmptyFile_GivesTheDamagedSentence()
    {
        string path = Path.Combine(folder, "empty.wav");
        File.WriteAllBytes(path, []);

        var error = Assert.Throws<InvalidDataException>(() => AudioFile.Read(path));

        Assert.Equal(AudioFailures.Damaged, error.Message);
    }

    private static ISampleProvider Tone() =>
        new SignalGenerator(SourceRate, SourceChannels) { Frequency = ToneHertz, Gain = 0.5, Type = SignalGeneratorType.Sin }
            .Take(TimeSpan.FromSeconds(ToneSeconds));

    private static SampleToWaveProvider16 ToneAsPcm16() => new SampleToWaveProvider16(Tone());

    private string MakeWav()
    {
        string path = Path.Combine(folder, "tone.wav");
        WaveFileWriter.CreateWaveFile16(path, Tone());
        return path;
    }

    private static void AssertToneLengthAndPitch(AudioSamples samples)
    {
        Assert.InRange(samples.Seconds, ToneSeconds - LengthToleranceSeconds, ToneSeconds + LengthToleranceSeconds);
        Assert.InRange(EstimateHertz(samples), ToneHertz - PitchToleranceHertz, ToneHertz + PitchToleranceHertz);
    }

    /// <summary>Counts the upward zero crossings of the middle of the signal: one per cycle, so cycles per second is the pitch.</summary>
    private static double EstimateHertz(AudioSamples audio)
    {
        const double ClearSeconds = 0.3;
        int start = (int)(ClearSeconds * audio.SampleRate);
        int end = audio.Samples.Length - start;
        int crossings = 0;
        for (int index = start + 1; index < end; index++)
        {
            if (audio.Samples[index - 1] < 0 && audio.Samples[index] >= 0)
            {
                crossings++;
            }
        }

        return crossings / ((end - start) / (double)audio.SampleRate);
    }
}
