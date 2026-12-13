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
    private int touches;

    /// <summary>
    /// How many times the song was changed without the gate (an edit whose wait timed out, or a temporary change marked with <see cref="MarkTouched"/>).
    /// A reading that was going on meanwhile may have seen a song that changed under it, so whoever started it compares this number before and
    /// after and throws the reading away when it grew.
    /// </summary>
    public int Touches => Volatile.Read(ref touches);

    /// <summary>
    /// Says the song is about to change for a moment and be put back (drawing, a save), without waiting for a reader: the window must not freeze for it.
    /// A reading going on now is thrown away and made again.
    /// </summary>
    public void MarkTouched() => Interlocked.Increment(ref touches);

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
        if (!isHeld)
        {
            MarkTouched();
        }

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
