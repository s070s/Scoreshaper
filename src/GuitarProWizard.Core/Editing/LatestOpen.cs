namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Tells which of several song openings is the newest. A song is read on a background thread; when the musician starts a second opening
/// before the first one is done, the first one's result is stale and must be thrown away, never shown on top of the newer one.
/// A result that arrives while a question of the Editor is open waits for the answer, so a save always writes the song it asked about.
/// </summary>
/// <param name="queue">Runs a step later, after the code that asked the question has gone on (the window queues it); at once when null.</param>
public sealed class LatestOpen(Action<Action>? queue = null)
{
    private readonly Action<Action> later = queue ?? (step => step());
    private int newest;
    private int openQuestions;
    private Action? waiting;

    /// <summary>Starts an opening; every earlier opening is stale from now on. Returns the number to ask <see cref="IsLatest"/> with.</summary>
    public int Begin() => Interlocked.Increment(ref newest);

    /// <summary>True while no newer opening was started since <paramref name="ticket"/> was given out.</summary>
    public bool IsLatest(int ticket) => Volatile.Read(ref newest) == ticket;

    /// <summary>Makes every opening that is still running stale (the Editor is closing or a new song was made).</summary>
    public void DropAll() => Begin();

    /// <summary>Runs a question (or a save with its questions); no song is shown until the outermost one is answered.</summary>
    public T WhileAsking<T>(Func<T> asking)
    {
        openQuestions++;
        try
        {
            return asking();
        }
        finally
        {
            openQuestions--;
            ShowWaiting();
        }
    }

    /// <summary>
    /// Shows the song of this opening now, or after the open question; never when a newer opening was started or this one was dropped
    /// meanwhile.
    /// </summary>
    public void ShowOrWait(int ticket, Action show)
    {
        if (!IsLatest(ticket))
        {
            return;
        }

        if (openQuestions > 0)
        {
            waiting = () => ShowOrWait(ticket, show);
            return;
        }

        show();
    }

    private void ShowWaiting()
    {
        if (openQuestions > 0 || waiting is not { } show)
        {
            return;
        }

        waiting = null;
        later(show);
    }
}
