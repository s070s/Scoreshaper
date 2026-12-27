using System.Diagnostics;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// The one clock of a run. It can be held while a question waits for its answer, so that time counts neither as run time nor as
/// slow speed. Like the questions, the parts of a run find it without an extra parameter.
/// </summary>
public sealed class RunClock(Func<TimeSpan> time)
{
    private static readonly AsyncLocal<RunClock?> CurrentClock = new();

    private readonly object gate = new();
    private int holds;
    private TimeSpan heldSince;
    private TimeSpan heldInTotal;

    /// <summary>The clock of the run on this thread (the run's worker threads inherit it); null when there is none.</summary>
    public static RunClock? Current => CurrentClock.Value;

    /// <summary>The time of the run without the time it was held.</summary>
    public TimeSpan Elapsed
    {
        get
        {
            lock (gate)
            {
                return (holds > 0 ? heldSince : time()) - heldInTotal;
            }
        }
    }

    /// <summary>Makes this the clock of what is started from here until the scope is disposed.</summary>
    public IDisposable Use()
    {
        CurrentClock.Value = this;
        return new Scope(() => CurrentClock.Value = null);
    }

    /// <summary>Stops the clock until the scope is disposed; two holds at the same time count once.</summary>
    public IDisposable Hold()
    {
        lock (gate)
        {
            if (holds == 0)
            {
                heldSince = time();
            }

            holds++;
        }

        return new Scope(Release);
    }

    /// <summary>A timer for one song or part: it reads the run's clock, or a stopwatch outside a run.</summary>
    public static Func<TimeSpan> StartTimer()
    {
        if (Current is not { } run)
        {
            var watch = Stopwatch.StartNew();
            return () => watch.Elapsed;
        }

        TimeSpan began = run.Elapsed;
        return () => run.Elapsed - began;
    }

    private void Release()
    {
        lock (gate)
        {
            holds--;
            if (holds == 0)
            {
                heldInTotal += time() - heldSince;
            }
        }
    }

    private sealed class Scope(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}
