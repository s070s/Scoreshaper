using System.Windows.Threading;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// Plays one song at a time through the app's playback engine: the notes go through the app's sound (SoundDevice). The
/// song starts at once, or as soon as the sampled sound has loaded, and the last notes ring out. When another player of the app starts, this one stops and says it
/// finished. Must be used on the window's thread; <see cref="Finished"/> is raised there too.
/// </summary>
public sealed class SongPlayer : IDisposable
{
    private const string UnreadableSentence = "This sound could not be read. Make the part again and press Play.";

    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly SongPlayState state = new();
    private bool loopsItself;
    private bool isLogged = true;
    private double lineDelay;
    private TimeSpan? loopStart;
    private TimeSpan? loopEnd;
    private TimeSpan? playsUntil;
    private int playRequest;
    private string engineName = "";

    public SongPlayer()
    {
        SoundDevice.Engine.Finished += OnEngineFinished;
        SoundDevice.Engine.OutputLost += OnOutputLost;
    }

    /// <summary>False for a player of single notes (the Editor's typed notes, the Tuning window): its plays are not worth a line in sound.log.</summary>
    public bool LogsPlays { get; init; } = true;

    /// <summary>Raised when another player took the sound; while nobody listens to it, <see cref="Finished"/> is raised instead.</summary>
    public event Action? TakenAway;

    /// <summary>Raised when the sound ended by itself or was taken by another player ("", see <see cref="TakenAway"/>), or could not be played or was stopped by a sleep of the PC (a plain sentence).</summary>
    public event Action<string>? Finished;

    /// <summary>How much later the play line is drawn than the notes are sent (the sound reaches the ears late); also while playing.</summary>
    public double LineDelayMilliseconds
    {
        get => lineDelay;
        set
        {
            lineDelay = value;
            if (state.HasStarted)
            {
                SoundDevice.Engine.OutputDelayMilliseconds = value + SoundDevice.EngineDelayMilliseconds;
            }
        }
    }

    /// <summary>True from Play until Stop: a song is loaded (the position means something only then).</summary>
    public bool HasSound => state.HasSound;

    /// <summary>True when the song plays (it owns the engine); false while it still waits for the sounds.</summary>
    public bool HasStarted => state.HasStarted;

    /// <summary>Changes with every Play and Stop: what waited for this song sees whether something else was started or stopped meanwhile.</summary>
    public int PlayRequest => playRequest;

    /// <summary>Where the sound is now (what is heard, the output's delay taken into account); the asked start while the song waits for the sounds.</summary>
    public TimeSpan Position => state.HasStarted ? TimeSpan.FromMilliseconds(SoundDevice.Engine.Position) : state.WaitingPosition;

    /// <summary>
    /// The song time heard now in milliseconds, before the start during a count-in (see <see cref="PlaybackEngine.HeardSongTime"/>); the asked start while the song
    /// waits for the sounds, 0 when this player does not play.
    /// </summary>
    public double HeardMilliseconds => state.HasStarted ? SoundDevice.Engine.HeardSongTime : state.WaitingPosition.TotalMilliseconds;

    /// <summary>
    /// Starts the MIDI bytes at <paramref name="start"/>. With both loop ends the engine plays the loop itself; with only its
    /// start, <see cref="GoBackToLoopStart"/> goes back.
    /// </summary>
    public void Play(byte[] midi, TimeSpan start, TimeSpan? loopStart = null, TimeSpan? loopEnd = null, int speedPercent = 100)
    {
        Stop();
        if (ReadTimeline(midi) is not { } timeline)
        {
            Report(UnreadableSentence);
            return;
        }

        Play(timeline, start, [], loopStart, loopEnd, speedPercent);
    }

    /// <summary>Starts a sound that is read already (the results' practice file, read on a pool thread), without silent tracks.</summary>
    public void Play(SoundTimeline timeline, TimeSpan start, TimeSpan? loopStart, TimeSpan? loopEnd, int speedPercent = 100) =>
        Play(timeline, start, [], loopStart, loopEnd, speedPercent);

    /// <summary>
    /// Starts a sound made in memory (the Editor's song, a typed note). <paramref name="silentChunks"/> are the MIDI
    /// tracks that stay silent; <see cref="SetSilentChunks"/> changes them while playing. <paramref name="onStarted"/> runs on the window's thread right after the engine's clock
    /// is set (when the sampled sound had to load first, after that): the Editor starts its backing audio there, so both begin together.
    /// </summary>
    public void Play(
        SoundTimeline timeline, TimeSpan start, IEnumerable<int> silentChunks, TimeSpan? loopStart = null, TimeSpan? loopEnd = null, int speedPercent = 100,
        TimeSpan? until = null, CountIn? countIn = null, SpeedTrainer? trainer = null, Action? onStarted = null, double endOfMusic = 0)
    {
        Stop();
        state.Wait(new WaitingStart(timeline, start, [.. silentChunks], speedPercent, trainer));
        this.loopStart = loopStart;
        this.loopEnd = loopEnd;
        playsUntil = until;
        loopsItself = loopStart is not null && loopEnd is not null;
        void Begin() => StartSound(countIn, onStarted, endOfMusic);

        if (SoundDevice.Prepare() is { } loading)
        {
            // The sampled sound loads on a pool thread (the window never waits for it); the song starts when it is ready, unless Stop or another Play came meanwhile.
            _ = StartWhenLoaded(loading, playRequest, Begin);
            return;
        }

        Begin();
    }

    /// <summary>Waits for the sound to load (this continues on the window's thread), then starts the song if it is still the one wanted.</summary>
    private async Task StartWhenLoaded(Task loading, int request, Action begin)
    {
        await loading;
        if (request == playRequest && state.HasSound)
        {
            begin();
        }
    }

    private void StartSound(CountIn? countIn, Action? onStarted, double endOfMusic)
    {
        if (!SoundDevice.IsAvailable)
        {
            Report(SoundDevice.NoOutputSentence);
            return;
        }

        var engine = SoundDevice.Claim(this, OnTakenAway);
        // What was changed while the sounds loaded is in here.
        var waiting = state.Waiting!;
        state.Start();
        engineName = SoundDevice.EngineName;
        engine.SetSpeed(waiting.SpeedPercent);
        engine.OutputDelayMilliseconds = lineDelay + SoundDevice.EngineDelayMilliseconds;
        isLogged = false;
        engine.SetSilentChunks(waiting.SilentChunks);
        engine.SetLoop(loopsItself ? loopStart!.Value.TotalMilliseconds : null, loopsItself ? loopEnd!.Value.TotalMilliseconds : null);
        engine.SetSpeedTrainer(loopsItself ? waiting.Trainer : null);
        engine.Play(waiting.Timeline, waiting.Start.TotalMilliseconds, playsUntil?.TotalMilliseconds, countIn, endOfMusic);
        // After Play, which forgets the controllers moved in the play before.
        foreach (var ((channel, controller, chunk), value) in waiting.Controllers)
        {
            engine.SetChannelController(channel, controller, value, chunk);
        }

        SoundDevice.Started();
        onStarted?.Invoke();
    }

    /// <summary>The speed the sound plays at now in percent (it changes with each pass of the speed trainer); 0 when this player does not play.</summary>
    public int SpeedPercent => state.HasStarted ? SoundDevice.Engine.SpeedPercent : 0;

    /// <summary>A recording goes on past the last bar until Stop; false lets the play end with the music again (<see cref="PlaybackEngine.SetRunsUntilStopped"/>).</summary>
    public void SetRunsUntilStopped(bool goesOn)
    {
        if (state.HasStarted)
        {
            SoundDevice.Engine.SetRunsUntilStopped(goesOn);
        }
    }

    /// <summary>A new speed (50 to 150 percent) while playing: the music goes on from where it is.</summary>
    public void SetSpeed(int percent)
    {
        state.SetSpeed(percent);
        if (state.HasStarted)
        {
            SoundDevice.Engine.SetSpeed(percent);
        }
    }

    /// <summary>The same song with or without the metronome's clicks: it goes on at the same time.</summary>
    public void ChangeTimeline(SoundTimeline timeline)
    {
        state.ChangeTimeline(timeline);
        if (state.HasStarted)
        {
            SoundDevice.Engine.ChangeTimeline(timeline);
        }
    }

    /// <summary>Tracks were muted or soloed while playing: their notes stop or come back at once.</summary>
    public void SetSilentChunks(IEnumerable<int> chunks)
    {
        state.SetSilentChunks(chunks);
        if (state.HasStarted)
        {
            SoundDevice.Engine.SetSilentChunks(chunks);
        }
    }

    /// <summary>A track's volume or pan moved while playing: the channel's controller changes at once.</summary>
    public void SetChannelController(int channel, int controller, int value, int chunk)
    {
        state.SetChannelController(channel, controller, value, chunk);
        if (state.HasStarted)
        {
            SoundDevice.Engine.SetChannelController(channel, controller, value, chunk);
        }
    }

    /// <summary>Goes on from another place: the sounding notes end and the settings of the new place are sent first.</summary>
    public void Seek(TimeSpan position)
    {
        state.Seek(position);
        if (state.HasStarted)
        {
            SoundDevice.Engine.Seek(position.TotalMilliseconds);
        }
    }

    /// <summary>The loop is left without a break (<see cref="PlaybackEngine.EndLoop"/>); a song that still waits for the sounds starts without it.</summary>
    public void EndLoop(TimeSpan? until)
    {
        loopStart = null;
        loopEnd = null;
        loopsItself = false;
        playsUntil = until;
        if (state.HasStarted)
        {
            SoundDevice.Engine.EndLoop(until?.TotalMilliseconds);
        }
    }

    /// <summary>The loop went round (for a loop whose end the engine does not know): back to its start.</summary>
    public void GoBackToLoopStart()
    {
        if (!loopsItself && loopStart is { } start)
        {
            Seek(start);
        }
    }

    /// <summary>Stops the sound, lets go of the file and deletes it when it was a temporary one.</summary>
    public void Stop()
    {
        playRequest++;
        if (state.HasStarted)
        {
            WriteSoundLog();
            SoundDevice.Release(this);
        }

        state.Clear();
    }

    public void Dispose()
    {
        Stop();
        SoundDevice.Engine.Finished -= OnEngineFinished;
        SoundDevice.Engine.OutputLost -= OnOutputLost;
    }

    /// <summary>The sound of MIDI bytes, or null when they cannot be read (any thread).</summary>
    public static SoundTimeline? ReadTimeline(byte[] midi)
    {
        try
        {
            return SoundTimeline.From(midi);
        }
        catch (Exception)
        {
            // Broken MIDI (any reader failure) means this sound cannot be played; the player says so, never a crash.
            return null;
        }
    }

    /// <summary>Another player took the sound: this one stops.</summary>
    private void OnTakenAway()
    {
        state.Clear();
        if (TakenAway is { } takenAway)
        {
            takenAway();
            return;
        }

        Report("");
    }

    /// <summary>Raised on the sound thread: handled on the window's thread, only by the player whose song it was.</summary>
    private void OnEngineFinished() => dispatcher.BeginInvoke(() =>
    {
        if (state.HasStarted && !SoundDevice.Engine.IsPlaying)
        {
            WriteSoundLog();
            Finished?.Invoke(SoundDevice.Engine.StoppedAfterSleep ? PlaybackEngine.AsleepSentence : "");
        }
    });

    /// <summary>Raised on the sound thread: the output closed and stayed closed while this player's song played; the window gets the sentence and the song ends.</summary>
    private void OnOutputLost() => dispatcher.BeginInvoke(() =>
    {
        if (state.HasStarted && !SoundDevice.Engine.IsPlaying)
        {
            WriteSoundLog();
            Finished?.Invoke(SoundDevice.NoOutputSentence);
        }
    });

    /// <summary>One line in the sound log per play of a song (see <see cref="LogsPlays"/>), written once when it ends.</summary>
    private void WriteSoundLog()
    {
        if (isLogged || !LogsPlays)
        {
            return;
        }

        isLogged = true;
        // On a pool thread: the file is read, written and may be trimmed, which must not hold the window's thread.
        PlayReport report = SoundDevice.Engine.Report;
        double delay = lineDelay;
        string name = engineName;
        _ = Task.Run(() => SoundLog.Write(CrashLog.Folder, report, delay, name));
    }

    private void Report(string problem) => dispatcher.BeginInvoke(() => Finished?.Invoke(problem));
}
