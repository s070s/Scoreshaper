namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>One choice of the grid list: its plain-words name ("1/8 triplet"), its length in ticks (a quarter note is 960) and its kind.</summary>
public sealed record RollGridStep(string Name, int Ticks, bool IsTriplet, bool IsDotted);

/// <summary>
/// The grid of the piano roll in one place (FR-H02 to FR-H04, FR-H15): the list of grid steps, the step that follows the zoom, and snapping a tick,
/// or a distance, to the grid. Steps are counted from the start of the bar the tick is in, so a song's own time signatures (3/4, 6/8, 7/8)
/// need no setting of their own (BR-GL5), and a step that does not divide the bar leaves a short last step that never passes the bar line.
/// </summary>
public static class RollGrid
{
    private const double MinimumLineSpacingPixels = 12;
    private const int WholeTicks = 3840;

    /// <summary>The grid list in the order the roll shows it: straight steps, then triplet steps, then dotted steps.</summary>
    public static IReadOnlyList<RollGridStep> Steps { get; } =
    [
        new("1/1", WholeTicks, false, false),
        new("1/2", WholeTicks / 2, false, false),
        new("1/4", WholeTicks / 4, false, false),
        new("1/8", WholeTicks / 8, false, false),
        new("1/16", WholeTicks / 16, false, false),
        new("1/32", WholeTicks / 32, false, false),
        new("1/64", WholeTicks / 64, false, false),
        new("1/2 triplet", WholeTicks / 3, true, false),
        new("1/4 triplet", WholeTicks / 6, true, false),
        new("1/8 triplet", WholeTicks / 12, true, false),
        new("1/16 triplet", WholeTicks / 24, true, false),
        new("1/4 dotted", WholeTicks / 4 * 3 / 2, false, true),
        new("1/8 dotted", WholeTicks / 8 * 3 / 2, false, true),
        new("1/16 dotted", WholeTicks / 16 * 3 / 2, false, true),
    ];

    /// <summary>The grid step "follow zoom" picks: the finest straight step whose lines are at least 12 pixels apart (the whole note when none is).</summary>
    public static int AutoStepTicks(double pixelsPerTick)
    {
        var straightSteps = Steps.Where(step => !step.IsTriplet && !step.IsDotted).OrderBy(step => step.Ticks);
        foreach (var step in straightSteps)
        {
            if (step.Ticks * pixelsPerTick >= MinimumLineSpacingPixels)
            {
                return step.Ticks;
            }
        }

        return WholeTicks;
    }

    /// <summary>
    /// The nearest step line (counted from the start of the tick's bar), never past the end of that bar and never before tick 0. A tick after the last bar
    /// is counted from the last bar's start and may stay past the song end when <paramref name="allowsPastEnd"/> is set (a new note that adds bars).
    /// </summary>
    public static long Snap(RollTimeMap time, long tick, int stepTicks, bool allowsPastEnd = false)
    {
        if (stepTicks <= 0 || time.BarCount == 0)
        {
            return Math.Max(0, tick);
        }

        int bar = time.BarAt(tick);
        long barStart = time.BarStart(bar);
        double steps = (tick - barStart) / (double)stepTicks;
        long snapped = barStart + ((long)Math.Round(steps, MidpointRounding.AwayFromZero) * stepTicks);
        bool isPastSongEnd = allowsPastEnd && tick >= time.SongEnd;
        return Math.Max(0, isPastSongEnd ? snapped : Math.Min(snapped, time.BarEnd(bar)));
    }

    /// <summary>The step line at or before the tick (counted from the start of the tick's bar), never before tick 0.</summary>
    public static long SnapDown(RollTimeMap time, long tick, int stepTicks)
    {
        if (stepTicks <= 0 || time.BarCount == 0)
        {
            return Math.Max(0, tick);
        }

        long barStart = time.BarStart(time.BarAt(tick));
        double steps = (tick - barStart) / (double)stepTicks;
        return Math.Max(0, barStart + ((long)Math.Floor(steps) * stepTicks));
    }

    /// <summary>A distance moved, rounded to a whole number of steps (a move keeps a note's place inside the grid).</summary>
    public static long SnapDelta(long delta, int stepTicks)
    {
        if (stepTicks <= 0)
        {
            return delta;
        }

        return (long)Math.Round(delta / (double)stepTicks, MidpointRounding.AwayFromZero) * stepTicks;
    }
}
