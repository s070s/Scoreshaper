namespace GuitarProWizard.Core.Playback;

/// <summary>What Record does now: wait for the sounds, join the song that plays, or start it.</summary>
public enum RecordStart
{
    Wait,
    Join,
    Play,
}

/// <summary>
/// The song a player will start when its sounds are loaded, as it is asked for now: what is changed while it waits is changed here. The controllers are
/// the volumes and pans moved meanwhile, the last value of each (the drum tracks share a channel, so the track counts too).
/// </summary>
public sealed record WaitingStart(SoundTimeline Timeline, TimeSpan Start, IReadOnlyList<int> SilentChunks, int SpeedPercent, SpeedTrainer? Trainer)
{
    public Dictionary<(int Channel, int Controller, int Chunk), int> Controllers { get; } = [];
}

/// <summary>
/// Where a song player stands: nothing to play, waiting for the sounds to load (with the song that was asked for), or playing. While it waits, its position is
/// that start and not 0, so the cursor and the play line stay where playing was asked for.
/// </summary>
public sealed class SongPlayState
{
    private enum Stage
    {
        Nothing,
        Waiting,
        Playing,
    }

    private Stage stage;
    private WaitingStart? asked;

    public bool HasSound => stage != Stage.Nothing;

    public bool HasStarted => stage == Stage.Playing;

    /// <summary>The song that waits for the sounds; null when none waits.</summary>
    public WaitingStart? Waiting => stage == Stage.Waiting ? asked : null;

    /// <summary>The asked start while the song waits; else zero (a playing song's position is the engine's).</summary>
    public TimeSpan WaitingPosition => Waiting?.Start ?? TimeSpan.Zero;

    public void Wait(WaitingStart song)
    {
        stage = Stage.Waiting;
        asked = song;
    }

    // The changes below count only while the song waits: a playing song is changed in the engine.

    /// <summary>A speed chosen by hand ends the speed trainer, as in <see cref="PlaybackEngine.SetSpeed"/>.</summary>
    public void SetSpeed(int percent) => Change(song => song with { SpeedPercent = percent, Trainer = null });

    public void SetSilentChunks(IEnumerable<int> chunks) => Change(song => song with { SilentChunks = [.. chunks] });

    public void ChangeTimeline(SoundTimeline timeline) => Change(song => song with { Timeline = timeline });

    public void Seek(TimeSpan position) => Change(song => song with { Start = position });

    public void SetChannelController(int channel, int controller, int value, int chunk)
    {
        if (Waiting is { } song)
        {
            song.Controllers[(channel, controller, chunk)] = value;
        }
    }

    private void Change(Func<WaitingStart, WaitingStart> change)
    {
        if (Waiting is { } song)
        {
            // The copy shares the controllers, so none is lost.
            asked = change(song);
        }
    }

    public void Start() => stage = Stage.Playing;

    public void Clear() => stage = Stage.Nothing;

    /// <summary>A take is timed by the sound that is heard, so it joins only a play that has started; one that waits, or sounds still loading, are waited for.</summary>
    public static RecordStart ForRecording(bool soundsAreLoading, bool isPlaying, bool hasStarted)
    {
        if (isPlaying && hasStarted)
        {
            return RecordStart.Join;
        }

        return soundsAreLoading || isPlaying ? RecordStart.Wait : RecordStart.Play;
    }
}
