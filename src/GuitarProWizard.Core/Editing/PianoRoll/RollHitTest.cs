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

/// <summary>
/// What is under a point of the roll. Tick and Pitch are always those of the point itself; on a drum staff (<see cref="RollViewport.DrumRows"/>)
/// Pitch is the drum sound of the row. On every staff it is -1 below the last row.
/// </summary>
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
        int pitch = PitchUnder(view, y);
        var areaHit = HitOfArea(view, x, y);
        if (areaHit is not null)
        {
            return new RollHit(areaHit.Value, tick, pitch, null);
        }

        return HitOfGrid(model, view, x, tick, pitch);
    }

    /// <summary>The pitch of the row under y, or -1 below the last row.</summary>
    private static int PitchUnder(RollViewport view, double y)
    {
        if (view.DrumRows is not null)
        {
            return view.PitchAt(y);
        }

        // PitchAt brings a point below the lowest row up to it, which is right only for a drag that leaves the rows.
        return view.ValueAt(y) < 0 ? -1 : Math.Clamp(view.PitchAt(y), 0, RollViewport.MaxPitch);
    }

    /// <summary>Whether a wheel step at the point zooms in time: with Ctrl anywhere, and over the ruler without a key (BR-GE15).</summary>
    public static bool ZoomsTimeByWheel(RollViewport view, double x, double y, bool shift, bool ctrl, bool alt) =>
        ctrl || (!alt && !shift && HitOfArea(view, x, y) == RollHitKind.Ruler);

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
            if (y < view.LaneTop + SplitterHeight)
            {
                return RollHitKind.LaneSplitter;
            }

            // Left of the key column's edge is the lane's name. Not KeyColumn: a click there would play a piano key.
            return x < RollViewport.KeyColumnWidth ? RollHitKind.Outside : RollHitKind.Lane;
        }

        return x < RollViewport.KeyColumnWidth ? RollHitKind.KeyColumn : null;
    }

    private static RollHit HitOfGrid(RollModel model, RollViewport view, double x, long tick, int pitch)
    {
        if (pitch < 0)
        {
            return new RollHit(RollHitKind.Empty, tick, pitch, null);
        }

        var note = NoteUnder(model, view, x, pitch);
        if (note is null)
        {
            return new RollHit(RollHitKind.Empty, tick, pitch, null);
        }

        return new RollHit(KindOfNotePart(view, note, x), tick, pitch, note);
    }

    /// <summary>The note of the edited voice at the point; of overlapping notes the one that starts latest (drawn on top). A grace note is only drawn: it is never hit, so it cannot be dragged (FR-H19).</summary>
    private static RollNote? NoteUnder(RollModel model, RollViewport view, double x, int pitch)
    {
        var (fromTick, toTick) = SearchWindow(view, x);
        return TopNoteAt(model.NotesIn(fromTick, toTick, pitch, pitch).Where(note => !note.IsFaint && !note.IsGrace), view, x);
    }

    /// <summary>
    /// The faint note of another track under the point (FR-S06), or null when there is none, the point is not on the note grid, or a note of the edited
    /// voice is there (that one is hit first). Of overlapping notes the one drawn on top: the later track, then the one that starts latest.
    /// </summary>
    public static RollNote? OtherTrackNoteAt(RollModel model, RollOtherTracks others, RollViewport view, double x, double y)
    {
        if (HitOfArea(view, x, y) is not null)
        {
            return null;
        }

        int pitch = PitchUnder(view, y);
        if (pitch < 0 || NoteUnder(model, view, x, pitch) is not null)
        {
            return null;
        }

        var (fromTick, toTick) = SearchWindow(view, x);
        var candidates = others.NotesIn(fromTick, toTick, pitch, pitch);
        return candidates
            .Where(note => IsInsideDrawnNote(view, note, x))
            .OrderBy(note => note.Position.Track)
            .ThenBy(note => note.Start)
            .LastOrDefault();
    }

    /// <summary>The ticks to search for a note under x: a short note is drawn wider than it sounds, so the search starts a few pixels before the point; a drum hit is drawn around its start.</summary>
    private static (long From, long To) SearchWindow(RollViewport view, double x)
    {
        bool isDrumHit = view.DrumRows is not null;
        double reachBefore = isDrumHit ? DrumHitWidth(view) : MinNoteWidth;
        return (view.TickAt(x - reachBefore), view.TickAt(x + 1 + (isDrumHit ? reachBefore : 0)));
    }

    private static RollNote? TopNoteAt(IEnumerable<RollNote> candidates, RollViewport view, double x) =>
        candidates
            .Where(note => IsInsideDrawnNote(view, note, x))
            .OrderBy(note => note.Start)
            .LastOrDefault();

    /// <summary>
    /// The note a repeated click selects (FR-C16). The stack is the notes of the clicked note's pitch whose drawn bar lies under the click and that sound
    /// together with the clicked one, in the order of their starts: the answer is the one before the selected note, after the first the last again.
    /// Null for a stack of fewer than two, and when the selected note is not in it.
    /// </summary>
    public static SelectedItem? NoteBelowUnderClick(RollModel model, RollViewport view, double x, SelectedItem clicked, SelectedItem selected)
    {
        if (model.Find(clicked) is not { } top)
        {
            return null;
        }

        var (fromTick, toTick) = SearchWindow(view, x);
        var stack = model.NotesIn(fromTick, toTick, top.Pitch, top.Pitch)
            .Where(note => !note.IsFaint && !note.IsGrace && IsInsideDrawnNote(view, note, x))
            .Where(note => note.Start < top.Start + top.SoundTicks && top.Start < note.Start + note.SoundTicks)
            .OrderBy(note => note.Start)
            .ToList();
        int position = stack.FindIndex(note => note.Item == selected);
        if (stack.Count < 2 || position < 0)
        {
            return null;
        }

        return stack[(position - 1 + stack.Count) % stack.Count].Item;
    }

    private static bool IsInsideDrawnNote(RollViewport view, RollNote note, double x)
    {
        double left = DrawnLeft(view, note);
        return x >= left && x < left + DrawnWidth(view, note);
    }

    /// <summary>The x where the note is drawn from: its start, or on a drum staff a hit's start is the middle of its mark (FR-R04).</summary>
    public static double DrawnLeft(RollViewport view, RollNote note) =>
        view.DrumRows is null ? view.XOf(note.Start) : view.XOf(note.Start) - (DrumHitWidth(view) / 2);

    /// <summary>The drawn width of the note: at least <see cref="MinNoteWidth"/>; on a drum staff the length does not matter (FR-R05).</summary>
    public static double DrawnWidth(RollViewport view, RollNote note) =>
        view.DrumRows is null ? Math.Max(MinNoteWidth, note.SoundTicks * view.PixelsPerTick) : DrumHitWidth(view);

    /// <summary>
    /// Every drum hit takes as much width as a row is tall, but at most about half the width of a grid step, so that hits on neighbouring steps do not run into
    /// one another when the roll is zoomed out; never under <see cref="MinNoteWidth"/>. Painting and hit testing share it.
    /// </summary>
    public static double DrumHitWidth(RollViewport view)
    {
        double width = Math.Max(MinNoteWidth, view.RowHeight);
        if (view.GridStepTicks <= 0)
        {
            return width;
        }

        double halfStep = view.GridStepTicks * view.PixelsPerTick / 2;
        return Math.Max(MinNoteWidth, Math.Min(width, halfStep));
    }

    private static RollHitKind KindOfNotePart(RollViewport view, RollNote note, double x)
    {
        if (view.DrumRows is not null)
        {
            return RollHitKind.NoteBody;
        }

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
