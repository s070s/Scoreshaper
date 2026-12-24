namespace GuitarProWizard.Core.Music;

/// <summary>Whether a first bar is so short that it only leads into the second one: it then needs the count-in of a full bar of the second.</summary>
public static class ShortFirstBar
{
    // A bar of three quarters or more (3/4 before 4/4) is long enough to count in with its own beats.
    private const int ShortestLongBarQuarters = 3;

    /// <summary>True when the first bar is at most half as long as the second and shorter than three quarter notes (all lengths in ticks).</summary>
    public static bool IsShort(long firstBarTicks, long secondBarTicks, long ticksPerQuarter) =>
        firstBarTicks * 2 <= secondBarTicks && firstBarTicks < ticksPerQuarter * ShortestLongBarQuarters;
}
