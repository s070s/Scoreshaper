namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The eight handles of the selection box (FR-D10): four corners and four edges. The corners are listed first so they win where handles touch.</summary>
public enum RollBoxHandle
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
    Top,
    Bottom,
    Left,
    Right,
}

/// <summary>The three marks of the time selection on the ruler (FR-D08): the arrow at each end and the x that clears it.</summary>
public enum RollTimeHandle
{
    None,
    Start,
    End,
    Clear,
}

/// <summary>The place the selected notes take: from the first start to the last end, and from the lowest to the highest pitch (ticks, a quarter note is 960).</summary>
public sealed record RollNoteBox(long StartTick, long EndTick, int LowPitch, int HighPitch)
{
    /// <summary>The box around the notes, or null when there are none.</summary>
    public static RollNoteBox? Of(IReadOnlyCollection<RollNote> notes)
    {
        if (notes.Count == 0)
        {
            return null;
        }

        long end = notes.Max(note => note.Start + RollOperationSupport.ReachTicks(note.WrittenTicks, note.SoundTicks));
        return new RollNoteBox(notes.Min(note => note.Start), end, notes.Min(note => note.Pitch), notes.Max(note => note.Pitch));
    }
}

/// <summary>A rectangle of the roll in DIPs from its top-left corner (the box, a handle or a button).</summary>
public sealed record RollScreenRect(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;

    public double Height => Bottom - Top;

    public double MiddleX => (Left + Right) / 2;

    public double MiddleY => (Top + Bottom) / 2;

    public bool Contains(double x, double y) => x >= Left && x <= Right && y >= Top && y <= Bottom;
}

/// <summary>What the roll draws round the selected notes: their box, and whether the box has its eight handles.</summary>
public sealed record RollSelectionChrome(RollNoteBox Box, bool HasHandles);

/// <summary>
/// The selection extras of the piano roll (FR-D08, D10, D11, D17, D18): the places of the time selection's arrows, the selection box's handles and the repeat
/// button, which of them a point hits, the box a handle drag makes, and the notes a double-click on a key or a bar selects. Like <see cref="RollGestures"/> it
/// holds the rules only; the painter draws what it places and the view model carries out the mouse.
/// </summary>
public static class RollSelectionExtras
{
    /// <summary>The smallest box a drag leaves: a quarter of a beat wide and, when the notes have more than one pitch, one semitone high (the default "Smallest box").</summary>
    public const int SmallestBoxTicks = 240;

    /// <summary>A box has handles from this many selected notes on; one note has its own edges to resize (BR-GE27).</summary>
    public const int FewestNotesForHandles = 2;

    public const double HandleSize = 8;
    public const double HandleGrab = 6;
    public const double RepeatGap = 8;
    public const double RepeatSize = 18;
    public const double ArrowWidth = 12;
    public const double ClearWidth = 14;
    public const double ClearGap = 2;

    /// <summary>The most copies one drag of the repeat button makes.</summary>
    public const int MostRepeats = 64;

    private static readonly RollBoxHandle[] Handles = Enum.GetValues<RollBoxHandle>();

    // ----- The box and its handles (FR-D10) -----

    /// <summary>The box and handles to draw for the selected items of a staff with pitch rows; null with nothing selected, and on a drum staff (stretching is greyed out there).</summary>
    public static RollSelectionChrome? ChromeOf(RollModel model, RollViewport view, IEnumerable<SelectedItem> selected, bool isDrumStaff)
    {
        if (isDrumStaff || view.DrumRows is not null)
        {
            return null;
        }

        var notes = NotesOf(model, selected);
        var box = RollNoteBox.Of(notes);
        return box is null ? null : new RollSelectionChrome(box, notes.Count >= FewestNotesForHandles);
    }

    /// <summary>The notes of the edited voice that the items address (faint notes of other voices are left out).</summary>
    public static List<RollNote> NotesOf(RollModel model, IEnumerable<SelectedItem> selected) =>
        RollOperationSupport.OrderedByStart(selected.Select(model.Find).OfType<RollNote>().Where(note => !note.IsFaint).Distinct());

    /// <summary>The box on the screen: from the top of the highest pitch's row to the bottom of the lowest pitch's row.</summary>
    public static RollScreenRect AreaOf(RollViewport view, RollNoteBox box) =>
        new(view.XOf(box.StartTick), view.YOf(box.HighPitch), view.XOf(box.EndTick), view.YOf(box.LowPitch) + view.RowHeight);

    /// <summary>The middle of the handle on the box's edge or corner.</summary>
    public static (double X, double Y) HandleCentre(RollScreenRect area, RollBoxHandle handle)
    {
        double x = handle switch
        {
            RollBoxHandle.TopLeft or RollBoxHandle.BottomLeft or RollBoxHandle.Left => area.Left,
            RollBoxHandle.TopRight or RollBoxHandle.BottomRight or RollBoxHandle.Right => area.Right,
            _ => area.MiddleX,
        };
        double y = handle switch
        {
            RollBoxHandle.TopLeft or RollBoxHandle.TopRight or RollBoxHandle.Top => area.Top,
            RollBoxHandle.BottomLeft or RollBoxHandle.BottomRight or RollBoxHandle.Bottom => area.Bottom,
            _ => area.MiddleY,
        };
        return (x, y);
    }

    /// <summary>The handle at the point, or null. A handle is hit within <see cref="HandleGrab"/> of its middle.</summary>
    public static RollBoxHandle? HandleAt(RollScreenRect area, double x, double y)
    {
        foreach (var handle in Handles)
        {
            var (handleX, handleY) = HandleCentre(area, handle);
            if (Math.Abs(x - handleX) <= HandleGrab && Math.Abs(y - handleY) <= HandleGrab)
            {
                return handle;
            }
        }

        return null;
    }

    /// <summary>The repeat button (FR-D11): right of the box, in the middle of its height.</summary>
    public static RollScreenRect RepeatButtonArea(RollScreenRect box) =>
        new(box.Right + RepeatGap, box.MiddleY - (RepeatSize / 2), box.Right + RepeatGap + RepeatSize, box.MiddleY + (RepeatSize / 2));

    public static bool IsOnRepeatButton(RollScreenRect box, double x, double y) => RepeatButtonArea(box).Contains(x, y);

    /// <summary>
    /// The box after the handle was dragged to the tick and pitch under the mouse: the edges the handle holds move, the others stay. The box never gets
    /// smaller than <see cref="SmallestBoxTicks"/> or, with more than one pitch, one semitone; with a single pitch the top and bottom handles change nothing.
    /// </summary>
    public static RollNoteBox Dragged(RollNoteBox box, RollBoxHandle handle, long tick, int pitch)
    {
        long start = box.StartTick;
        long end = box.EndTick;
        int low = box.LowPitch;
        int high = box.HighPitch;
        bool hasPitches = box.HighPitch > box.LowPitch;
        int mousePitch = Math.Clamp(pitch, 0, RollViewport.MaxPitch);

        if (handle is RollBoxHandle.Left or RollBoxHandle.TopLeft or RollBoxHandle.BottomLeft)
        {
            start = Math.Min(Math.Max(0, tick), end - SmallestBoxTicks);
        }

        if (handle is RollBoxHandle.Right or RollBoxHandle.TopRight or RollBoxHandle.BottomRight)
        {
            end = Math.Max(tick, start + SmallestBoxTicks);
        }

        if (hasPitches && handle is RollBoxHandle.Top or RollBoxHandle.TopLeft or RollBoxHandle.TopRight)
        {
            high = Math.Max(mousePitch, low + 1);
        }

        if (hasPitches && handle is RollBoxHandle.Bottom or RollBoxHandle.BottomLeft or RollBoxHandle.BottomRight)
        {
            low = Math.Min(mousePitch, high - 1);
        }

        return new RollNoteBox(start, end, low, high);
    }

    /// <summary>The notes as faint marks in the stretched box, to show where a handle drag will put them.</summary>
    public static IReadOnlyList<RollGhost> StretchGhosts(IReadOnlyList<RollNote> notes, RollNoteBox from, RollNoteBox to)
    {
        var map = new RollBoxMap(from, to);
        return [.. notes.Select(note => new RollGhost(map.Tick(note.Start), map.Ticks(note.SoundTicks), map.Pitch(note.Pitch), IsErase: false))];
    }

    // ----- The repeat button (FR-D11) -----

    /// <summary>
    /// How many copies a drag of the repeat button makes when it ends at the tick: one copy (a click) up to the end of the first copy, then one more for
    /// every distance between a note and its copy (<see cref="RollOperations.RepeatDistance"/>, the one the copies use) the mouse is further right; never
    /// more than <see cref="MostRepeats"/>.
    /// </summary>
    public static int RepeatCount(RollNoteBox box, long tick, long distance)
    {
        long step = Math.Max(1, distance);
        long beyond = tick - box.EndTick;
        long copies = beyond <= 0 ? 1 : (beyond + step - 1) / step;
        return (int)Math.Clamp(copies, 1, MostRepeats);
    }

    // ----- The time selection's handles (FR-D08) -----

    /// <summary>The place of a mark of the time selection in the lower row of the ruler (the arrows touch the ends, the x sits after the right arrow).</summary>
    public static RollScreenRect TimeHandleArea(RollViewport view, RollTimeRange selection, RollTimeHandle handle)
    {
        var range = selection.Normalized();
        double top = RollViewport.SectionRowHeight;
        double bottom = RollViewport.ChordRowTop;
        double startX = view.XOf(range.Start);
        double endX = view.XOf(range.End);
        return handle switch
        {
            RollTimeHandle.Start => new RollScreenRect(startX - ArrowWidth, top, startX, bottom),
            RollTimeHandle.End => new RollScreenRect(endX, top, endX + ArrowWidth, bottom),
            _ => new RollScreenRect(endX + ArrowWidth + ClearGap, top, endX + ArrowWidth + ClearGap + ClearWidth, bottom),
        };
    }

    /// <summary>The mark of the time selection at the point of the ruler, or <see cref="RollTimeHandle.None"/>.</summary>
    public static RollTimeHandle TimeHandleAt(RollViewport view, RollTimeRange? selection, double x, double y)
    {
        if (selection is null || selection.IsEmpty)
        {
            return RollTimeHandle.None;
        }

        RollTimeHandle[] marks = [RollTimeHandle.Start, RollTimeHandle.End, RollTimeHandle.Clear];
        return marks.FirstOrDefault(mark => TimeHandleArea(view, selection, mark).Contains(x, y));
    }

    /// <summary>
    /// The time selection after an arrow was dragged to the tick (snapped to the grid when asked, kept inside the song). An arrow never passes the other
    /// end: the selection stays as it was when the result would hold no time.
    /// </summary>
    public static RollTimeRange ResizeTime(RollTimeRange selection, RollTimeHandle handle, long tick, RollTimeMap time, int stepTicks, bool snaps)
    {
        var range = selection.Normalized();
        long placed = snaps && stepTicks > 0 ? RollGrid.Snap(time, tick, stepTicks) : tick;
        placed = Math.Clamp(placed, 0, time.SongEnd);
        var resized = handle switch
        {
            RollTimeHandle.Start => new RollTimeRange(placed, range.End),
            RollTimeHandle.End => new RollTimeRange(range.Start, placed),
            _ => range,
        };
        return resized.Start < resized.End ? resized : range;
    }

    // ----- Double-clicks (FR-D17, D18) -----

    /// <summary>Every note of the edited voice that has the pitch (a double-click on its key); on a drum staff the pitch is the drum sound of the row.</summary>
    public static IReadOnlyList<SelectedItem> NotesOfPitch(RollModel model, int pitch) =>
        [.. RollOperationSupport.EditedNotes(model).Where(note => note.Pitch == pitch).Select(note => note.Item)];

    /// <summary>The notes that start in the bar under the tick (a double-click on the ruler); none when the tick is outside the song.</summary>
    public static IReadOnlyList<SelectedItem> NotesOfBarAt(RollModel model, long tick)
    {
        var time = model.Time;
        if (time.BarCount == 0 || tick < time.BarStart(0) || tick >= time.SongEnd)
        {
            return [];
        }

        return RollLoopRules.NotesIn(model, RollLoopRules.Bar(time, time.BarAt(tick))!);
    }
}

/// <summary>How a box stretched from one place to another moves a note's start, length and pitch: every tick and pitch keeps its place between the two edges.</summary>
internal sealed class RollBoxMap
{
    private readonly RollNoteBox from;
    private readonly RollNoteBox to;
    private readonly double timeFactor;
    private readonly double pitchFactor;

    public RollBoxMap(RollNoteBox fromBox, RollNoteBox toBox)
    {
        from = fromBox;
        to = toBox;
        timeFactor = (double)(to.EndTick - to.StartTick) / Math.Max(1, from.EndTick - from.StartTick);
        pitchFactor = from.HighPitch > from.LowPitch ? (double)(to.HighPitch - to.LowPitch) / (from.HighPitch - from.LowPitch) : 0;
    }

    public long Tick(long tick) => to.StartTick + (long)Math.Round((tick - from.StartTick) * timeFactor);

    public int Ticks(int length) => Math.Max(1, (int)Math.Round(length * timeFactor));

    public int Pitch(int pitch) => to.LowPitch + (int)Math.Round((pitch - from.LowPitch) * pitchFactor);
}
