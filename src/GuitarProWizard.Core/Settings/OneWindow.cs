namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Lets only one program hold a name at a time, so settings and backup copies never have two owners. A second start asks the
/// first one to show its window; when the first one is just closing, the second waits a moment and takes over.
/// </summary>
public sealed class OneWindow : IDisposable
{
    private const string ShowEnding = "-show";

    private readonly Mutex turn;
    private readonly EventWaitHandle showAsked;
    private RegisteredWaitHandle? listening;

    private OneWindow(Mutex turn, EventWaitHandle showAsked)
    {
        this.turn = turn;
        this.showAsked = showAsked;
    }

    /// <summary>Null when another program keeps the name: this start has to end. Dispose on the thread that took it.</summary>
    public static OneWindow? TryTake(string name, TimeSpan wait)
    {
        try
        {
            var turn = new Mutex(false, name);
            var showAsked = new EventWaitHandle(false, EventResetMode.AutoReset, name + ShowEnding);
            if (Owns(turn, TimeSpan.Zero))
            {
                return new OneWindow(turn, showAsked);
            }

            showAsked.Set();
            if (Owns(turn, wait))
            {
                // The first one closed meanwhile, so nobody is left to answer the request.
                showAsked.Reset();
                return new OneWindow(turn, showAsked);
            }

            turn.Dispose();
            showAsked.Dispose();
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            // The name belongs to a copy started "as administrator", which is running.
            return null;
        }
    }

    private static bool Owns(Mutex turn, TimeSpan wait)
    {
        try
        {
            return turn.WaitOne(wait);
        }
        catch (AbandonedMutexException)
        {
            // The first one was ended without closing; its turn is free now.
            return true;
        }
    }

    /// <summary>Runs the action (on a pool thread) each time a second start asks for this window.</summary>
    public void WhenAskedToShow(Action show) =>
        listening = ThreadPool.RegisterWaitForSingleObject(showAsked, (_, _) => show(), null, Timeout.Infinite, false);

    public void Dispose()
    {
        listening?.Unregister(null);
        showAsked.Dispose();
        turn.ReleaseMutex();
        turn.Dispose();
    }
}
