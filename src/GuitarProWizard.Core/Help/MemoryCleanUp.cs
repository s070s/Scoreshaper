namespace GuitarProWizard.Core.Help;

/// <summary>
/// When the full memory clean-up after runs is worth it. It stops every thread for a moment, also the one that fills the speakers, so it
/// is asked for only after many songs and waits while a sound plays.
/// </summary>
public sealed class MemoryCleanUp
{
    public const int LeastSongsForCleanUp = 200;

    private int watchedSongs;

    /// <summary>True while a clean-up is asked for and not done.</summary>
    public bool IsWaiting { get; private set; }

    /// <summary>A run of the watch folder only adds to the session's songs; the user's own run asks at its end.</summary>
    public void AfterRun(int songsMade, bool isWatchBatch)
    {
        if (isWatchBatch)
        {
            watchedSongs += songsMade;
            return;
        }

        IsWaiting |= songsMade >= LeastSongsForCleanUp;
    }

    public void AfterWatching()
    {
        IsWaiting |= watchedSongs >= LeastSongsForCleanUp;
        watchedSongs = 0;
    }

    /// <summary>True once, when a clean-up waits and no sound plays.</summary>
    public bool TakeDue(bool isSoundPlaying)
    {
        if (!IsWaiting || isSoundPlaying)
        {
            return false;
        }

        IsWaiting = false;
        return true;
    }
}
