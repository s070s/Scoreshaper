using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Playback;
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

    private const int FlacBlockSamples = 4096;
    private const int FlacBitsPerSample = 16;

    private readonly string folder = Path.Combine(Path.GetTempPath(), "claude", "audio-file-tests-" + Guid.NewGuid().ToString("N"));

    public AudioFileTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    // Each channel has its own level; 0 is an empty input.
    private string WriteLevelWav(string name, params float[] levels)
    {
        string path = Path.Combine(folder, name);
        using var writer = new WaveFileWriter(path, new WaveFormat(AudioFile.SampleRate, 16, levels.Length));
        for (int frame = 0; frame < AudioFile.SampleRate / 2; frame++)
        {
            float wave = MathF.Sin((float)(2 * Math.PI * ToneHertz * frame / AudioFile.SampleRate));
            foreach (float level in levels)
            {
                writer.WriteSample(wave * level);
            }
        }

        return path;
    }

    [Fact]
    public void EightChannels_EmptyInputsDoNotMakeTheGuitarQuiet()
    {
        AudioSamples samples = AudioFile.Read(WriteLevelWav("five.wav", 0, 0, 0, 0, 0.5f, 0, 0, 0));

        Assert.InRange(samples.Samples.Max(), 0.49f, 0.51f);
        Assert.Equal(8, samples.SourceChannels);
    }

    [Fact]
    public void EightChannels_WithOnlyAPair_ReadAsTheStereoFile()
    {
        AudioSamples eight = AudioFile.Read(WriteLevelWav("eight.wav", 0.5f, 0.25f, 0, 0, 0, 0, 0, 0));
        AudioSamples two = AudioFile.Read(WriteLevelWav("two.wav", 0.5f, 0.25f));

        Assert.Equal(two.Samples, eight.Samples);
    }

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
    public void Flac_ReadsBack()
    {
        // Windows cannot encode FLAC here, so the test writes a tiny FLAC file itself (see WriteFlac).
        string path = Path.Combine(folder, "tone.flac");
        WriteFlac(path, ToneAsMonoPcm16());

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

        Assert.Contains(error.Message, new[] { AudioFailures.Damaged, AudioFailures.UnknownFormat, SoundFileFailures.WrongKind });
    }

    [Fact]
    public void AFileThatAnotherProgramHolds_IsSaidToBeInUse()
    {
        string path = Path.Combine(folder, "held.wav");
        File.WriteAllBytes(path, new byte[2000]);
        using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

        var error = Assert.Throws<InvalidDataException>(() => AudioFile.Read(path));

        Assert.Equal(ReadFailures.InUse("held.wav"), error.Message);
    }

    [Fact]
    public void EmptyFile_GivesTheDamagedSentence()
    {
        string path = Path.Combine(folder, "empty.wav");
        File.WriteAllBytes(path, []);

        var error = Assert.Throws<InvalidDataException>(() => AudioFile.Read(path));

        Assert.Equal(AudioFailures.Damaged, error.Message);
    }

    // --- SS-AU2-LIMITS and SS-AU2-FAILS: the 10-minute limit, the one-sided stereo mix and the low sample rate ---

    private const int LowRate = 8000;
    private const double LongFileSeconds = 601; // one second over the limit
    private const double MixedLevelTolerance = 0.03;

    private sealed class RecordingProgress(List<AudioStep> steps) : IProgress<AudioStep>
    {
        public void Report(AudioStep value) => steps.Add(value);
    }

    private string WriteMonoWav(string name, int rate, double seconds, Func<double, float> sampleAt)
    {
        string path = Path.Combine(folder, name);
        using var writer = new WaveFileWriter(path, new WaveFormat(rate, 16, 1));
        float[] samples = new float[(int)(seconds * rate)];
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] = sampleAt((double)index / rate);
        }

        writer.WriteSamples(samples, 0, samples.Length);
        return path;
    }

    [Fact]
    public void TheLengthLimit_IsTenMinutes_AndAFileOverItIsRefusedWhileReading()
    {
        Assert.Equal(600, AudioFile.MostSeconds);
        Assert.Equal("This sound file is longer than 10 minutes. Cut it into parts and run each.", AudioFailures.TooLong);
        string path = WriteMonoWav("long.wav", LowRate, LongFileSeconds, _ => 0);
        Assert.InRange(AudioFile.ReadSeconds(path), LongFileSeconds - LengthToleranceSeconds, LongFileSeconds + LengthToleranceSeconds);
        var steps = new List<AudioStep>();

        var error = Assert.Throws<InvalidDataException>(() => new AudioAddonJob().Transcribe(path, AudioKind.Guitar, new RecordingProgress(steps), CancellationToken.None));

        Assert.Equal(AudioFailures.TooLong, error.Message);
        AudioStep only = Assert.Single(steps); // the reading started and did not finish
        Assert.Null(only.TimeLeft);
    }

    [Fact]
    public void ATenMinuteFile_IsWithinTheLimit()
    {
        string path = WriteMonoWav("ten.wav", LowRate, AudioFile.MostSeconds, _ => 0);

        Assert.True(AudioFile.ReadSeconds(path) <= AudioFile.MostSeconds);
    }

    [Fact]
    public void Stereo_WithTheToneOnOneSideOnly_IsMixedToMono_AtHalfTheLevel()
    {
        string path = Path.Combine(folder, "one-side.wav");
        using (var writer = new WaveFileWriter(path, new WaveFormat(SourceRate, 16, SourceChannels)))
        {
            float[] samples = new float[SourceRate * (int)ToneSeconds * SourceChannels];
            for (int frame = 0; frame < samples.Length / SourceChannels; frame++)
            {
                samples[frame * SourceChannels] = (float)(0.5 * Math.Sin(2 * Math.PI * ToneHertz * frame / SourceRate)); // left only
            }

            writer.WriteSamples(samples, 0, samples.Length);
        }

        AudioSamples mixed = AudioFile.Read(path);

        AssertToneLengthAndPitch(mixed);
        Assert.Equal(0.25, mixed.Samples.Max(), MixedLevelTolerance);
    }

    [Fact]
    public void LowSampleRate_IsKnownFromTheFile_AndNamesItsNote()
    {
        string low = WriteMonoWav("low.wav", LowRate, ToneSeconds, seconds => (float)(0.5 * Math.Sin(2 * Math.PI * ToneHertz * seconds)));

        AudioSamples samples = AudioFile.Read(low);

        Assert.Equal((AudioFile.SampleRate, LowRate), (samples.SampleRate, samples.SourceSampleRate));
        AssertToneLengthAndPitch(samples); // resampled as before
        Assert.Equal("recorded at 8 kHz, so high notes may be missing", AudioFailures.LowSampleRate(LowRate));
        Assert.Equal("recorded at 11 kHz, so high notes may be missing", AudioFailures.LowSampleRate(11025));
        Assert.Equal(SourceRate, AudioFile.Read(MakeWav()).SourceSampleRate);
    }

    [Fact]
    public void LowSampleRateFile_TheReadingStepLineHasTheNote_AHigherOneHasNone()
    {
        const double clickSeconds = 4;
        var random = new Random(1);
        string low = WriteMonoWav("clicks8k.wav", LowRate, clickSeconds, seconds => (float)(0.5 * Math.Exp(-(seconds % 0.25) / 0.01) * ((random.NextDouble() * 2) - 1)));
        string normal = WriteMonoWav("clicks22k.wav", AudioFile.SampleRate, clickSeconds, seconds => (float)(0.5 * Math.Exp(-(seconds % 0.25) / 0.01) * ((random.NextDouble() * 2) - 1)));
        var lowSteps = new List<AudioStep>();
        var normalSteps = new List<AudioStep>();

        new AudioAddonJob().Transcribe(low, AudioKind.Drums, new RecordingProgress(lowSteps), CancellationToken.None);
        new AudioAddonJob().Transcribe(normal, AudioKind.Drums, new RecordingProgress(normalSteps), CancellationToken.None);

        Assert.Equal("4 s of sound, recorded at 8 kHz, so hi-hats cannot be found", lowSteps.First(step => step.Done && step.Name == AudioStepNames.Reading).Result);
        Assert.Equal("4 s of sound", normalSteps.First(step => step.Done && step.Name == AudioStepNames.Reading).Result);
    }

    private static ISampleProvider Tone() =>
        new SignalGenerator(SourceRate, SourceChannels) { Frequency = ToneHertz, Gain = 0.5, Type = SignalGeneratorType.Sin }
            .Take(TimeSpan.FromSeconds(ToneSeconds));

    private static SampleToWaveProvider16 ToneAsPcm16() => new SampleToWaveProvider16(Tone());

    private static short[] ToneAsMonoPcm16() =>
        [.. Enumerable.Range(0, SourceRate * (int)ToneSeconds)
            .Select(index => (short)(0.5 * short.MaxValue * Math.Sin(2 * Math.PI * ToneHertz * index / SourceRate)))];

    /// <summary>
    /// Writes a mono 16-bit FLAC file with "verbatim" subframes (the samples stored as they are, no compression),
    /// the simplest valid FLAC. The MD5 of the samples is left as zeros, which FLAC allows ("not known").
    /// </summary>
    private static void WriteFlac(string path, short[] samples)
    {
        var bytes = new List<byte>("fLaC"u8.ToArray());

        // STREAMINFO block (the last metadata block, 34 bytes long).
        bytes.AddRange([0x80, 0, 0, 34]);
        AddBigEndian(bytes, FlacBlockSamples, 2);
        AddBigEndian(bytes, FlacBlockSamples, 2);
        AddBigEndian(bytes, 0, 3); // smallest frame size: unknown
        AddBigEndian(bytes, 0, 3); // largest frame size: unknown
        // 20 bits sample rate, 3 bits channels - 1, 5 bits bits per sample - 1, 36 bits total samples.
        AddBigEndian(bytes, ((ulong)SourceRate << 44) | ((ulong)(FlacBitsPerSample - 1) << 36) | (uint)samples.Length, 8);
        bytes.AddRange(new byte[16]);

        int frameNumber = 0;
        for (int start = 0; start < samples.Length; start += FlacBlockSamples)
        {
            int count = Math.Min(FlacBlockSamples, samples.Length - start);
            // Frame header: sync code, block size stored after the frame number, 44.1 kHz, mono, 16 bits.
            var frame = new List<byte> { 0xFF, 0xF8, 0x79, 0x08, (byte)frameNumber };
            AddBigEndian(frame, (ulong)(count - 1), 2);
            frame.Add((byte)Crc(frame, polynomial: 0x07, bits: 8));
            frame.Add(0x02); // subframe header: verbatim
            foreach (short sample in samples.AsSpan(start, count))
            {
                AddBigEndian(frame, (ushort)sample, 2);
            }

            ushort checksum = Crc(frame, polynomial: 0x8005, bits: 16);
            AddBigEndian(frame, checksum, 2);
            bytes.AddRange(frame);
            frameNumber++;
        }

        File.WriteAllBytes(path, [.. bytes]);
    }

    private static void AddBigEndian(List<byte> bytes, ulong value, int byteCount)
    {
        for (int index = byteCount - 1; index >= 0; index--)
        {
            bytes.Add((byte)(value >> (8 * index)));
        }
    }

    /// <summary>The CRC FLAC uses (CRC-8 for a frame header, CRC-16 for a whole frame): MSB first, start value 0.</summary>
    private static ushort Crc(List<byte> data, int polynomial, int bits)
    {
        int topBit = 1 << (bits - 1);
        int mask = (1 << bits) - 1;
        int crc = 0;
        foreach (byte value in data)
        {
            crc ^= value << (bits - 8);
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & topBit) != 0 ? (crc << 1) ^ polynomial : crc << 1;
            }

            crc &= mask;
        }

        return (ushort)crc;
    }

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
