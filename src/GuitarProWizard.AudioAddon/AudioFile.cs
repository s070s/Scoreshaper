using System.Runtime.InteropServices;
using GuitarProWizard.Core.Audio;
using NAudio.Wave;

namespace GuitarProWizard.AudioAddon;

/// <summary>A sound file as one channel of float samples at <see cref="AudioFile.SampleRate"/>; SourceSampleRate is the rate the file had (0 when not known).</summary>
public sealed record AudioSamples(float[] Samples, int SampleRate, int SourceSampleRate = 0)
{
    public double Seconds => (double)Samples.Length / SampleRate;
}

/// <summary>Reads WAV, MP3, FLAC and M4A through Windows Media Foundation (NAudio) into mono samples at one rate.</summary>
public static class AudioFile
{
    /// <summary>The rate every later step works at (librosa's default).</summary>
    public const int SampleRate = 22050;

    /// <summary>The longest file the add-on reads, in seconds (10 minutes); the job checks it with <see cref="ReadSeconds"/> before reading.</summary>
    public const double MostSeconds = AudioFailures.MostMinutes * 60;

    private const int SamplesPerReadPerChannel = 4096;

    // Media Foundation's "no handler for this file" codes; anything else it reports for a file we treat as damaged.
    private const int UnsupportedByteStream = unchecked((int)0xC00D36C4);
    private const int UnsupportedFormat = unchecked((int)0xC00D36B4);

    /// <summary>The length of the file in seconds, read from its header only (cheap, so the app can show it before the job).</summary>
    public static double ReadSeconds(string path)
    {
        using MediaFoundationReader reader = Open(path);
        return reader.TotalTime.TotalSeconds;
    }

    /// <summary>Decodes the whole file, mixes its channels to one and resamples it to <see cref="SampleRate"/>.</summary>
    /// <exception cref="InvalidDataException">The message is one plain sentence (see <see cref="AudioFailures"/>).</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled; nothing is left behind (no temporary files are made).</exception>
    public static AudioSamples Read(string path, CancellationToken cancellation = default)
    {
        using MediaFoundationReader reader = Open(path);
        try
        {
            float[] samples = DecodeToMono(reader, cancellation);
            int sourceSampleRate = reader.WaveFormat.SampleRate;
            if (samples.Length == 0)
            {
                throw new InvalidDataException(AudioFailures.Damaged);
            }

            return new AudioSamples(samples, SampleRate, sourceSampleRate);
        }
        catch (COMException)
        {
            // Media Foundation can also fail halfway through a cut-off file.
            throw new InvalidDataException(AudioFailures.Damaged);
        }
    }

    private static MediaFoundationReader Open(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidDataException(Core.Loading.ReadFailures.CannotOpen(Path.GetFileName(path)));
        }

        if (new FileInfo(path).Length == 0)
        {
            throw new InvalidDataException(AudioFailures.Damaged);
        }

        try
        {
            return new MediaFoundationReader(path);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new InvalidDataException(AudioFailures.NoMediaFoundation, error);
        }
        catch (COMException error)
        {
            bool unknown = error.HResult is UnsupportedByteStream or UnsupportedFormat;
            throw new InvalidDataException(unknown ? AudioFailures.UnknownFormat : AudioFailures.Damaged, error);
        }
    }

    private static float[] DecodeToMono(MediaFoundationReader reader, CancellationToken cancellation)
    {
        ISampleProvider source = reader.ToSampleProvider();
        int channels = source.WaveFormat.Channels;
        var mono = new List<float>();
        var buffer = new float[SamplesPerReadPerChannel * channels];

        int count;
        while ((count = source.Read(buffer)) > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            for (int frame = 0; frame + channels <= count; frame += channels)
            {
                float sum = 0;
                for (int channel = 0; channel < channels; channel++)
                {
                    sum += buffer[frame + channel];
                }

                mono.Add(sum / channels);
            }
        }

        return Resampler.Resample([.. mono], source.WaveFormat.SampleRate, SampleRate, cancellation);
    }
}
