namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A save that waits for the end of a burst: many changes in a row (zoom steps, a dragged slider, the wheel) write once, a moment after the last one.
/// The write takes the state as it is at that time, so it never brings back a value that was changed or reset meanwhile.
/// </summary>
/// <param name="write">Writes the current state.</param>
/// <param name="restartTimer">Starts the wait anew; when it is over, the owner of the timer calls <see cref="WriteWaiting"/>.</param>
/// <param name="stopTimer">Stops the wait.</param>
public sealed class DelayedSave(Action write, Action restartTimer, Action stopTimer)
{
    public const int WaitMilliseconds = 500;

    private bool isWaiting;

    /// <summary>A change wants to be saved.</summary>
    public void Ask()
    {
        isWaiting = true;
        restartTimer();
    }

    /// <summary>Writes now what is still waiting; nothing when nothing is.</summary>
    public void WriteWaiting()
    {
        stopTimer();
        if (!isWaiting)
        {
            return;
        }

        isWaiting = false;
        write();
    }
}
