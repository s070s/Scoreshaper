namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>One velocity bar of the lane: the note it belongs to and the x (DIPs) of its stem.</summary>
public sealed record LaneStem(RollNote Note, double X);

/// <summary>
/// The geometry of the velocity lane (FR-K01, FR-K02): where a velocity is drawn, which stems are visible and which one a point picks.
/// The lane's drawing area starts under the splitter strip (<see cref="RollHitTest.SplitterHeight"/>) and keeps a small margin
/// at the top and the bottom: velocity 127 is at the top of it and velocity 1 at the bottom. Plain math, no drawing.
/// </summary>
public static class RollLane
{
    /// <summary>The lane panel's height limits and its first height (FR-K28).</summary>
    public const double MinHeight = 40;
    public const double MaxHeight = 240;
    public const double DefaultHeight = 120;

    /// <summary>Space between the drawing area and the lane's top and bottom edge.</summary>
    public const double Margin = 2;

    /// <summary>The notes written in one beat are drawn at least, this far apart (FR-K04).</summary>
    public const double ChordSpread = 3;

    /// <summary>A stem is picked when the point is this close to its x.</summary>
    public const double PickDistance = 4;

    /// <summary>A Shift drag changes the velocity by 1 for this many pixels (FR-K27).</summary>
    public const double FinePixelsPerStep = 4;

    private const int LowestVelocity = NotePerformance.MinVelocity;
    private const int HighestVelocity = NotePerformance.MaxVelocity;

    /// <summary>Keeps a lane height inside the limits (the caller uses 0 for a hidden lane and does not clamp that).</summary>
    public static double ClampHeight(double height) => Math.Clamp(height, MinHeight, MaxHeight);

    /// <summary>The y of the top of the drawing area.</summary>
    public static double ContentTop(RollViewport view) => view.LaneTop + RollHitTest.SplitterHeight + Margin;

    /// <summary>The y of the bottom of the drawing area, where a stem starts.</summary>
    public static double ContentBottom(RollViewport view) => view.Height - Margin;

    /// <summary>The y of a velocity (limited to 1 to 127): 1 at the bottom, 127 at the top.</summary>
    public static double YOf(RollViewport view, int velocity)
    {
        int clamped = Math.Clamp(velocity, LowestVelocity, HighestVelocity);
        double share = (clamped - LowestVelocity) / (double)(HighestVelocity - LowestVelocity);
        return ContentBottom(view) - (share * (ContentBottom(view) - ContentTop(view)));
    }

    /// <summary>The velocity at a y, rounded and limited to 1 to 127.</summary>
    public static int ValueAt(RollViewport view, double y)
    {
        double height = ContentBottom(view) - ContentTop(view);
        if (height <= 0)
        {
            return LowestVelocity;
        }

        double share = (ContentBottom(view) - y) / height;
        return Math.Clamp(LowestVelocity + (int)Math.Round(share * (HighestVelocity - LowestVelocity), MidpointRounding.AwayFromZero), LowestVelocity, HighestVelocity);
    }

    /// <summary>
    /// The stems of the edited voice's notes that start in view (a little beyond it). The notes of one written beat (a chord) go by start, then from low
    /// to high: each bar stands at its own start, but at least <see cref="ChordSpread"/> after the bar before it.
    /// </summary>
    public static IReadOnlyList<LaneStem> Stems(RollModel model, RollViewport view)
    {
        long fromTick = view.TickAt(RollViewport.KeyColumnWidth - PickDistance - (ChordSpread * 8));
        long toTick = view.TickAt(view.Width + PickDistance);
        var startingInView = model.NotesIn(fromTick, toTick, 0, RollViewport.MaxPitch)
            .Where(note => !note.IsFaint && note.Start >= fromTick && note.Start < toTick);
        var stems = new List<LaneStem>();
        foreach (var beat in startingInView.GroupBy(note => note.Position).OrderBy(group => group.Min(note => note.Start)))
        {
            double nextFree = double.MinValue;
            foreach (var note in beat.OrderBy(note => note.Start).ThenBy(note => note.Pitch))
            {
                double x = Math.Max(view.XOf(note.Start), nextFree);
                stems.Add(new LaneStem(note, x));
                nextFree = x + ChordSpread;
            }
        }

        return stems;
    }

    /// <summary>The stem nearest to x within <see cref="PickDistance"/>, or null (the first of two equally near ones).</summary>
    public static LaneStem? StemAt(IReadOnlyList<LaneStem> stems, double x) =>
        stems.Where(stem => Math.Abs(stem.X - x) <= PickDistance).MinBy(stem => Math.Abs(stem.X - x));

    /// <summary>
    /// The command for a velocity typed for the selection (FR-E45): every selected note gets it. Returns "" and the command,
    /// or the refusal sentence and null (nothing selected, or a velocity outside 1 to 127, BR-GG38).
    /// </summary>
    public static string TypedVelocity(IReadOnlyList<SelectedItem> selection, int velocity, out SetVelocitiesCommand? command)
    {
        command = null;
        if (velocity < LowestVelocity || velocity > HighestVelocity)
        {
            return NotePerformance.VelocityWords;
        }

        if (selection.Count == 0)
        {
            return "Nothing is selected.";
        }

        command = new SetVelocitiesCommand([.. selection.Select(item => (item, velocity))]);
        return "";
    }
}
