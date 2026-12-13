namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Keeps an edit from changing the song while a pool thread reads it (the sound of the song is written there, so the window is not held for it).
/// The reader holds the gate while it reads; an edit waits for the reader, which is at most the time of one reading. A reading that is stuck
/// does not hold the window for ever: the edit goes on after <see cref="LongestEditWaitMilliseconds"/>, and the reading it spoiled is thrown away.
/// A reading too long for any edit to wait for (a backup copy) uses <see cref="ReadWithoutHolding{T}"/>: edits go on, and a spoiled reading is thrown away.
/// </summary>
public sealed class SongReadGate
{
    /// <summary>The most an edit waits for a reading (the writer's own time limit is a minute; no edit waits that long).</summary>
    public const int LongestEditWaitMilliseconds = 3000;

    private readonly object sync = new();
    private int touches;

    // Edits made through the gate so far, and the ones going on now: a reading that does not hold the gate compares them before and after.
    private int edits;
    private int editsGoingOn;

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

    /// <summary>
    /// The song's change counts at one moment. Taken on the thread that changes the song (the window's), before a reading without holding starts
    /// elsewhere: the window changes the song for a moment (drawing, a save) only inside one call, so a mark taken there never falls inside such a change.
    /// </summary>
    public readonly record struct ChangeMark(int Edits, int Touches, bool IsEditGoingOn);

    /// <summary>The change counts now; see <see cref="ChangeMark"/>.</summary>
    public ChangeMark MarkNow() => new(Volatile.Read(ref edits), Touches, Volatile.Read(ref editsGoingOn) > 0);

    /// <summary>The same, with the change counts taken now, on this thread (the one that changes the song).</summary>
    public T? ReadWithoutHolding<T>(Func<T> reading) where T : class => ReadWithoutHolding(MarkNow(), reading);

    /// <summary>
    /// Runs a long reading without holding edits back: a backup copy of a very long song takes seconds, and no edit may wait that long for it.
    /// Null when the song changed after <paramref name="start"/> (an edit, a timed-out edit or a <see cref="MarkTouched"/>), also when the reading
    /// failed because of that change: what it read may be half old, half new, so it is thrown away and made again later.
    /// </summary>
    public T? ReadWithoutHolding<T>(ChangeMark start, Func<T> reading) where T : class
    {
        if (start.IsEditGoingOn)
        {
            return null;
        }

        bool IsUnchanged() => MarkNow() == start;
        if (!IsUnchanged())
        {
            return null;
        }

        try
        {
            var result = reading();
            return IsUnchanged() ? result : null;
        }
        catch (Exception) when (!IsUnchanged())
        {
            // The song changed under the reading; a failure of a song that did not change is the reading's own and goes to the caller.
            return null;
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

        Interlocked.Increment(ref editsGoingOn);
        Interlocked.Increment(ref edits);
        try
        {
            return change();
        }
        finally
        {
            Interlocked.Increment(ref edits);
            Interlocked.Decrement(ref editsGoingOn);
            if (isHeld)
            {
                Monitor.Exit(sync);
            }
        }
    }
}
