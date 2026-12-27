namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The Point tool (FR-B07, FR-F02, FR-F03, FR-F10, FR-F12, FR-C25) of the mouse state machine. A drag moves the point under the pointer: its value snaps to a
/// quarter tone (as Guitar Pro bends), or to a semitone with Shift, and stays inside the bend limit; a point between the ends also moves in time. While it
/// moves the curve is shown as it will be (<see cref="RollFeedback.Curve"/>) and the pitch it reaches is played (<see cref="RollFeedback.PitchesToHear"/>).
/// A double-click or an Alt+click on a note adds a point; a right-click or a double-click on a point deletes it. Each gesture is one undo step; it is greyed out
/// on a drum staff (the pointer shows Forbidden). A press that is on no point and adds none works as the Select tool does.
/// </summary>
public sealed partial class RollGestures
{
    private RollCurveHit? curvePress;
    private IReadOnlyList<PitchWheelPoint> curveDraft = [];
    private int heardCurvePitch;

    /// <summary>How far a curve may bend (FR-F12): 2 semitones up and 1 down, as a guitar bends, unless the App sets another.</summary>
    public RollCurveLimit CurveLimit { get; set; } = RollCurveLimit.Guitar;

    private void StartPoint()
    {
        if (pressedOnDrums)
        {
            dragKind = DragKind.Forbidden;
            return;
        }

        curvePress = RollCurves.PointAt(Model, View, pressX, pressY);
        if (curvePress is { } found)
        {
            dragKind = DragKind.CurvePoint;
            clickKind = ClickKind.CurvePoint;
            curveDraft = found.Note.Curve!.Points;
            heardCurvePitch = RollCurves.PitchReached(found.Note, curveDraft[found.Index].Value);
            return;
        }

        bool addsPoint = pressHit.Note is not null && (pressClickCount == 2 || modifiers.HasFlag(RollModifiers.Alt));
        if (addsPoint)
        {
            clickKind = ClickKind.CurveAdd;
            return;
        }

        ChooseForPencilOrSelect();
    }

    /// <summary>A right-click on a point of a curve with the Point tool deletes it instead of opening the menu (FR-F10). False when the click is not on a point.</summary>
    private bool StartPointDelete()
    {
        if (pressedTool != RollTool.Point || pressedOnDrums)
        {
            return false;
        }

        curvePress = RollCurves.PointAt(Model, View, pressX, pressY);
        if (curvePress is null)
        {
            return false;
        }

        clickKind = ClickKind.CurveDelete;
        return true;
    }

    /// <summary>The curve with the dragged point where the pointer puts it (FR-F03); the pitch it reaches is played when that pitch changes (FR-C25).</summary>
    private void UpdateCurveDrag(double x, double y)
    {
        if (curvePress is not { } found)
        {
            return;
        }

        var points = found.Note.Curve!.Points;
        int wheel = CurveLimit.Clamp(DraggedWheel(found, points[found.Index].Value, y));
        var moved = RollCurveEdits.Move(points, found.Index, DraggedTick(found, points, x), wheel, CurveLimit);
        curveDraft = moved.Points ?? points;

        int pitch = RollCurves.PitchReached(found.Note, curveDraft[found.Index].Value);
        if (pitch != heardCurvePitch)
        {
            heardCurvePitch = pitch;
            pitchesToHear = [pitch];
        }
    }

    /// <summary>
    /// The height the drag asks for: the point's old value plus the rows moved since the press, snapped. A point taken beside its middle keeps its
    /// value until the pointer has moved by half a step.
    /// </summary>
    private int DraggedWheel(RollCurveHit found, int own, double y)
    {
        bool toSemitones = modifiers.HasFlag(RollModifiers.Shift);
        double moved = RollCurves.WheelAt(View, found.Note, y) - RollCurves.WheelAt(View, found.Note, pressY);
        return RollCurves.SnapWheel(moved, toSemitones) == 0 ? own : RollCurves.SnapWheel(own + moved, toSemitones);
    }

    /// <summary>
    /// The tick, counted from the note's start, the pointer asks for: on the grid, and kept between the neighbours of the point. The first and the last
    /// point keep their tick, and so does a point dragged nearly straight up or down.
    /// </summary>
    private int DraggedTick(RollCurveHit found, IReadOnlyList<PitchWheelPoint> points, double x)
    {
        int own = points[found.Index].Tick;
        bool isEnd = found.Index == 0 || found.Index == points.Count - 1;
        if (isEnd || IsNearlyVertical(View.TickAt(x) - View.TickAt(pressX)))
        {
            return own;
        }

        int wanted = (int)(SnapTick(View.TickAt(x), roundToNearest: true) - found.Note.Start);
        int earliest = points[found.Index - 1].Tick + 1;
        int latest = points[found.Index + 1].Tick - 1;
        return earliest > latest ? own : Math.Clamp(wanted, earliest, latest);
    }

    private RollCurvePreview? CurvePreviewNow() =>
        dragKind == DragKind.CurvePoint && isDragging && curvePress is { } found ? new RollCurvePreview(found.Note.Item, curveDraft, found.Index) : null;

    private string CurveStatus() => curvePress is { } found ? RollCurves.PointLabel(found.Note, curveDraft[found.Index]) : "";

    private RollCurveEdit? CurveMoveResult()
    {
        if (curvePress is not { } found || curveDraft.SequenceEqual(found.Note.Curve!.Points))
        {
            return null;
        }

        var moved = curveDraft[found.Index];
        pitchesToHear = [RollCurves.PitchReached(found.Note, moved.Value)];
        return new RollCurveEdit(new RollCurvePointCommand(found.Note.Item, CurveEdit.Move, found.Index, moved.Tick, moved.Value, CurveLimit));
    }

    /// <summary>A double-click on a point, or a right-click on one, deletes it (FR-F10); the first and the last point stay, which the command says.</summary>
    private RollCurveEdit? CurveDeleteResult(bool needsDoubleClick)
    {
        if (curvePress is not { } found || (needsDoubleClick && pressClickCount != 2))
        {
            return null;
        }

        return new RollCurveEdit(new RollCurvePointCommand(found.Note.Item, CurveEdit.Delete, found.Index, 0, 0, CurveLimit));
    }

    /// <summary>
    /// A double-click or an Alt+click on a note adds a point where the pointer is in time (FR-F02), on the grid unless Alt is held. The point lies on the curve as it is
    /// (on the note's own pitch when it has none), so adding it does not change the sound; dragging it bends the note.
    /// </summary>
    private RollCurveEdit? CurveAddResult()
    {
        if (pressHit.Note is not { } note)
        {
            return null;
        }

        var points = note.Curve?.Points ?? [];
        int end = points.Count > 0 ? points[^1].Tick : note.SoundTicks;
        int tick = Math.Clamp((int)(SnapTick(anchorTick, roundToNearest: true) - note.Start), 1, Math.Max(1, end - 1));
        int wheel = RollCurves.ValueAt(points, tick);
        pitchesToHear = [RollCurves.PitchReached(note, wheel)];
        return new RollCurveEdit(new RollCurvePointCommand(note.Item, CurveEdit.Add, 0, tick, wheel, CurveLimit));
    }

    /// <summary>What the pointer shows over the roll with the Point tool: a move arrow and the point's label on a point, a pencil on a note (a double-click adds a point), Forbidden on a drum staff.</summary>
    private RollFeedback PointHover(RollHit hit, double x, double y)
    {
        var idle = RollFeedback.Idle(HoverPointer(hit));
        if (IsDrumStaff || modifiers.HasFlag(RollModifiers.Ctrl) || RollCurves.PointAt(Model, View, x, y) is not { } found)
        {
            return idle;
        }

        return idle with { Pointer = RollPointer.Move, Status = RollCurves.PointLabel(found.Note, found.Note.Curve!.Points[found.Index]) };
    }
}
