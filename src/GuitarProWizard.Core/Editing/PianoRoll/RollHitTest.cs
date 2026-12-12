namespace GuitarProWizard.Core.Editing.PianoRoll;

public enum RollHitKind
{
    NoteBody,
    NoteStartEdge,
    NoteEndEdge,
    Empty,
    KeyColumn,
    Ruler,
    Lane,
    LaneSplitter,
    Outside,
}

/// <summary>What is under a point of the roll. Tick and Pitch are always those of the point itself.</summary>
public sealed record RollHit(RollHitKind Kind, long Tick, int Pitch, RollNote? Note);

/// <summary>Finds what is under a point of the roll area (x and y in DIPs from its top-left corner).</summary>
public static class RollHitTest
{
    public const double SplitterHeight = 4;
    public const double MinNoteWidth = 3;
    public const double MaxEdgeWidth = 5;

    public static RollHit At(RollModel model, RollViewport view, double x, double y)
    {
        long tick = view.TickAt(x);
        int pitch = Math.Clamp(view.PitchAt(y), 0, RollViewport.MaxPitch);
        var areaHit = HitOfArea(view, x, y);
        if (areaHit is not null)
        {
            return new RollHit(areaHit.Value, tick, pitch, null);
        }

        return HitOfGrid(model, view, x, tick, pitch);
    }

    /// <summary>The hit for everything but the note grid, or null when the point is in the grid.</summary>
    private static RollHitKind? HitOfArea(RollViewport view, double x, double y)
    {
        if (x < 0 || y < 0 || x >= view.Width || y >= view.Height)
        {
            return RollHitKind.Outside;
        }

        if (y < RollViewport.RulerHeight)
        {
            return RollHitKind.Ruler;
        }

        if (view.LaneHeight > 0 && y >= view.LaneTop)
        {
            return y < view.LaneTop + SplitterHeight ? RollHitKind.LaneSplitter : RollHitKind.Lane;
        }

        return x < RollViewport.KeyColumnWidth ? RollHitKind.KeyColumn : null;
    }

    private static RollHit HitOfGrid(RollModel model, RollViewport view, double x, long tick, int pitch)
    {
        var note = NoteUnder(model, view, x, pitch);
        if (note is null)
        {
            return new RollHit(RollHitKind.Empty, tick, pitch, null);
        }

        return new RollHit(KindOfNotePart(view, note, x), tick, pitch, note);
    }

    /// <summary>The note of the edited voice at the point; of overlapping notes the one that starts latest (drawn on top).</summary>
    private static RollNote? NoteUnder(RollModel model, RollViewport view, double x, int pitch)
    {
        // A short note is drawn wider than it sounds, so the search starts a few pixels before the point.
        long fromTick = view.TickAt(x - MinNoteWidth);
        long toTick = view.TickAt(x + 1);
        var candidates = model.NotesIn(fromTick, toTick, pitch, pitch).Where(note => !note.IsFaint);
        return candidates
            .Where(note => IsInsideDrawnNote(view, note, x))
            .OrderBy(note => note.Start)
            .LastOrDefault();
    }

    private static bool IsInsideDrawnNote(RollViewport view, RollNote note, double x)
    {
        double left = view.XOf(note.Start);
        return x >= left && x < left + DrawnWidth(view, note);
    }

    private static double DrawnWidth(RollViewport view, RollNote note) =>
        Math.Max(MinNoteWidth, note.SoundTicks * view.PixelsPerTick);

    private static RollHitKind KindOfNotePart(RollViewport view, RollNote note, double x)
    {
        double left = view.XOf(note.Start);
        double drawnWidth = DrawnWidth(view, note);
        double edgeWidth = Math.Min(MaxEdgeWidth, drawnWidth / 4);
        if (x < left + edgeWidth)
        {
            return RollHitKind.NoteStartEdge;
        }

        return x >= left + drawnWidth - edgeWidth ? RollHitKind.NoteEndEdge : RollHitKind.NoteBody;
    }
}
