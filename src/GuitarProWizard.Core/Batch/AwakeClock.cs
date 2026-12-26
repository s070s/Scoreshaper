using System.Runtime.InteropServices;

namespace GuitarProWizard.Core.Batch;

/// <summary>The time since this clock was made, without the time the PC slept.</summary>
public sealed class AwakeClock
{
    private readonly ulong madeAt = Now();

    public TimeSpan Elapsed => TimeSpan.FromTicks((long)(Now() - madeAt));

    /// <summary>Windows' count of 100-nanosecond steps (the size of a TimeSpan tick) that stands still during sleep.</summary>
    private static ulong Now()
    {
        _ = QueryUnbiasedInterruptTime(out ulong time);
        return time;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryUnbiasedInterruptTime(out ulong unbiasedTime);
}
