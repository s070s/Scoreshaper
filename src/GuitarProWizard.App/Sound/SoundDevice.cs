using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// The app's one sound: Windows' MIDI output, the playback engine and its thread, made on first use. One song plays at a
/// time: a player that claims the sound tells the one before that it was taken away (its Play button goes back). Claim
/// and Release are called on the window's thread.
/// </summary>
internal static class SoundDevice
{
    private static readonly Lazy<(PlaybackEngine Engine, SoundThread Thread, WindowsMidiOutput Output)> Parts = new(Create);
    private static object? owner;
    private static Action? takenAway;

    public const string NoOutputSentence = "Windows has no MIDI sound output now. Check the sound settings and press Play again.";

    public static PlaybackEngine Engine => Parts.Value.Engine;

    /// <summary>False when Windows has no MIDI output (then nothing can sound and the player says so).</summary>
    public static bool IsAvailable => Parts.Value.Output.IsAvailable;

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

    /// <summary>True while a song plays through the engine (read from any thread).</summary>
    public static bool IsPlaying => Engine.IsPlaying;

    /// <summary>
    /// Sends one message straight to the output, beside a song that may be playing: a key played on a MIDI keyboard. Any thread; the output
    /// is locked, so it never mixes with the engine's own messages.
    /// </summary>
    public static void SendLive(int message) => Parts.Value.Output.Send(message);

    /// <summary>Ends every note and lifts the sustain pedal on every channel, also those no player owns (Stop all sound). Nothing is sent while the output is not open: nothing sounds then.</summary>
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
        Parts.Value.Output.Dispose();
    }

    private static (PlaybackEngine, SoundThread, WindowsMidiOutput) Create()
    {
        var output = new WindowsMidiOutput();
        var engine = new PlaybackEngine(output, new StopwatchClock());
        return (engine, new SoundThread(engine), output);
    }
}
