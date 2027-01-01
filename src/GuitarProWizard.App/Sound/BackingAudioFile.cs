using System.IO;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Playback;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// A backing audio file read into memory for playing: 16-bit stereo frames at the speakers' sample rate (a mono file is played on both sides; of a file with more than two
/// channels the first two are left and right and all others are added to both, so no channel is lost), with its waveform. Memory is about 10 MB for each minute. Needs no window or sound device, so it is made on a pool thread when the file is
/// added and the tests read generated files with it.
/// </summary>
public sealed class BackingAudioData
{
    public const int Channels = 2;

    /// <summary>Only the first <paramref name="sampleCount"/> samples are the file's; what is behind them is spare room.</summary>
    public BackingAudioData(string path, short[] samples, int sampleCount, int sampleRate)
    {
        Path = path;
        Samples = samples;
        SampleRate = sampleRate;
        Frames = sampleCount / Channels;
        Peaks = BackingWaveform.Peaks(samples.AsSpan(0, sampleCount), Channels, sampleRate);
    }

    public string Path { get; }

    /// <summary>The interleaved left and right samples.</summary>
    public short[] Samples { get; }

    public int SampleRate { get; }

    /// <summary>The waveform: the loudest sample of every 20 ms (<see cref="BackingWaveform.BinsPerSecond"/>), 0 to 1.</summary>
    public IReadOnlyList<float> Peaks { get; }

    public long Frames { get; }

    public double Seconds => (double)Frames / SampleRate;
}

/// <summary>Reads WAV, MP3, FLAC and M4A files through Windows Media Foundation (NAudio), as the Audio Add-on does.</summary>
public static class BackingAudioFile
{
    /// <summary>The rate used when Windows cannot say what the speakers play at.</summary>
    public const int FallbackSampleRate = 48000;

    private const int FramesPerRead = 4096;
    private const float FullScale = 32767f;

    // How loud channel 3 and up are on each side.
    private const float ExtraChannelShare = 0.7f;

    /// <summary>The words of the file open dialog's filter: the kinds the Editor plays along with.</summary>
    public static IReadOnlyList<string> Endings => AudioChoice.SoundEndings;

    /// <summary>True for a file whose ending is one the Editor plays along with (a dropped file is looked at by this).</summary>
    public static bool IsAudioFile(string path) => Endings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>The sample rate the default speakers play at (shared mode), or <see cref="FallbackSampleRate"/> when Windows does not say.</summary>
    public static int SpeakersSampleRate()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            using var client = device.CreateAudioClient();
            return client.MixFormat.SampleRate;
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or NotSupportedException or DllNotFoundException)
        {
            return FallbackSampleRate;
        }
    }

    /// <summary>
    /// Reads the whole file as stereo frames at <paramref name="sampleRate"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">The message is one plain sentence (see <see cref="AudioFailures"/>).</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static BackingAudioData Load(string path, int sampleRate, CancellationToken cancellation = default)
    {
        using MediaFoundationReader reader = Open(path);
        try
        {
            BackingAudioSamples samples = Decode(path, reader, sampleRate, cancellation);
            if (samples.Count == 0)
            {
                throw new InvalidDataException(AudioFailures.Damaged);
            }

            return new BackingAudioData(path, samples.Array, samples.Count, sampleRate);
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // Media Foundation can also fail halfway through a cut-off file.
            throw new InvalidDataException(SoundFileFailures.WhyNotOpened(path) ?? AudioFailures.Damaged, error);
        }
    }

    private static MediaFoundationReader Open(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length == 0)
        {
            throw new InvalidDataException(AudioFailures.Damaged);
        }

        try
        {
            return CreateReader(path);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new InvalidDataException(AudioFailures.NoMediaFoundation, error);
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException(SoundFileFailures.AfterFailedRead(path, error.HResult), error);
        }
    }

    // Asks for float samples, so a recording above full level is not cut flat; a file Windows cannot give as floats is read as before.
    private static MediaFoundationReader CreateReader(string path)
    {
        try
        {
            return new MediaFoundationReader(path, new MediaFoundationReader.MediaFoundationReaderSettings { RequestFloatOutput = true });
        }
        catch (COMException)
        {
            return new MediaFoundationReader(path);
        }
    }

    private static BackingAudioSamples Decode(string path, MediaFoundationReader reader, int sampleRate, CancellationToken cancellation)
    {
        long most = BackingAudioRoom.MostSamples(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);
        long claimed = BackingAudioRoom.SamplesOf(reader.TotalTime, sampleRate);
        long room = BackingAudioRoom.SamplesToKeep(claimed, most, () => CountSamples(path, sampleRate, most, cancellation));
        var samples = new BackingAudioSamples(room, sampleRate, most);
        float loudest = 0;
        foreach (var (left, right) in ReadFrames(reader, sampleRate, cancellation))
        {
            loudest = Math.Max(loudest, Math.Max(Math.Abs(left), Math.Abs(right)));
            samples.Add(ToSample(left), ToSample(right));
        }

        // A recording above full level was just cut flat: it is read once more, brought down as a whole.
        return loudest <= 1 ? samples : ReadBroughtDown(path, sampleRate, new BackingAudioSamples(room, sampleRate, most), loudest, cancellation);
    }

    private static BackingAudioSamples ReadBroughtDown(string path, int sampleRate, BackingAudioSamples samples, float loudest, CancellationToken cancellation)
    {
        using MediaFoundationReader reader = Open(path);
        foreach (var (left, right) in ReadFrames(reader, sampleRate, cancellation))
        {
            samples.Add(ToSample(left / loudest), ToSample(right / loudest));
        }

        return samples;
    }

    // Reads a file once without keeping anything, and no further than just past the limit.
    private static long CountSamples(string path, int sampleRate, long most, CancellationToken cancellation)
    {
        using MediaFoundationReader reader = Open(path);
        long count = 0;
        foreach (var _ in ReadFrames(reader, sampleRate, cancellation))
        {
            count += BackingAudioData.Channels;
            if (count > most)
            {
                break;
            }
        }

        return count;
    }

    private static IEnumerable<(float Left, float Right)> ReadFrames(MediaFoundationReader reader, int sampleRate, CancellationToken cancellation)
    {
        ISampleProvider source = reader.ToSampleProvider();
        if (source.WaveFormat.SampleRate != sampleRate)
        {
            source = new WdlResamplingSampleProvider(source, sampleRate);
        }

        int channels = source.WaveFormat.Channels;
        var buffer = new float[FramesPerRead * channels];
        int count;
        while ((count = source.Read(buffer)) > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            for (int frame = 0; frame + channels <= count; frame += channels)
            {
                // A mono file sounds on both sides; channel 3 and up sound on both sides too.
                float right = channels > 1 ? buffer[frame + 1] : buffer[frame];
                float others = 0;
                for (int channel = 2; channel < channels; channel++)
                {
                    others += buffer[frame + channel] * ExtraChannelShare;
                }

                yield return (buffer[frame] + others, right + others);
            }
        }
    }

    private static short ToSample(float value) => (short)Math.Clamp((int)MathF.Round(value * FullScale), -short.MaxValue, short.MaxValue);
}
