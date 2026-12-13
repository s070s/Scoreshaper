using System.Runtime;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Changes the garbage collector's latency mode without ever throwing. The runtime refuses a change while a "no GC region" is active
/// (a big song is loading), and refuses to be put back into that mode; on the sound thread either would end the program.
/// </summary>
public static class GcLatency
{
    /// <summary>Sets the mode; false when the runtime refused (the mode is then as it was).</summary>
    public static bool TrySet(GCLatencyMode mode)
    {
        try
        {
            GCSettings.LatencyMode = mode;
            return true;
        }
        catch (InvalidOperationException)
        {
            // A no GC region is active.
            return false;
        }
        catch (ArgumentOutOfRangeException)
        {
            // The mode cannot be set by a program (NoGCRegion is entered only by starting a region).
            return false;
        }
    }

    /// <summary>The mode to put back after a change: the one that was there, except NoGCRegion, which cannot be set and means nothing once the region has ended.</summary>
    public static GCLatencyMode RestoreTargetFor(GCLatencyMode modeBefore) =>
        modeBefore == GCLatencyMode.NoGCRegion ? GCLatencyMode.Interactive : modeBefore;
}
