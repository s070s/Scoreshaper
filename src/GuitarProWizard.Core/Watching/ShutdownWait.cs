namespace GuitarProWizard.Core.Watching;

/// <summary>The wait for a stopped run when Windows restarts or signs out, so that its report and riff list are still written.</summary>
public static class ShutdownWait
{
    /// <summary>Windows gives a program about 5 seconds to end.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(4);

    /// <summary>True when there is no run or it ended within the limit; a run that failed counts as ended.</summary>
    public static bool ForRun(Task? run, TimeSpan limit) => run is null || Task.WaitAny([run], limit) == 0;
}
