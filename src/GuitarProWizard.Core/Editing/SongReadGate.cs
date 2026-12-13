namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Keeps an edit from changing the song while a pool thread reads it (the sound of the song is written there, so the window is not held for it).
/// The reader holds the gate while it reads; an edit waits for the reader, which is at most the time of one reading. A reading that is stuck
/// does not hold the window for ever: the edit goes on after <see cref="LongestEditWaitMilliseconds"/>, and the reading it spoiled is thrown away.
/// </summary>
public sealed class SongReadGate
{
    /// <summary>The most an edit waits for a reading (the writer's own time limit is a minute; no edit waits that long).</summary>
    public const int LongestEditWaitMilliseconds = 3000;

    private readonly object sync = new();

    /// <summary>Runs the reading with the song held still.</summary>
    public T Read<T>(Func<T> reading)
    {
        lock (sync)
        {
            return reading();
        }
    }

    /// <summary>The same for a change that gives nothing back.</summary>
    public void Edit(Action change) => Edit(() =>
    {
        change();
        return true;
    });

    /// <summary>Runs the change when no reading is going on, or when the one that is has gone on for too long.</summary>
    public T Edit<T>(Func<T> change)
    {
        bool isHeld = Monitor.TryEnter(sync, LongestEditWaitMilliseconds);
        try
        {
            return change();
        }
        finally
        {
            if (isHeld)
            {
                Monitor.Exit(sync);
            }
        }
    }
}
