using System.IO;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// Listens to the default microphone on its own WASAPI capture thread (shared mode, so other programs keep their sound) and tells, about 20 times a second, the pitch it hears
/// (<see cref="TunerInput.Pitch"/>) or that it hears none. <see cref="Start"/> says in a sentence why the microphone cannot be used (and nothing keeps trying again);
/// <see cref="Dispose"/> stops the capture. The events come on the capture thread, not the window's.
/// </summary>
internal sealed class MicrophoneListener : IDisposable
{
    private const int FindingsPerSecond = 20;
    private const int FloatBits = 32;
    private const int ShortBits = 16;
    private const float ShortFullScale = 32768f;
    private const int AccessDeniedCode = unchecked((int)0x80070005);

    public const string NoMicrophone = "No microphone was found. Plug one in and open the Tuner again, or press a string to hear its note.";

    public const string Blocked = "Windows is not giving ScoreShaper any sound from the microphone. In Windows Settings, open Privacy & security, then Microphone, and turn on Microphone access and Let desktop apps access your microphone. Then open the Tuner again.";

    public const string UnknownFormat = "The microphone sends a kind of sound the Tuner cannot read. Press a string to hear its note instead.";

    private WasapiRecorder? recorder;
    private TunerInput? input;
    private int newSamples;
    private readonly MicrophoneSilence silence = new();
    private bool isHintShown;
    private bool isFloat;
    private int channels = 1;
    private int samplesPerFinding;
    private volatile bool isStopped;

    /// <summary>The pitch in hertz heard in the last moment, or null when no clear note is heard.</summary>
    public event Action<double?>? PitchHeard;

    /// <summary>A sentence about why the listening ended (the microphone was unplugged or switched off).</summary>
    public event Action<string>? Problem;

    /// <summary>The hint about a microphone that sends only silence, or "" when the hint goes away; the listening goes on.</summary>
    public event Action<string>? SilenceHint;

    /// <summary>Opens the microphone and starts listening. Returns "" or the plain sentence of why it cannot be used.</summary>
    public string Start()
    {
        WasapiRecorder? opened = null;
        try
        {
            opened = new WasapiRecorderBuilder().WithSharedMode().WithEventSync().Build();
            var format = opened.WaveFormat;
            var standard = format is WaveFormatExtensible extensible ? extensible.ToStandardWaveFormat() : format;
            isFloat = standard.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == FloatBits;
            bool isShort = standard.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == ShortBits;
            if (!isFloat && !isShort)
            {
                opened.Dispose();
                return UnknownFormat;
            }

            channels = Math.Max(1, format.Channels);
            samplesPerFinding = format.SampleRate / FindingsPerSecond;
            input = new TunerInput(format.SampleRate, channels);
            opened.DataAvailable += OnData;
            opened.RecordingStopped += OnStopped;
            opened.StartRecording();
            recorder = opened;
            return "";
        }
        catch (Exception error) when (error is UnauthorizedAccessException or COMException or InvalidOperationException or ArgumentException or NotSupportedException or DllNotFoundException or IOException)
        {
            opened?.Dispose();
            return error is UnauthorizedAccessException || error.HResult == AccessDeniedCode ? Blocked : NoMicrophone;
        }
    }

    public void Dispose()
    {
        isStopped = true;
        var stopping = recorder;
        recorder = null;
        if (stopping is null)
        {
            return;
        }

        stopping.DataAvailable -= OnData;
        stopping.RecordingStopped -= OnStopped;
        stopping.Dispose();
    }

    /// <summary>The recording ended without being asked to: no more sound will come.</summary>
    private void OnStopped(object? sender, StoppedEventArgs eventArgs)
    {
        if (!isStopped)
        {
            Problem?.Invoke(NoMicrophone);
        }
    }

    private void OnData(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        int bytesPerSample = isFloat ? sizeof(float) : sizeof(short);
        int frames = buffer.Length / (bytesPerSample * channels);
        float[] samples = new float[frames * channels];
        if (!flags.HasFlag(AudioClientBufferFlags.Silent))
        {
            for (int index = 0; index < samples.Length; index++)
            {
                samples[index] = ReadSample(buffer, index);
            }
        }

        if (!isStopped && input is not null)
        {
            Add(input, samples, frames);
        }
    }

    /// <summary>One sample of the microphone, -1 to 1; the inputs take turns.</summary>
    private float ReadSample(ReadOnlySpan<byte> buffer, int sampleIndex) => isFloat
        ? BitConverter.ToSingle(buffer.Slice(sampleIndex * sizeof(float), sizeof(float)))
        : BitConverter.ToInt16(buffer.Slice(sampleIndex * sizeof(short), sizeof(short))) / ShortFullScale;

    /// <summary>Keeps the sound and looks for the pitch after every 50 ms of new sound.</summary>
    private void Add(TunerInput heard, float[] samples, int frames)
    {
        heard.Add(samples);
        newSamples += frames;
        if (!heard.IsFull || newSamples < samplesPerFinding)
        {
            return;
        }

        newSamples = 0;
        CheckSilence(heard);
        PitchHeard?.Invoke(heard.Pitch());
    }

    /// <summary>Says when the hint about silence comes or goes (<see cref="MicrophoneSilence"/>).</summary>
    private void CheckSilence(TunerInput heard)
    {
        bool showsHint = silence.ShowsHint(heard.IsSilent);
        if (showsHint != isHintShown)
        {
            isHintShown = showsHint;
            SilenceHint?.Invoke(showsHint ? MicrophoneSilence.Hint : "");
        }
    }
}
