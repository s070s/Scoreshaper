using System.Runtime.InteropServices;
using MeltySynth;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// The sampled sound on the speakers: <see cref="SampledSynth"/> makes the samples and NAudio's WASAPI player (shared mode, so other programs keep their
/// sound) plays them. Opened once the bank is loaded; if the sound device stops with an error (headphones unplugged), <see cref="Failed"/> is raised and the
/// app goes back to Windows' sound.
/// </summary>
internal sealed class SampledOutput : IDisposable
{
    /// <summary>The buffer WASAPI is asked for: short enough for a key to sound at once, long enough for a slow PC not to crackle.</summary>
    private const int RequestedLatencyMilliseconds = 40;

    private readonly WasapiPlayer player;
    private bool isDisposed;

    private SampledOutput(WasapiPlayer player, SampledSynth synth)
    {
        this.player = player;
        Synth = synth;
    }

    public SampledSynth Synth { get; }

    /// <summary>How long a sound takes to reach the speakers, measured once by WASAPI when the stream was opened.</summary>
    public double DelayMilliseconds { get; private set; }

    /// <summary>The sound device that was Windows' default when the output was opened; null when Windows did not say.</summary>
    public string? DeviceId { get; private set; }

    /// <summary>Windows' default sound output now, or null when there is none.</summary>
    public static string? DefaultDeviceId()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            if (!enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var device))
            {
                return null;
            }

            using (device)
            {
                return device.ID;
            }
        }
        catch (COMException)
        {
            return null;
        }
    }

    /// <summary>Raised on a pool thread when the speakers' stream ended by an error, with that error.</summary>
    public event Action<SampledOutput, Exception>? Failed;

    /// <summary>Opens the speakers for the bank and starts the stream (it plays silence until a note comes). Throws when Windows has no usable sound device.</summary>
    public static SampledOutput Open(SoundFont bank)
    {
        WasapiPlayer player = new WasapiPlayerBuilder().WithSharedMode().WithLatency(RequestedLatencyMilliseconds).WithEventSync().Build();
        try
        {
            var synth = new SampledSynth(bank, player.DeviceMixFormat.SampleRate);
            var output = new SampledOutput(player, synth) { DeviceId = DefaultDeviceId() };
            player.Init(new SynthWaveProvider(synth));
            output.DelayMilliseconds = player.LatencyMilliseconds;
            player.PlaybackStopped += output.OnStopped;
            player.Play();
            return output;
        }
        catch
        {
            player.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (isDisposed)
        {
            return;
        }

        isDisposed = true;
        player.PlaybackStopped -= OnStopped;
        player.Dispose();
    }

    private void OnStopped(object? sender, StoppedEventArgs eventArgs)
    {
        if (eventArgs.Exception is not null && !isDisposed)
        {
            Failed?.Invoke(this, eventArgs.Exception);
        }
    }

    /// <summary>The synth's two channels as the interleaved 32-bit floats WASAPI takes.</summary>
    private sealed class SynthWaveProvider(SampledSynth synth) : IWaveProvider
    {
        private const int Channels = 2;
        private const int BytesPerFrame = Channels * sizeof(float);

        private float[] left = [];
        private float[] right = [];

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(synth.SampleRate, Channels);

        public int Read(Span<byte> buffer)
        {
            int frames = buffer.Length / BytesPerFrame;
            if (left.Length < frames)
            {
                left = new float[frames];
                right = new float[frames];
            }

            synth.Render(left.AsSpan(0, frames), right.AsSpan(0, frames));
            Span<float> samples = MemoryMarshal.Cast<byte, float>(buffer[..(frames * BytesPerFrame)]);
            for (int frame = 0; frame < frames; frame++)
            {
                samples[frame * Channels] = left[frame];
                samples[(frame * Channels) + 1] = right[frame];
            }

            return frames * BytesPerFrame;
        }
    }
}
