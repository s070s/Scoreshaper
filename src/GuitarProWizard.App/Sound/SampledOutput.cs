using System.Runtime.InteropServices;
using GuitarProWizard.Core.Playback;
using MeltySynth;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// The sampled sound on the speakers: <see cref="SampledSynth"/> makes the samples and NAudio's WASAPI player (shared mode, so other programs keep their
/// sound) plays them. Opened once the bank is loaded; if the sound device stops with an error (headphones unplugged), <see cref="Failed"/> is raised and the
/// app goes back to Windows' sound. A stream with nothing to play is stopped after a while (<see cref="IdleStream"/>) and the next message starts it again;
/// the bank stays loaded.
/// </summary>
internal sealed class SampledOutput : IDisposable
{
    /// <summary>The buffer WASAPI is asked for: short enough for a key to sound at once, long enough for a slow PC not to crackle.</summary>
    private const int RequestedLatencyMilliseconds = 40;

    private const int IdleCheckMilliseconds = 1000;

    private readonly WasapiPlayer player;
    private readonly object streamGate = new();
    private readonly IdleStream idle = new(new StopwatchClock());
    private Timer? idleCheck;
    private bool isDisposed;
    private volatile bool isAsleep;

    private SampledOutput(WasapiPlayer player, SampledSynth synth)
    {
        this.player = player;
        Synth = synth;
    }

    public SampledSynth Synth { get; }

    /// <summary>True while the stream is stopped because nothing was played for a while.</summary>
    public bool IsAsleep => isAsleep;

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
            var synth = new SampledSynth(bank, SpeakerRate.ForEngine(player.DeviceMixFormat.SampleRate));
            var output = new SampledOutput(player, synth) { DeviceId = DefaultDeviceId() };
            player.Init(new SynthWaveProvider(synth));
            output.DelayMilliseconds = player.LatencyMilliseconds;
            player.PlaybackStopped += output.OnStopped;
            player.Play();
            synth.MessageSent += output.Wake;
            output.idleCheck = new Timer(_ => output.SleepWhenIdle(), null, IdleCheckMilliseconds, IdleCheckMilliseconds);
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
        lock (streamGate)
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
        }

        idleCheck?.Dispose();
        Synth.MessageSent -= Wake;
        player.PlaybackStopped -= OnStopped;
        player.Dispose();
    }

    private void OnStopped(object? sender, StoppedEventArgs eventArgs)
    {
        if (eventArgs.Exception is not null && !isDisposed)
        {
            RaiseFailed(eventArgs.Exception);
        }
    }

    // On a pool thread: the handler takes the sound's lock and closes this output, which must not happen inside a lock or a thread of the stream.
    private void RaiseFailed(Exception error) => Task.Run(() => Failed?.Invoke(this, error));

    private void Wake()
    {
        lock (streamGate)
        {
            idle.Used();
            if (!isAsleep || isDisposed)
            {
                return;
            }

            isAsleep = false;
            TryChangeStream(player.Play);
        }
    }

    private void SleepWhenIdle()
    {
        lock (streamGate)
        {
            if (isDisposed || isAsleep || !idle.HasRestedLongEnough(SoundDevice.IsPlaying, Synth.ActiveVoiceCount))
            {
                return;
            }

            isAsleep = true;
            TryChangeStream(player.Stop);
        }
    }

    private void TryChangeStream(Action change)
    {
        try
        {
            change();
        }
        catch (Exception error)
        {
            // As when opening: WASAPI reports a lost device in several ways, and all mean "no sound from the speakers".
            RaiseFailed(error);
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
