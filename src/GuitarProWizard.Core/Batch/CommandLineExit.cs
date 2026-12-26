namespace GuitarProWizard.Core.Batch;

/// <summary>The exit codes of the command line tool.</summary>
public static class CommandLineExit
{
    public const int Success = 0;
    public const int SomeFilesFailed = 1;
    public const int BadArguments = 2;
    public const int Stopped = 3;
    public const int UnexpectedProblem = 4;

    /// <summary>The exit code for a run that ended.</summary>
    public static int CodeOf(BatchResult result)
    {
        // A run that stopped itself (full disk, drive gone) has songs that failed; the user did not stop it.
        if (result.StoppedBecause.Length > 0)
        {
            return SomeFilesFailed;
        }

        if (result.WasCancelled)
        {
            return Stopped;
        }

        return result.Failed > 0 ? SomeFilesFailed : Success;
    }
}
