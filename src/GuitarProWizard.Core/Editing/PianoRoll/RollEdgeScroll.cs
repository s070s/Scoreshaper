namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Where a drag of the roll scrolls: at an edge of the grid, faster the further out (BR-GE25).</summary>
public static class RollEdgeScroll
{
    private const double ZoneSize = 16;
    private const double SmallestStep = 2;
    private const double LargestStep = 24;
    private const double Growth = 4;

    /// <summary>
    /// How far one step of the timer scrolls for a drag with the pointer at this place; zero in both ways inside the grid.
    /// <paramref name="scrollsUpDown"/> is false for a drag that only goes along the time: the ruler, its arrows and flags, the repeat button and the lane.
    /// </summary>
    public static (double Dx, double Dy) Step(RollViewport view, double x, double y, bool scrollsUpDown)
    {
        double sideways = Push(x, RollViewport.KeyColumnWidth + ZoneSize, view.Width - ZoneSize);
        double upDown = scrollsUpDown ? Push(y, RollViewport.RulerHeight + ZoneSize, view.LaneTop - ZoneSize) : 0;
        return (sideways, upDown);
    }

    // Negative before low, positive after high.
    private static double Push(double value, double low, double high)
    {
        if (value < low)
        {
            return -Math.Min(LargestStep, SmallestStep + ((low - value) / Growth));
        }

        if (value > high)
        {
            return Math.Min(LargestStep, SmallestStep + ((value - high) / Growth));
        }

        return 0;
    }
}
