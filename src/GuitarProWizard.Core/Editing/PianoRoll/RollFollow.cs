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

    /// <summary>
    /// The Editor moved its cursor by itself (Undo, Redo, the bar buttons, F8, a line of the Song check): the view goes to it only when it is outside,
    /// and to the rows of the changed notes when there are any. True when the view moved.
    /// </summary>
    public static bool RevealCursor(RollViewport view, long cursorTick, IReadOnlyList<int> changedPitches)
    {
        var before = (view.ScrollTick, view.TopPitch);
        var (visibleFrom, visibleTo) = view.VisibleTicks;
        if (cursorTick < visibleFrom || cursorTick >= visibleTo)
        {
            RevealTicks(view, cursorTick, cursorTick);
        }

        if (changedPitches.Count > 0)
        {
            RevealPitches(view, changedPitches.Min(), changedPitches.Max());
        }

        return before != (view.ScrollTick, view.TopPitch);
    }

    /// <summary>Scrolls sideways so [fromTick, toTick] shows with a beat (at most a quarter of the grid) of room; a stretch wider than the grid keeps its start in view.</summary>
    public static void RevealTicks(RollViewport view, long fromTick, long toTick)
    {
        var (visibleFrom, visibleTo) = view.VisibleTicks;
        long visibleWidth = visibleTo - visibleFrom;
        long lead = Math.Min(MarginTicks, visibleWidth / 4);
        if (fromTick - lead < visibleFrom)
        {
            view.ScrollTick = fromTick - lead;
        }
        else if (toTick + lead > visibleTo)
        {
            view.ScrollTick = Math.Min(toTick + lead - visibleWidth, fromTick - lead);
        }
    }

    /// <summary>
    /// Follow playback by pages (FR-A23, BR-GA33): nothing moves while the play line is in the view; when it passes the right edge, or is before the
    /// left edge (a loop went round), the view jumps so the line is a beat (at most a quarter of the grid) from the left edge. True when the view moved.
    /// </summary>
    public static bool FollowPlayLine(RollViewport view, long tick)
    {
        var (visibleFrom, visibleTo) = view.VisibleTicks;
        long visibleWidth = visibleTo - visibleFrom;
        long lead = Math.Min(MarginTicks, visibleWidth / 4);
        bool isInView = tick >= visibleFrom && tick < visibleTo - lead;
        if (isInView)
        {
            return false;
        }

        long before = view.ScrollTick;
        view.ScrollTick = tick - lead;
        return view.ScrollTick != before;
    }

    /// <summary>Scrolls up or down so the pitch rows [lowPitch, highPitch] show with a row of room; a range taller than the grid keeps its top in view (on a drum staff the arguments are drum sounds).</summary>
    public static void RevealPitches(RollViewport view, int lowPitch, int highPitch)
    {
        // On a drum staff the rows are slots, and the sounds are those of the lowest and the highest row.
        // With folded rows the same: a pitch whose row is folded away goes to the nearest shown row.
        (lowPitch, highPitch) = (Math.Min(view.RowValueNear(lowPitch), view.RowValueNear(highPitch)), Math.Max(view.RowValueNear(lowPitch), view.RowValueNear(highPitch)));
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
