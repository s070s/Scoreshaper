namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Scrolls the roll just far enough to show a place again (FR-E08, BR-GE19): nothing moves when the place is already in view.</summary>
public static class RollFollow
{
    private const int MarginTicks = 960;
    private const int MarginRows = 1;

    /// <summary>Shows the area: sideways first, then up or down.</summary>
    public static void Reveal(RollViewport view, RollArea area)
    {
        RevealTicks(view, area.FromTick, area.ToTick);
        RevealPitches(view, area.LowPitch, area.HighPitch);
    }

    /// <summary>Scrolls sideways so [fromTick, toTick] shows with a beat of room; a stretch wider than the grid keeps its start in view.</summary>
    public static void RevealTicks(RollViewport view, long fromTick, long toTick)
    {
        var (visibleFrom, visibleTo) = view.VisibleTicks;
        long visibleWidth = visibleTo - visibleFrom;
        if (fromTick - MarginTicks < visibleFrom)
        {
            view.ScrollTick = fromTick - MarginTicks;
        }
        else if (toTick + MarginTicks > visibleTo)
        {
            view.ScrollTick = Math.Min(toTick + MarginTicks - visibleWidth, fromTick - MarginTicks);
        }
    }

    /// <summary>Scrolls up or down so the pitch rows [lowPitch, highPitch] show with a row of room; a range taller than the grid keeps its top in view (on a drum staff the arguments are drum sounds).</summary>
    public static void RevealPitches(RollViewport view, int lowPitch, int highPitch)
    {
        // On a drum staff the rows are slots, and the sounds are those of the lowest and the highest row.
        (lowPitch, highPitch) = (Math.Min(view.ValueOf(lowPitch), view.ValueOf(highPitch)), Math.Max(view.ValueOf(lowPitch), view.ValueOf(highPitch)));
        var (visibleLow, visibleHigh) = view.VisiblePitches;
        double rows = view.GridHeight / view.RowHeight;
        if (highPitch + MarginRows > visibleHigh)
        {
            view.TopPitch = highPitch + MarginRows;
        }
        else if (lowPitch - MarginRows < visibleLow)
        {
            view.TopPitch = Math.Min(lowPitch - 1 - MarginRows + rows, highPitch + MarginRows);
        }
    }
}
