using System.Runtime.InteropServices;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Playback;
using NAudio.Wave;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// A sound file as one channel of float samples at <see cref="AudioFile.SampleRate"/>; SourceSampleRate is the rate the file had and
/// ClaimedSeconds the length its head claims (0 when not known).
/// </summary>
public sealed record AudioSamples(float[] Samples, int SampleRate, int SourceSampleRate = 0, double ClaimedSeconds = 0, int SourceChannels = 0)
{
    public double Seconds => (double)Samples.Length / SampleRate;
}

/// <summary>Reads WAV, MP3, FLAC and M4A through Windows Media Foundation (NAudio) into mono samples at one rate.</summary>
public static class AudioFile
{
    /// <summary>The rate every later step works at (librosa's default).</summary>
    public const int SampleRate = 22050;

    /// <summary>The longest file the add-on reads, in seconds (10 minutes).</summary>
    public const double MostSeconds = AudioFailures.MostMinutes * 60;

    // The padding of MP3 and M4A must not get a song of exactly 10 minutes refused.
    private const double SparedSeconds = 0.5;

    private const int SamplesPerReadPerChannel = 4096;

    // A mix with less than this share of the loudest channel's energy (20 dB below it) was cancelled out.
    private const double LeastShareOfTheLoudest = 0.01;

    /// <summary>The length the head of the file claims, in seconds (cheap; it can be wrong, so only the expected time goes by it).</summary>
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
            float[] samples = DecodeToMono(reader.ToSampleProvider(), null, out int? lostChannel, cancellation);
            if (lostChannel is not null)
            {
                using MediaFoundationReader again = Open(path);
                samples = DecodeToMono(again.ToSampleProvider(), lostChannel, out _, cancellation);
            }

            int sourceSampleRate = reader.WaveFormat.SampleRate;
            if (samples.Length == 0)
            {
                throw new InvalidDataException(AudioFailures.Damaged);
            }

            return new AudioSamples(samples, SampleRate, sourceSampleRate, reader.TotalTime.TotalSeconds, reader.WaveFormat.Channels);
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // Media Foundation can also fail halfway through a cut-off file.
            throw new InvalidDataException(SoundFileFailures.WhyNotOpened(path) ?? AudioFailures.Damaged, error);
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

    /// <summary>All of the source as one channel at <see cref="SampleRate"/>, no louder than full level.</summary>
    /// <param name="onlyChannel">The one channel to take; null for the mix of all.</param>
    /// <param name="lostChannel">
    /// The loudest channel, when the mix lost nearly all of it because another one is its mirror image (a balanced cable in a stereo input): read the
    /// source again with that channel alone. Null when the mix is good.
    /// </param>
    /// <exception cref="InvalidDataException">The sound is longer than <see cref="MostSeconds"/>.</exception>
    internal static float[] DecodeToMono(ISampleProvider source, int? onlyChannel, out int? lostChannel, CancellationToken cancellation)
    {
        // Counted while reading: the length in the head of a file can be wrong either way.
        long mostFrames = (long)((MostSeconds + SparedSeconds) * source.WaveFormat.SampleRate);
        int channels = source.WaveFormat.Channels;
        var mono = new List<float>();
        var loudestOfChannel = new float[channels];
        var energyOfChannel = new double[channels];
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
                    float sample = buffer[frame + channel];
                    sum += sample;
                    loudestOfChannel[channel] = Math.Max(loudestOfChannel[channel], Math.Abs(sample));
                    energyOfChannel[channel] += sample * sample;
                }

                mono.Add(onlyChannel is { } taken ? buffer[frame + taken] : sum);
            }

            if (mono.Count > mostFrames)
            {
                throw new InvalidDataException(AudioFailures.TooLong);
            }
        }

        float[] samples = [.. mono];
        // One and two channels are averaged; of more, the empty inputs do not count, or they would make the instrument quiet.
        int divisor = onlyChannel is not null ? 1 : channels > 2 ? Math.Max(1, loudestOfChannel.Count(loudest => loudest > AudioChoice.SilentChannelLevel)) : channels;
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] /= divisor;
        }

        double loudestEnergy = energyOfChannel.Max();
        bool isLost = onlyChannel is null && samples.Sum(sample => (double)sample * sample) < loudestEnergy * LeastShareOfTheLoudest;
        lostChannel = isLost ? Array.IndexOf(energyOfChannel, loudestEnergy) : null;
        BringDownToFullLevel(samples);
        return Resampler.Resample(samples, source.WaveFormat.SampleRate, SampleRate, cancellation);
    }

    private static void BringDownToFullLevel(float[] samples)
    {
        float loudest = samples.Length == 0 ? 0 : samples.Max(sample => Math.Abs(sample));
        if (loudest <= 1)
        {
            return;
        }

        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] /= loudest;
        }
    }
}
