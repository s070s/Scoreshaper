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

/// <summary>
/// The press that took hold of a handle or an arrow, kept as a time and a row of the view (not as pixels, so turning the wheel during the drag does no
/// harm): a drag moves an edge as far as the mouse has gone from there, not to where the mouse is (R5-U09-001).
/// </summary>
public sealed class RollHandlePress
{
    private readonly double tick;
    private readonly double row;

    private RollHandlePress(double tick, double row)
    {
        this.tick = tick;
        this.row = row;
    }

    /// <summary>True from the first move of <see cref="RollGestures.DragThresholdPixels"/> on; until then a release is a click.</summary>
    public bool IsDragging { get; private set; }

    public static RollHandlePress At(RollViewport view, double x, double y) => new(TickUnder(view, x), RowUnder(view, y));

    public bool Move(RollViewport view, double x, double y)
    {
        double movedX = (TickUnder(view, x) - tick) * view.PixelsPerTick;
        double movedY = (row - RowUnder(view, y)) * view.RowHeight;
        IsDragging = IsDragging || Math.Abs(movedX) >= RollGestures.DragThresholdPixels || Math.Abs(movedY) >= RollGestures.DragThresholdPixels;
        return IsDragging;
    }

    public long TicksMoved(RollViewport view, double x) => (long)Math.Round(TickUnder(view, x) - tick);

    /// <summary>The whole rows the mouse has gone up (negative: down).</summary>
    public int RowsMoved(RollViewport view, double y) => (int)Math.Round(RowUnder(view, y) - row, MidpointRounding.AwayFromZero);

    private static double TickUnder(RollViewport view, double x) => view.ScrollTick + ((x - RollViewport.KeyColumnWidth) / view.PixelsPerTick);

    private static double RowUnder(RollViewport view, double y) => view.TopPitch - ((y - RollViewport.RulerHeight) / view.RowHeight);
}

/// <summary>
/// The place the selected notes take as they are written (not as they are heard): from the first written start to the last written end, and from the
/// lowest to the highest pitch (ticks, a quarter note is 960).
/// </summary>
public sealed record RollNoteBox(long StartTick, long EndTick, int LowPitch, int HighPitch)
{
    /// <summary>The box around the notes, or null when there are none.</summary>
    public static RollNoteBox? Of(IReadOnlyCollection<RollNote> notes)
    {
        if (notes.Count == 0)
        {
            return null;
        }

        long end = notes.Max(note => note.WrittenStart + note.WrittenTicks);
        return new RollNoteBox(notes.Min(note => note.WrittenStart), end, notes.Min(note => note.Pitch), notes.Max(note => note.Pitch));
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
    private const double ButtonClearance = 2;
    public const double ArrowWidth = 12;
    public const double ClearWidth = 14;
    public const double ClearGap = 2;

    /// <summary>The most copies one drag of the repeat button makes.</summary>
    public const int MostRepeats = 64;

    private static readonly RollBoxHandle[] Handles = Enum.GetValues<RollBoxHandle>();
    private static readonly RollBoxHandle[] SideHandles = [RollBoxHandle.Left, RollBoxHandle.Right];

    // ----- The box and its handles (FR-D10) -----

    /// <summary>The box and handles to draw for the selected items of a staff with pitch rows; null with nothing selected, and on a drum staff (stretching is greyed out there).</summary>
    public static RollSelectionChrome? ChromeOf(RollModel model, RollViewport view, IEnumerable<SelectedItem> selected, bool isDrumStaff)
    {
        if (isDrumStaff || view.DrumRows is not null)
        {
            return null;
        }

        var notes = NotesOf(model, selected);
        // With folded rows the selected notes may all be hidden: then there is nothing to draw a box round.
        var box = notes.Any(note => view.ValueOf(note.Pitch) >= 0) ? RollNoteBox.Of(notes) : null;
        return box is null ? null : new RollSelectionChrome(box, notes.Count >= FewestNotesForHandles);
    }

    /// <summary>The notes of the edited voice that the items address (faint notes of other voices are left out).</summary>
    public static List<RollNote> NotesOf(RollModel model, IEnumerable<SelectedItem> selected) =>
        RollOperationSupport.OrderedByStart(selected.Select(model.Find).OfType<RollNote>().Where(note => !note.IsFaint).Distinct());

    /// <summary>The box on the screen: from the top of the highest pitch's row to the bottom of the lowest pitch's row; a pitch whose row is folded away takes the nearest shown one.</summary>
    public static RollScreenRect AreaOf(RollViewport view, RollNoteBox box) =>
        new(view.XOf(box.StartTick), view.YOfValue(view.RowValueNear(box.HighPitch)), view.XOf(box.EndTick), view.YOfValue(view.RowValueNear(box.LowPitch)) + view.RowHeight);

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

    /// <summary>The handles the box offers: all eight, or with one pitch only those at its sides, as one row cannot be stretched in height.</summary>
    public static IReadOnlyList<RollBoxHandle> HandlesOf(RollNoteBox box) => box.HighPitch > box.LowPitch ? Handles : SideHandles;

    /// <summary>The handle of the box at the point, or null. A handle is hit within <see cref="HandleGrab"/> of its middle.</summary>
    public static RollBoxHandle? HandleAt(RollScreenRect area, RollNoteBox box, double x, double y)
    {
        foreach (var handle in HandlesOf(box))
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
    /// Where the repeat button is drawn and hit, or null for none. One selected note shows it with the Select tool only, so it is never in the way while
    /// drawing. It stands right of the box, else just above or below it, wherever no note is drawn.
    /// </summary>
    public static RollScreenRect? RepeatButtonFor(RollModel model, RollViewport view, IReadOnlyList<RollNote> selected, RollTool tool)
    {
        bool isLoneNoteWhileDrawing = selected.Count < FewestNotesForHandles && tool != RollTool.Select;
        if (selected.Count == 0 || isLoneNoteWhileDrawing)
        {
            return null;
        }

        var box = AreaOf(view, RollNoteBox.Of(selected)!);
        var places = PlacesAboveAndBelow(box).Where(place => IsInGrid(view, place)).Prepend(RepeatButtonArea(box));
        return places.FirstOrDefault(place => IsFree(model, view, place));
    }

    /// <summary>A press with Ctrl or Shift belongs to the selection, never to the button.</summary>
    public static bool TakesPress(RollScreenRect? button, double x, double y, RollModifiers modifiers) =>
        button is not null && (modifiers & (RollModifiers.Ctrl | RollModifiers.Shift)) == 0 && button.Contains(x, y);

    /// <summary>Above and below the right end of the box, then above and below its left end.</summary>
    private static IEnumerable<RollScreenRect> PlacesAboveAndBelow(RollScreenRect box)
    {
        double[] lefts = [box.Right - RepeatSize, box.Left];
        double[] tops = [box.Top - ButtonClearance - RepeatSize, box.Bottom + ButtonClearance];
        return lefts.SelectMany(left => tops.Select(top => new RollScreenRect(left, top, left + RepeatSize, top + RepeatSize)));
    }

    private static bool IsInGrid(RollViewport view, RollScreenRect place) =>
        place.Top >= RollViewport.RulerHeight && place.Bottom <= (view.LaneHeight > 0 ? view.LaneTop : view.Height) && place.Left >= RollViewport.KeyColumnWidth;

    private static bool IsFree(RollModel model, RollViewport view, RollScreenRect place)
    {
        long fromTick = view.TickAt(place.Left - RollHitTest.MinNoteWidth);
        long toTick = view.TickAt(place.Right) + 1;
        return !model.NotesIn(fromTick, toTick, 0, RollViewport.MaxPitch).Any(note => IsDrawnUnder(view, note, place));
    }

    private static bool IsDrawnUnder(RollViewport view, RollNote note, RollScreenRect place)
    {
        if (view.ValueOf(note.Pitch) < 0)
        {
            return false;
        }

        double left = RollHitTest.DrawnLeft(view, note);
        double top = view.YOf(note.Pitch);
        return left < place.Right && left + RollHitTest.DrawnWidth(view, note) > place.Left && top < place.Bottom && top + view.RowHeight > place.Top;
    }

    /// <summary>
    /// The box after the handle was dragged to the tick and pitch under the mouse: the edges the handle holds move, the others stay. The box never gets
    /// smaller than <see cref="SmallestBoxTicks"/> (a box that is narrower already keeps its width) or, with more than one pitch, one semitone; with a single
    /// pitch the top and bottom handles change nothing.
    /// </summary>
    public static RollNoteBox Dragged(RollNoteBox box, RollBoxHandle handle, long tick, int pitch)
    {
        long start = box.StartTick;
        long end = box.EndTick;
        int low = box.LowPitch;
        int high = box.HighPitch;
        bool hasPitches = box.HighPitch > box.LowPitch;
        int mousePitch = Math.Clamp(pitch, 0, RollViewport.MaxPitch);
        // A chord of 1/32 notes is narrower than the smallest box: it must not be pushed up to it.
        long smallestTicks = Math.Min(SmallestBoxTicks, end - start);

        if (handle is RollBoxHandle.Left or RollBoxHandle.TopLeft or RollBoxHandle.BottomLeft)
        {
            start = Math.Min(Math.Max(0, tick), end - smallestTicks);
        }

        if (handle is RollBoxHandle.Right or RollBoxHandle.TopRight or RollBoxHandle.BottomRight)
        {
            end = Math.Max(tick, start + smallestTicks);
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

    /// <summary>
    /// The box while a handle is dragged: the edges the handle holds move as far as the mouse has from the press, in whole rows and, with a step
    /// (0 = free), onto the grid. An edge that has not moved stays where it is, also off the grid.
    /// </summary>
    public static RollNoteBox BoxAfterDrag(
        RollViewport view, RollNoteBox box, RollBoxHandle handle, RollHandlePress press, double x, double y, RollTimeMap time, double stepTicks)
    {
        if (!press.Move(view, x, y))
        {
            return box;
        }

        bool holdsStart = handle is RollBoxHandle.Left or RollBoxHandle.TopLeft or RollBoxHandle.BottomLeft;
        bool holdsTop = handle is RollBoxHandle.Top or RollBoxHandle.TopLeft or RollBoxHandle.TopRight;
        long timeEdge = holdsStart ? box.StartTick : box.EndTick;
        long tick = EdgeAfter(timeEdge, press.TicksMoved(view, x), time, stepTicks);
        int rows = press.RowsMoved(view, y);
        var dragged = Dragged(box, handle, tick, PitchAfter(view, holdsTop ? box.HighPitch : box.LowPitch, rows));

        // The smallest box of Dragged must not push an edge the mouse did not move.
        if (tick == timeEdge)
        {
            dragged = dragged with { StartTick = box.StartTick, EndTick = box.EndTick };
        }

        return rows == 0 ? dragged with { LowPitch = box.LowPitch, HighPitch = box.HighPitch } : dragged;
    }

    /// <summary>The time selection while an arrow is dragged: that end goes as far as the mouse has from the press, as an edge of the box does.</summary>
    public static RollTimeRange TimeAfterDrag(
        RollViewport view, RollTimeRange selection, RollTimeHandle handle, RollHandlePress press, double x, double y, RollTimeMap time, double stepTicks)
    {
        if (!press.Move(view, x, y))
        {
            return selection;
        }

        var range = selection.Normalized();
        long edge = handle == RollTimeHandle.Start ? range.Start : range.End;
        long tick = EdgeAfter(edge, press.TicksMoved(view, x), time, stepTicks);
        return tick == edge ? selection : ResizeTime(selection, handle, tick, time, stepTicks, snaps: false);
    }

    private static long EdgeAfter(long edge, long ticksMoved, RollTimeMap time, double stepTicks)
    {
        if (stepTicks <= 0)
        {
            return edge + ticksMoved;
        }

        // A move that rounds to no step leaves the edge, so a sideways wobble does not pull a triplet end onto the grid.
        return Math.Abs(ticksMoved) < stepTicks / 2 ? edge : RollGrid.Snap(time, Math.Max(0, edge + ticksMoved), stepTicks);
    }

    /// <summary>The pitch so many rows above the edge's row (with Fold on a row is not a semitone); the edge itself where there is no such row.</summary>
    private static int PitchAfter(RollViewport view, int edge, int rows)
    {
        if (rows == 0)
        {
            return edge;
        }

        int pitch = view.PitchOfValue(view.RowValueNear(edge) + rows);
        return pitch >= 0 ? pitch : edge;
    }

    /// <summary>The notes as faint marks in the stretched box, to show where a handle drag will put them.</summary>
    public static IReadOnlyList<RollGhost> StretchGhosts(IReadOnlyList<RollNote> notes, RollNoteBox from, RollNoteBox to, RollScale? scaleLock = null)
    {
        var map = new RollBoxMap(from, to);
        return [.. notes.Select(note => new RollGhost(map.Tick(note.Start), map.Ticks(note.SoundTicks), RollBoxMap.Locked(note.Pitch, map.Pitch(note.Pitch), scaleLock), IsErase: false))];
    }

    // ----- The repeat button (FR-D11) -----

    /// <summary>
    /// How many copies a drag of the repeat button makes when it ends at the tick: one copy (a click) up to the end of the first copy, then one more for
    /// every copy (<see cref="RollOperations.RepeatShifts"/>, the places the copies go to) the mouse has passed; never
    /// more than <see cref="MostRepeats"/>.
    /// </summary>
    public static int RepeatCount(RollNoteBox box, long tick, IReadOnlyList<long> shifts)
    {
        int copiesPassed = shifts.Count(shift => box.EndTick + shift < tick);
        return Math.Clamp(copiesPassed + 1, 1, MostRepeats);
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
            // Left of the key column there is no room: then the arrow stands inside the stretch.
            RollTimeHandle.Start when startX - ArrowWidth < RollViewport.KeyColumnWidth => new RollScreenRect(startX, top, startX + ArrowWidth, bottom),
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

        // The end arrow first: it is drawn on top where a short stretch at the left edge has the start arrow inside it.
        RollTimeHandle[] marks = [RollTimeHandle.End, RollTimeHandle.Start, RollTimeHandle.Clear];
        return marks.FirstOrDefault(mark => TimeHandleArea(view, selection, mark).Contains(x, y));
    }

    /// <summary>
    /// The time selection after an arrow was dragged to the tick (snapped to the grid when asked, kept inside the song). An arrow never passes the other
    /// end: the selection stays as it was when the result would hold no time.
    /// </summary>
    public static RollTimeRange ResizeTime(RollTimeRange selection, RollTimeHandle handle, long tick, RollTimeMap time, double stepTicks, bool snaps)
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

    /// <summary>
    /// The notes a press on a key of the keyboard selects: every note of its pitch for a double-click and for Ctrl+click. Null for any other press,
    /// which selects nothing.
    /// </summary>
    public static IReadOnlyList<SelectedItem>? PickedByKey(RollModel model, RollHit hit, RollButton button, RollModifiers modifiers, int clickCount)
    {
        bool isPick = button == RollButton.Left && (clickCount == 2 || modifiers.HasFlag(RollModifiers.Ctrl));
        if (!isPick || hit.Kind != RollHitKind.KeyColumn || hit.Pitch < 0)
        {
            return null;
        }

        return NotesOfPitch(model, hit.Pitch);
    }

    /// <summary>Every note of the edited voice that has the pitch (a double-click on its key); on a drum staff the pitch is the drum sound of the row.</summary>
    public static IReadOnlyList<SelectedItem> NotesOfPitch(RollModel model, int pitch) =>
        [.. RollOperationSupport.EditedNotes(model).Where(note => note.Pitch == pitch).Select(note => note.Item)];

    /// <summary>What a double-click on a key says that selected nothing: the notes of the pitch may all be in another voice.</summary>
    public static string NothingOfPitch(RollModel model, int pitch, string pitchName)
    {
        var all = Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar);
        return all.Any(note => note.Pitch == pitch && IsOfAnotherVoice(model, note))
            ? $"The notes of {pitchName} are in another voice: choose that voice to select them."
            : $"No note of {pitchName} in this track.";
    }

    /// <summary>The same for a double-click on the ruler over the bar (counted from 0).</summary>
    public static string NothingInBar(RollModel model, int bar) => model.NotesInBar(bar).Any(note => IsOfAnotherVoice(model, note))
        ? $"The notes of bar {bar + 1} are in another voice: choose that voice to select them."
        : $"No note starts in bar {bar + 1}.";

    // A faint note of a repeated bar cannot be selected in any voice.
    private static bool IsOfAnotherVoice(RollModel model, RollNote note) => !note.IsRepeated && note.Voice != model.EditedVoice;

    /// <summary>What the status line says of the notes a change has placed on rows that Fold hides; "" when all of them are shown.</summary>
    public static string HiddenByFoldSentence(RollModel model, RollViewport view, IEnumerable<SelectedItem> placed, Func<int, string> pitchName)
    {
        if (view.DrumRows is not null)
        {
            return "";
        }

        var hidden = placed.Select(model.Find).OfType<RollNote>().Where(note => view.ValueOf(note.Pitch) < 0).ToList();
        return hidden.Count switch
        {
            0 => "",
            1 => $"The note is now {pitchName(hidden[0].Pitch)}, hidden by Fold.",
            _ => $"{hidden.Count} of the notes are now hidden by Fold.",
        };
    }

    /// <summary>Why a double-click on the ruler at this tick selects no bar; "" when it does.</summary>
    public static string BarDoubleClickRefusal(RollModel model, long tick) => tick >= model.Time.SongEnd ? "The song ends before this place." : "";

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

    /// <summary>The pitch Scale lock gives a stretched note: a note that keeps its pitch stays, also outside the scale.</summary>
    public static int Locked(int oldPitch, int newPitch, RollScale? scaleLock) =>
        scaleLock is null || newPitch == oldPitch ? newPitch : scaleLock.Nearest(newPitch);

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
