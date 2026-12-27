using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// The app's one sound: the playback engine and its thread, made on first use, with Windows' MIDI output or the sampled sound (the person's choice in
/// Settings, Sound; Windows' sound is the fallback). One song plays at a
/// time: a player that claims the sound tells the one before that it was taken away (its Play button goes back). Claim
/// and Release are called on the window's thread.
/// </summary>
internal static class SoundDevice
{
    private static readonly Lazy<(PlaybackEngine Engine, SoundThread Thread, WindowsMidiOutput Windows, SwitchedOutput Output, SampledSound Sampled)> Parts = new(Create);
    private static object? owner;
    private static Action? takenAway;
    private static bool isAfterLoad;

    public const string NoOutputSentence = "Windows has no MIDI sound output now. Check the sound settings and press Play again.";

    public static PlaybackEngine Engine => Parts.Value.Engine;

    /// <summary>Which settings choose the sound; set once by the main window (until then the defaults count).</summary>
    public static Func<SoundSettings> ChoiceOf { get; set; } = () => new SoundSettings();

    /// <summary>A sentence for the person about the sound ("Loading sounds…", or why Windows' sound plays), "" when the loading note is done; raised on any thread.</summary>
    public static event Action<string>? Notice;

    /// <summary>False when the sound in use has no output (Windows has no MIDI output and the sampled sound is not in use); then nothing can sound and the player says so.</summary>
    public static bool IsAvailable => Parts.Value.Output.IsAvailable;

    /// <summary>The name of the sound in use, for the sound log line.</summary>
    public static string EngineName => Parts.Value.Output.IsSampled ? "ScoreShaper" : "Windows";

    /// <summary>How much later than the notes are sent they are heard: the sampled sound's buffer; 0 for Windows' sound. Added to the play line's delay.</summary>
    public static double EngineDelayMilliseconds => Parts.Value.Sampled.DelayMilliseconds;

    /// <summary>
    /// Makes the sound ready for what Settings say, at the start of a Play. Null when it is ready now; else the sampled sound is still loading on a pool thread
    /// (the task never fails) and the song starts when it is done.
    /// </summary>
    public static Task? Prepare() => Parts.Value.Sampled.Prepare(ChoiceOf(), isAfterLoad ? SoundAsker.AfterLoad : SoundAsker.Play);

    /// <summary>Runs what waited for the sounds to load: it does not try failed speakers once more, else it would wait again and again. The window's thread.</summary>
    public static void RunAfterLoad(Action action)
    {
        isAfterLoad = true;
        try
        {
            action();
        }
        finally
        {
            isAfterLoad = false;
        }
    }

    /// <summary>The person changed the choice in Settings: Windows' sound is used at once when no song plays (the sampled one is let go); the sampled one loads at the next Play.</summary>
    public static void ChoiceChanged()
    {
        // A load that runs for another choice is withdrawn also while a song plays; the output of that song stays.
        Parts.Value.Sampled.Want(ChoiceOf());
        if (!Engine.IsPlaying && ChoiceOf().Engine == SoundEngine.Windows)
        {
            Parts.Value.Sampled.UseWindows();
        }
    }

    /// <summary>Makes <paramref name="who"/> the one that plays; the one before is told through the action it gave, so its Play button goes back.</summary>
    public static PlaybackEngine Claim(object who, Action onTakenAway)
    {
        if (!ReferenceEquals(owner, who))
        {
            var previous = takenAway;
            (owner, takenAway) = (who, onTakenAway);
            previous?.Invoke();
        }

        return Engine;
    }

    /// <summary>The keys a person holds on the MIDI keyboard or the keyboard piano; the engine leaves them sounding.</summary>
    public static LiveKeyPlayer? HeldKeys { get; set; }

    /// <summary>True while a song plays through the engine (read from any thread).</summary>
    public static bool IsPlaying => Engine.IsPlaying;

    /// <summary>
    /// Sends one message straight to the output, beside a song that may be playing: a key played on a MIDI keyboard. Any thread; the output
    /// is locked, so it never mixes with the engine's own messages.
    /// </summary>
    public static void SendLive(int message)
    {
        if ((!Parts.Value.Output.IsSampled || Parts.Value.Sampled.IsAsleep) && ChoiceOf().Engine == SoundEngine.ScoreShaper)
        {
            // The first key of a keyboard starts loading the sampled sound; until it is ready the key sounds on Windows' sound.
            // A key after a pause also looks whether other speakers were chosen meanwhile.
            _ = Parts.Value.Sampled.Prepare(ChoiceOf(), SoundAsker.KeyboardKey);
        }

        Parts.Value.Output.Send(message);
    }

    /// <summary>Ends every note and lifts the sustain pedal on every channel, also those no player owns (Stop all sound), on whichever sound is in use. Nothing is sent while the output is not open: nothing sounds then.</summary>
    public static void StopEverything()
    {
        if (!Parts.IsValueCreated || !Parts.Value.Output.IsOpen)
        {
            return;
        }

        foreach (int message in MidiLiveSound.StopEverything())
        {
            Parts.Value.Output.Send(message);
        }

        Parts.Value.Output.Synth?.StopAll();
    }

    /// <summary>The engine started (or changed) playing: the sound thread begins pumping.</summary>
    public static void Started() => Parts.Value.Thread.Wake();

    /// <summary>The player is done with the sound (its window closed).</summary>
    public static void Release(object who)
    {
        if (!ReferenceEquals(owner, who))
        {
            return;
        }

        Engine.Stop();
        (owner, takenAway) = (null, null);
    }

    /// <summary>The app closes: the sound stops and the output is let go.</summary>
    public static void Close()
    {
        if (!Parts.IsValueCreated)
        {
            return;
        }

        Parts.Value.Engine.Stop();
        Parts.Value.Thread.Dispose();
        Parts.Value.Sampled.Dispose();
        Parts.Value.Windows.Dispose();
    }

    private static (PlaybackEngine, SoundThread, WindowsMidiOutput, SwitchedOutput, SampledSound) Create()
    {
        var windows = new WindowsMidiOutput();
        var output = new SwitchedOutput(windows);
        var sampled = new SampledSound(output);
        sampled.Notice += sentence => Notice?.Invoke(sentence);
        var engine = new PlaybackEngine(output, new StopwatchClock())
        {
            IsKeyHeld = (channel, key) => HeldKeys?.IsKeyHeld(channel, key) == true,
            IsAnythingHeld = channel => HeldKeys?.IsAnythingHeld(channel) == true,
            IsPedalDown = channel => HeldKeys?.IsPedalDown(channel) == true,
        };
        return (engine, new SoundThread(engine), windows, output, sampled);
    }
}
