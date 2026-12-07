using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;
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
