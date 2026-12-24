namespace GuitarProWizard.Core.Playback;

/// <summary>What Record does now: wait for the sounds, join the song that plays, or start it.</summary>
public enum RecordStart
{
    Wait,
    Join,
    Play,
}

/// <summary>
/// Where a song player stands: nothing to play, waiting for the sounds to load (with the start that was asked for), or playing. While it waits, its position is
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
    private TimeSpan askedStart;

    public bool HasSound => stage != Stage.Nothing;

    public bool HasStarted => stage == Stage.Playing;

    /// <summary>The asked start while the song waits; else zero (a playing song's position is the engine's).</summary>
    public TimeSpan WaitingPosition => stage == Stage.Waiting ? askedStart : TimeSpan.Zero;

    public void Wait(TimeSpan start)
    {
        stage = Stage.Waiting;
        askedStart = start;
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
