using System.IO;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using NAudio.Wave;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// Plays a backing audio file on its own WASAPI output (shared mode, so other programs keep their sound) beside the song. <see cref="Prepare"/> opens the output
/// for one play; <see cref="Begin"/> starts it at the moment the song's sound is started; <see cref="Stop"/> ends it (Stop, Pause, a closed song, Stop all sound).
/// The volume and Mute can change while it plays. Must be used on the window's thread.
/// </summary>
internal sealed class BackingAudioPlayer : IDisposable
{
    /// <summary>The buffer WASAPI is asked for: short, so the audio is not later than the sound it plays with, long enough for a slow PC not to crackle.</summary>
    private const int RequestedLatencyMilliseconds = 20;

    private WasapiPlayer? player;
    private FramesProvider? provider;
    private Action<string> sayProblem = _ => { };

    /// <summary>How long the audio takes to reach the speakers, measured by WASAPI when the output was opened; 0 when nothing is prepared.</summary>
    public double LatencyMilliseconds { get; private set; }

    /// <summary>True from <see cref="Prepare"/> to <see cref="Stop"/>.</summary>
    public bool IsPrepared => player is not null;

    /// <summary>The volume, 0 (silent) to 1 (the file as it is).</summary>
    public float Volume { get; set; } = 1;

    public bool IsMuted { get; set; }

    /// <summary>
    /// Opens the speakers for one play (nothing is heard until <see cref="Begin"/>). Returns "" or the plain sentence of why the audio cannot play (the song then plays
    /// without it); a speakers' sample rate that differs from the data's gives <see cref="DifferentRate"/>. <paramref name="whenLost"/> gets the sentence
    /// when the speakers go away while the audio plays.
    /// </summary>
    public string Prepare(BackingAudioData data, Action<string> whenLost)
    {
        Stop();
        sayProblem = whenLost;
        WasapiPlayer? opened = null;
        try
        {
            opened = new WasapiPlayerBuilder().WithSharedMode().WithLatency(RequestedLatencyMilliseconds).WithEventSync().Build();
            if (opened.DeviceMixFormat.SampleRate != data.SampleRate)
            {
                opened.Dispose();
                return DifferentRate;
            }

            var frames = new FramesProvider(data, this);
            opened.Init(frames);
            opened.PlaybackStopped += OnStopped;
            LatencyMilliseconds = opened.LatencyMilliseconds;
            (player, provider) = (opened, frames);
            return "";
        }
        catch (Exception error) when (error is COMException or InvalidOperationException or ArgumentException or NotSupportedException or DllNotFoundException or IOException)
        {
            opened?.Dispose();
            return NoOutput;
        }
    }

    public const string NoOutput = "The audio file could not be played because the speakers could not be used. The song plays without it.";

    public const string DifferentRate = "The speakers changed since the audio file was read, so it is read again. It plays from the next Play.";

    /// <summary>Starts the output with the cursor that hands out its frames: the first frames are asked for at once.</summary>
    public void Begin(BackingAudioCursor cursor)
    {
        if (provider is null)
        {
            return;
        }

        provider.Cursor = cursor;
        player?.Play();
    }

    public void Stop()
    {
        WasapiPlayer? stopping = player;
        player = null;
        provider = null;
        LatencyMilliseconds = 0;
        if (stopping is not null)
        {
            stopping.PlaybackStopped -= OnStopped;
            stopping.Dispose();
        }
    }

    /// <summary>The file never ends the output (silence follows it), so an end with an error means the speakers are gone.</summary>
    private void OnStopped(object? sender, StoppedEventArgs eventArgs)
    {
        if (eventArgs.Exception is not null)
        {
            sayProblem(BackingAudioText.SpeakersLost);
        }
    }

    public void Dispose() => Stop();

    /// <summary>The stereo frames of the file as 32-bit floats for WASAPI: what the cursor says, with the volume and Mute (the gain moves to a new value over one buffer, so there is no click).</summary>
    private sealed class FramesProvider(BackingAudioData data, BackingAudioPlayer owner) : IWaveProvider
    {
        private const int Channels = BackingAudioData.Channels;
        private const int BytesPerFrame = Channels * sizeof(float);
        private const float FullScale = 32768f;

        private float gain = owner.IsMuted ? 0 : owner.Volume;

        public BackingAudioCursor? Cursor { get; set; }

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(data.SampleRate, Channels);

        public int Read(Span<byte> buffer)
        {
            int frames = buffer.Length / BytesPerFrame;
            Span<float> output = MemoryMarshal.Cast<byte, float>(buffer[..(frames * BytesPerFrame)]);
            float target = owner.IsMuted ? 0 : owner.Volume;
            float step = (target - gain) / Math.Max(1, frames);
            int written = 0;
            while (written < frames)
            {
                var (fileFrame, count) = Cursor?.Next(frames - written) ?? (BackingAudioCursor.Silence, frames - written);
                for (int frame = 0; frame < count; frame++)
                {
                    gain += step;
                    int at = (written + frame) * Channels;
                    output[at] = fileFrame < 0 ? 0 : data.Samples[(int)((fileFrame + frame) * Channels)] / FullScale * gain;
                    output[at + 1] = fileFrame < 0 ? 0 : data.Samples[(int)(((fileFrame + frame) * Channels) + 1)] / FullScale * gain;
                }

                written += count;
            }

            gain = target;
            return frames * BytesPerFrame;
        }
    }
}
