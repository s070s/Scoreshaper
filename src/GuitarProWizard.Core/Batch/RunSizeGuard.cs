namespace GuitarProWizard.Core.Batch;

/// <summary>
/// Watches the files a Process run writes. Before the part that would take the run above the limit, the run pauses and
/// asks once; "No" stops the run like Cancel (files already written stay). The window starts the guard around the run
/// and the part writer asks it, so the batch code needs no extra parameter.
/// </summary>
public sealed class RunSizeGuard
{
    private static readonly AsyncLocal<RunSizeGuard?> CurrentGuard = new();

    private readonly object gate = new();
    private readonly int limit;
    private readonly Func<int, bool> askToContinue;
    private readonly Action stopRun;
    private bool hasAsked;

    /// <param name="askToContinue">Gets the files written so far; true = go on.</param>
    /// <param name="stopRun">Stops the run (the window's Cancel).</param>
    public RunSizeGuard(int limit, Func<int, bool> askToContinue, Action stopRun)
    {
        this.limit = limit;
        this.askToContinue = askToContinue;
        this.stopRun = stopRun;
    }

    /// <summary>The guard of the run on this thread (the run's worker threads inherit it); null when there is none.</summary>
    public static RunSizeGuard? Current => CurrentGuard.Value;

    public int FilesWritten { get; private set; }

    /// <summary>True when the musician answered "No" and the run was stopped.</summary>
    public bool WasStopped { get; private set; }

    /// <summary>Makes this the guard of the runs started from here until the scope is disposed.</summary>
    public IDisposable Use()
    {
        CurrentGuard.Value = this;
        return new Scope();
    }

    /// <summary>Called before a part's files are written; false = do not write them (the run was stopped).</summary>
    public bool MayWrite(int newFiles)
    {
        lock (gate)
        {
            if (WasStopped)
            {
                return false;
            }

            if (!hasAsked && FilesWritten + newFiles > limit)
            {
                hasAsked = true;
                bool goOn;
                // The time somebody needs to answer is no working time of the run.
                using (RunClock.Current?.Hold())
                {
                    goOn = askToContinue(FilesWritten);
                }

                if (!goOn)
                {
                    WasStopped = true;
                    stopRun();
                    return false;
                }
            }

            FilesWritten += newFiles;
            return true;
        }
    }

    private sealed class Scope : IDisposable
    {
        public void Dispose() => CurrentGuard.Value = null;
    }
}
