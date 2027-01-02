using GuitarProWizard.App.Sound;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;
using NAudio.Wave;

namespace GuitarProWizard.Tests.Audio;

/// <summary>A recording above full level is not cut flat, and the length limit goes by the sound that is read.</summary>
public sealed class RecordingLengthAndLevelTests : IDisposable
{
    private const int Rate = 22050;
    private const double ToneHertz = 441;
    private const int LowRate = 1000;

    private readonly TempFolder temp = new("audio-level");

    public void Dispose() => temp.Dispose();

    // A silent sound of any length, made while it is read.
    private sealed class SilentSound(double seconds) : ISampleProvider
    {
        private long left = (long)(LowRate * seconds);

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(LowRate, 1);

        public int Read(Span<float> buffer)
        {
            int count = (int)Math.Min(left, buffer.Length);
            buffer[..count].Clear();
            left -= count;
            return count;
        }
    }

    // A tone with its own level on each channel; a level below 0 is the tone turned upside down.
    private sealed class ToneOnChannels(params float[] levels) : ISampleProvider
    {
        private int frame;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, levels.Length);

        public int Read(Span<float> buffer)
        {
            int frames = Math.Min(Rate - frame, buffer.Length / levels.Length);
            for (int index = 0; index < frames * levels.Length; index++)
            {
                double tone = Math.Sin(2 * Math.PI * ToneHertz * (frame + (index / levels.Length)) / Rate);
                buffer[index] = (float)(levels[index % levels.Length] * tone);
            }

            frame += frames;
            return frames * levels.Length;
        }
    }

    private string ToneFile(WaveFormat format, double amplitude)
    {
        string path = Path.Combine(temp.Path, "tone.wav");
        using var writer = new WaveFileWriter(path, format);
        float[] samples = [.. Enumerable.Range(0, Rate).Select(index => (float)(amplitude * Math.Sin(2 * Math.PI * ToneHertz * index / Rate)))];
        writer.WriteSamples(samples, 0, samples.Length);
        return path;
    }

    // The share of the third harmonic: a sine that was cut flat has one, a whole sine has none.
    private static double ThirdHarmonic(float[] samples)
    {
        double Strength(double hertz)
        {
            double sine = samples.Select((sample, index) => sample * Math.Sin(2 * Math.PI * hertz * index / Rate)).Sum();
            double cosine = samples.Select((sample, index) => sample * Math.Cos(2 * Math.PI * hertz * index / Rate)).Sum();
            return Math.Sqrt((sine * sine) + (cosine * cosine));
        }

        return Strength(3 * ToneHertz) / Strength(ToneHertz);
    }

    private static float[] AsPlayed(string path) =>
        [.. BackingAudioFile.Load(path, Rate).Samples.Where((_, index) => index % 2 == 0).Select(sample => sample / (float)short.MaxValue)];

    [Fact]
    public void AFloatRecordingAboveFullLevel_IsBroughtDownAndNotCutFlat()
    {
        string path = ToneFile(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 1), amplitude: 2);

        foreach (float[] samples in new[] { AudioFile.Read(path).Samples, AsPlayed(path) })
        {
            Assert.InRange(samples.Max(), 0.99f, 1.001f);
            Assert.True(ThirdHarmonic(samples) < 0.01, $"third harmonic {ThirdHarmonic(samples)}");
        }
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    public void ARecordingBelowFullLevel_KeepsItsLevel(int bits)
    {
        string path = ToneFile(new WaveFormat(Rate, bits, 1), amplitude: 0.5);

        Assert.Equal(0.5f, AudioFile.Read(path).Samples.Max(), 0.002f);
        Assert.Equal(0.5f, AsPlayed(path).Max(), 0.002f);
    }

    [Theory]
    [InlineData(660)]
    [InlineData(601)]
    public void SoundOfMoreThanTenMinutes_IsRefused_WhateverTheHeadOfItsFileSays(double seconds)
    {
        var error = Assert.Throws<InvalidDataException>(() => AudioFile.DecodeToMono(new SilentSound(seconds), null, out _, CancellationToken.None));

        Assert.Equal(AudioFailures.TooLong, error.Message);
    }

    [Fact]
    public void SoundOfTenMinutes_IsRead()
    {
        Assert.NotEmpty(AudioFile.DecodeToMono(new SilentSound(600), null, out _, CancellationToken.None));
    }

    [Theory]
    // Mirror images, one of them a little quieter as after an MP3, and one side of four inputs.
    [InlineData(new[] { 0.5f, -0.5f }, 0, 0.5f)]
    [InlineData(new[] { 0.48f, -0.5f }, 1, 0.5f)]
    [InlineData(new[] { 0f, 0.5f, -0.5f, 0f }, 1, 0.5f)]
    public void SidesThatCancelEachOther_AreReadAgainFromTheLoudestAlone(float[] levels, int loudest, float level)
    {
        AudioFile.DecodeToMono(new ToneOnChannels(levels), null, out int? lost, CancellationToken.None);
        float[] samples = AudioFile.DecodeToMono(new ToneOnChannels(levels), lost, out int? lostAgain, CancellationToken.None);

        Assert.Equal(loudest, lost);
        Assert.Null(lostAgain);
        Assert.Equal(level, samples.Max(), 0.002f);
    }

    [Theory]
    [InlineData(new[] { 0.5f, 0f }, 0.25f)]
    [InlineData(new[] { 0.5f, 0.3f }, 0.4f)]
    [InlineData(new[] { 0.5f, -0.3f }, 0.1f)]
    [InlineData(new[] { 0f, 0f }, 0f)]
    public void OtherSides_AreMixedAndReadOnce(float[] levels, float level)
    {
        float[] samples = AudioFile.DecodeToMono(new ToneOnChannels(levels), null, out int? lost, CancellationToken.None);

        Assert.Null(lost);
        Assert.Equal(level, samples.Max(), 0.002f);
    }

    [Fact]
    public void AStereoFileWithMirroredSides_KeepsItsLevel()
    {
        string path = Path.Combine(temp.Path, "mirrored.wav");
        using (var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2)))
        {
            float[] samples = new float[Rate * 2];
            new ToneOnChannels(0.5f, -0.5f).Read(samples);
            writer.WriteSamples(samples, 0, samples.Length);
        }

        Assert.Equal(0.5f, AudioFile.Read(path).Samples.Max(), 0.002f);
    }

    private static AudioResultScreen ScreenWith(double secondsRead, double claimedSeconds)
    {
        List<double> beats = [0, 0.5, 1, 1.5];
        var job = new AudioJobResult([new FoundNote(52, 0, 0.4, Sure: true, 52, AfterBend: false)], beats, 120,
            new TempoChoice(60, beats), new TempoChoice(240, beats), SecondsRead: secondsRead, ClaimedSeconds: claimedSeconds);
        return new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\take.wav");
    }

    [Fact]
    public void MuchLessSoundThanTheFileClaims_IsSaid()
    {
        Assert.Equal(
            "Only 2:00 of sound could be read, although the file says 5:01. If the recording is longer than that, " +
            "it was probably not downloaded or copied completely: bring it in again.",
            ScreenWith(120, 301).LeftOutNotice);
    }

    [Theory]
    [InlineData(300.9, 301)]
    [InlineData(58, 60)]
    [InlineData(120, 0)]
    public void AboutAsMuchSoundAsTheFileClaims_IsNotSaid(double secondsRead, double claimedSeconds)
    {
        Assert.Equal("", ScreenWith(secondsRead, claimedSeconds).LeftOutNotice);
    }
}
