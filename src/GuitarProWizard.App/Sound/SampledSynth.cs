using System.IO;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using MeltySynth;

namespace GuitarProWizard.App.Sound;

/// <summary>A song rendered to samples: the two channels, each as many values as the song is long (floats from -1 to 1).</summary>
public sealed record RenderedSound(float[] Left, float[] Right, int SampleRate)
{
    /// <summary>The loudest value of either channel, as a number from 0 up (1 and above clips).</summary>
    public float Peak => Math.Max(Left.Length == 0 ? 0 : Left.Max(sample => Math.Abs(sample)), Right.Length == 0 ? 0 : Right.Max(sample => Math.Abs(sample)));
}

/// <summary>
/// The sampled sound: the playback engine's channel messages go to MeltySynth, which plays a sound bank (SF2) and makes the samples; where the samples go is
/// not its business (the speakers through <see cref="SampledOutput"/>, or an array through <see cref="RenderSong"/>), so it needs no sound device.
/// Messages come from the sound thread and the keyboard threads while the speakers' thread asks for samples, so every call takes one lock.
/// </summary>
public sealed class SampledSynth : ISoundOutput
{
    public const int DefaultSampleRate = 44100;

    public const string ChosenUnreadableSentence = "The sound bank you chose could not be read, so Windows' sound plays. Choose another bank in All settings, Sound.";

    public const string SpeakersSentence = "ScoreShaper's sound could not reach your speakers, so Windows' sound plays.";

    private const int AllSoundOffController = 120;
    private const int AllNotesOffController = 123;
    private const int DataMask = 0x7F;
    private const double MillisecondsPerSecond = 1000.0;

    // The most MeltySynth allows. With its own 64 a full band cuts off bass notes and chords that still ring.
    private const int MostVoices = 256;

    private readonly object gate = new();
    private readonly Synthesizer synthesizer;

    public SampledSynth(SoundFont bank, int sampleRate = DefaultSampleRate)
    {
        SampleRate = sampleRate;
        synthesizer = new Synthesizer(bank, new SynthesizerSettings(sampleRate) { MaximumPolyphony = MostVoices });
    }

    public int SampleRate { get; }

    /// <summary>Raised for every message, before the synth takes it, so a stopped stream is running again when the note is rendered.</summary>
    public event Action? MessageSent;

    /// <summary>How many notes sound now (a note that ends keeps its voice until it has faded out).</summary>
    public int ActiveVoiceCount
    {
        get
        {
            lock (gate)
            {
                return synthesizer.ActiveVoiceCount;
            }
        }
    }

    /// <summary>Reads a sound bank file; throws when it is not a readable SF2 (see <see cref="ProblemOf"/>).</summary>
    public static SoundFont LoadBank(string path)
    {
        var bank = new SoundFont(path);
        // MeltySynth checks each loop place on its own; a loop that ends before it starts would end the speakers' stream when the sound is played.
        bool hasReversedLoop = bank.Instruments.SelectMany(instrument => instrument.Regions)
            .Any(region => region.SampleModes != LoopMode.NoLoop && region.SampleEndLoop < region.SampleStartLoop);
        return hasReversedLoop ? throw new InvalidDataException("A loop of the sound bank ends before it starts.") : bank;
    }

    /// <summary>"" when the file loads as a sound bank, else a plain sentence. Reads the whole file, so call it on a pool thread.</summary>
    public static string ProblemOf(string path)
    {
        string quickProblem = SoundBankFile.Problem(path);
        if (quickProblem.Length > 0)
        {
            return quickProblem;
        }

        try
        {
            _ = LoadBank(path);
            return "";
        }
        catch (Exception)
        {
            // The loader throws different exceptions for each kind of damage; they all mean the same to the person.
            return SoundBankFile.NotABankSentence;
        }
    }

    /// <summary>The sentence for a sound that ended with <paramref name="error"/> while it played.</summary>
    public static string StreamFailureSentence(Exception error, bool usesChosenBank)
    {
        // Windows reports the trouble of a sound device as a COM error; every other error comes from making the samples, so from the bank.
        bool isFromTheBank = error is not ExternalException && usesChosenBank;
        return isFromTheBank ? ChosenUnreadableSentence : SpeakersSentence;
    }

    public void Send(int message)
    {
        int status = message & 0xFF;
        int channel = status & 0x0F;
        int command = status & 0xF0;
        int first = (message >> 8) & DataMask;
        int second = (message >> 16) & DataMask;
        MessageSent?.Invoke();
        lock (gate)
        {
            if (command == SoundEvent.ControllerKind && first == AllSoundOffController)
            {
                synthesizer.NoteOffAll(channel, immediate: true);
            }
            else if (command == SoundEvent.ControllerKind && first == AllNotesOffController)
            {
                synthesizer.NoteOffAll(channel, immediate: false);
            }
            else
            {
                synthesizer.ProcessMidiMessage(channel, command, first, second);
            }
        }
    }

    /// <summary>Fills both channels with the next samples; with no note sounding they are silent.</summary>
    public void Render(Span<float> left, Span<float> right)
    {
        lock (gate)
        {
            synthesizer.Render(left, right);
        }
    }

    /// <summary>Silences every note at once and lifts every pedal (Stop all sound).</summary>
    public void StopAll()
    {
        lock (gate)
        {
            synthesizer.NoteOffAll(immediate: true);
            synthesizer.ResetAllControllers();
        }
    }

    /// <summary>
    /// Plays a whole song into arrays: each message is sent at its time, then <paramref name="tailMilliseconds"/> more are rendered so the last notes ring out.
    /// The checks of the sound (length, not silent, no clipping) use it, and so could an export of the song as audio.
    /// </summary>
    public RenderedSound RenderSong(SoundTimeline timeline, int tailMilliseconds)
    {
        int total = SamplesAt(timeline.LengthMilliseconds + tailMilliseconds);
        var left = new float[total];
        var right = new float[total];
        int done = 0;
        foreach (SoundEvent message in timeline.Events)
        {
            int due = Math.Min(total, SamplesAt(message.Milliseconds));
            if (due > done)
            {
                Render(left.AsSpan(done, due - done), right.AsSpan(done, due - done));
                done = due;
            }

            Send(message.Packed);
        }

        Render(left.AsSpan(done), right.AsSpan(done));
        return new RenderedSound(left, right, SampleRate);
    }

    private int SamplesAt(double milliseconds) => (int)Math.Ceiling(milliseconds * SampleRate / MillisecondsPerSecond);
}
