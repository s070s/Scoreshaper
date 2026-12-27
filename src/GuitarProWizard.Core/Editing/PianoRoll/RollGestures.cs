using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The mouse state machine of the piano roll, like <see cref="EditorMouse"/> but without any window: the App sets the context (model, view,
/// tool, track, grid), feeds Press, Move, Release and Cancel with pixel points of the roll area, shows <see cref="Feedback"/> after every
/// call and does <see cref="Finished"/> when it is set. A press becomes a drag after 4 pixels (BR-GE24); before that it is a click.
/// The first button pressed wins until it is released (BR-GL50), and the track of the press is kept to its end (BR-GL47), so a drag
/// goes on when the pointer leaves the window (BR-GL48): the App keeps the mouse captured and sends the points as they are.
/// </summary>
public sealed partial class RollGestures(RollModel model, RollViewport view)
{
    public const double DragThresholdPixels = 4;

    private const double VerticalLockPixels = 8;
    private const double EdgeScrollPixels = 16;
    private const double EraseSamplePixels = 2;
    private const int MaxFret = 24;

    private enum DragKind
    {
        None,
        Pan,
        Box,
        Erase,
        NewNote,
        Move,
        ResizeStart,
        ResizeEnd,
        Forbidden,
        Stamp,
        Paint,
        Cut,
        Brush,
        CurvePoint,
        Vibrato,
        Scrub,
    }

    private enum ClickKind
    {
        None,
        CtrlNote,
        Note,
        Empty,
        Menu,
        Stamp,
        Cut,
        Brush,
        CurvePoint,
        CurveAdd,
        CurveDelete,
    }

    private bool isPressed;
    private bool isDragging;
    private bool eraseImmediate;
    private RollButton pressedButton;
    private RollTool pressedTool;
    private bool pressedOnDrums;
    private RollDrumRows? pressedRows;
    private int pressedTrack;
    private int pressedStaff;
    private int pressedVoice;
    private double pressX;
    private double pressY;
    private double lastX;
    private double lastY;
    private RollHit pressHit = new(RollHitKind.Outside, 0, 0, null);
    private long anchorTick;
    private int anchorPitch;
    private int pressClickCount;
    private bool previousClickEdited;
    private bool lastClickEdited;
    private RollModifiers modifiers;
    private DragKind dragKind;
    private ClickKind clickKind;

    private (double X, double Y, double Width, double Height)? box;

    /// <summary>Where a box select began, as a tick and a pitch value (not pixels), so it stays on the music when the roll scrolls during the drag.</summary>
    private (double Tick, double Pitch) boxAnchor;
    private readonly List<RollNote> erased = [];
    /// <summary>The last point of the path of an erase, cut or brush drag, kept as <see cref="boxAnchor"/> is, so it stays on the music when the roll scrolls.</summary>
    private (double Tick, double Pitch) pathFrom;
    private List<RollNote> movingNotes = [];
    private long moveTicks;
    private int movePitch;
    private long draftStart;
    private int draftTicks;

    /// <summary>Where a resized note is written and how long it is written: on the grid when its sound is placed freely (FR-B03), else the same as its sound.</summary>
    private long draftWrittenStart;
    private int draftWrittenTicks;

    /// <summary>The notes the scrub (FR-C14) played last, so a note is played once and again only after the scrub left it.</summary>
    private List<RollNote> scrubbedNotes = [];
    private (double Dx, double Dy)? pan;
    private List<int> pitchesToHear = [];

    public RollModel Model { get; set; } = model;

    public RollViewport View { get; set; } = view;

    /// <summary>Added to the pitch the status text names, as the painters add it (written pitch of a transposing track).</summary>
    public int PitchLabelShift { get; set; }

    public RollTool Tool { get; set; } = RollTool.Pencil;

    public int TrackIndex { get; set; }

    public int StaffIndex { get; set; }

    public int VoiceIndex { get; set; }

    /// <summary>
    /// True on a drum staff (BR-GC13, BR-GC28): hits instead of notes, no chord stamp, no Scale lock. The hit rows come from <see cref="RollViewport.DrumRows"/>,
    /// which the App sets on the view together with this flag; without them a drum staff stays read-only.
    /// </summary>
    public bool IsDrumStaff { get; set; }

    public bool Snaps { get; set; } = true;

    /// <summary>Scale lock (FR-I03): the scale that new and moved notes snap to (GL39); null = off. Never used on a drum staff.</summary>
    public RollScale? ScaleLock { get; set; }

    /// <summary>The grid step in ticks, counted from the start of each bar.</summary>
    public int GridStepTicks { get; set; } = 960;

    /// <summary>True when the grid step is a triplet step: the edits then write a beat filled on that grid as a tuplet (BR-GB5).</summary>
    public GridTuplet TripletGrid { get; set; }

    /// <summary>The grid step before rounding to whole ticks (a 7:4 step is 137.14 ticks), for the snapping.</summary>
    private double ExactStepTicks => TripletGrid.ExactStepTicks(GridStepTicks);

    /// <summary>The length of a note the Pencil adds by a click: the Editor's current note length.</summary>
    public int PencilTicks { get; set; } = 960;

    /// <summary>The shortest note a drag makes: a 64th (FR-C19).</summary>
    public int MinimumTicks { get; set; } = 60;

    public IReadOnlySet<SelectedItem> Selection { get; set; } = new HashSet<SelectedItem>();

    public RollFeedback Feedback { get; private set; } = RollFeedback.Idle(RollPointer.Arrow);

    /// <summary>Set by the call that ended a gesture (Release), else null.</summary>
    public RollAction? Finished { get; private set; }

    /// <summary>True from a press to its release or cancel.</summary>
    public bool IsActive => isPressed;

    public void Press(double x, double y, RollButton button, RollModifiers modifiers, int clickCount)
    {
        Finished = null;
        if (isPressed)
        {
            // Right-click during a drag cancels it (BR-GE44); any other second press is ignored.
            if (button == RollButton.Right && isDragging)
            {
                Cancel();
            }
            return;
        }

        var hit = RollHitTest.At(Model, View, x, y);
        bool isInGrid = hit.Kind is RollHitKind.NoteBody or RollHitKind.NoteStartEdge or RollHitKind.NoteEndEdge or RollHitKind.Empty;
        if (button != RollButton.Middle && !isInGrid)
        {
            return;
        }

        StartPress(x, y, button, modifiers, clickCount, hit);
        ChooseGesture();
        UpdateDrag(x, y);
        Feedback = BuildFeedback(x, y);
    }

    /// <summary>
    /// The pitch of the new note a press here would draw (Pencil, double-click, Brush, Stamp), so the roll can change to the staff of that hand before the
    /// press (BR-GC21); null when the press draws nothing.
    /// </summary>
    public int? NewNotePitchAt(double x, double y, RollButton button, RollModifiers modifiers, int clickCount)
    {
        bool canDraw = !isPressed && !IsDrumStaff && button == RollButton.Left && !modifiers.HasFlag(RollModifiers.Ctrl);
        if (!canDraw)
        {
            return null;
        }

        var hit = RollHitTest.At(Model, View, x, y);
        return DrawsAt(hit, clickCount) ? ScaleLock?.Nearest(hit.Pitch) ?? hit.Pitch : null;
    }

    private bool DrawsAt(RollHit hit, int clickCount)
    {
        if (hit.Pitch < 0)
        {
            return false;
        }

        bool isOnNote = hit.Kind is RollHitKind.NoteBody or RollHitKind.NoteStartEdge or RollHitKind.NoteEndEdge;
        bool isEmpty = hit.Kind == RollHitKind.Empty;
        return Tool switch
        {
            RollTool.Brush or RollTool.Stamp => isOnNote || isEmpty,
            RollTool.Erase or RollTool.Cut => false,
            RollTool.Pencil => isEmpty,
            _ => isEmpty && clickCount == 2 && !lastClickEdited,
        };
    }

    public void Move(double x, double y, RollModifiers modifiers)
    {
        Finished = null;
        this.modifiers = modifiers;
        if (!isPressed)
        {
            stampCancelled = stampCancelled && x == lastX && y == lastY;
            ShowHover(x, y);
            return;
        }

        UpdateDrag(x, y);
        Feedback = BuildFeedback(x, y);
        lastX = x;
        lastY = y;
    }

    /// <summary>The button went up. <paramref name="releaseModifiers"/> are the keys held at that moment; null keeps those of the last press or move.</summary>
    public void Release(double x, double y, RollModifiers? releaseModifiers = null)
    {
        Finished = null;
        if (!isPressed)
        {
            return;
        }

        modifiers = releaseModifiers ?? modifiers;
        UpdateDrag(x, y);
        var panAtEnd = pan;
        bool wasClick = !isDragging;
        Finished = isDragging || eraseImmediate ? DragResult() : ClickResult();
        lastClickEdited = wasClick && Finished is RollEdit;
        var heard = pitchesToHear;
        EndPress();
        ShowHover(x, y);
        Feedback = Feedback with { PitchesToHear = heard, Pan = panAtEnd, HeardTick = View.TickAt(x) };
    }

    /// <summary>The place in the song under the mouse, as it was last seen.</summary>
    public long PointerTick => View.TickAt(lastX);

    /// <summary>Esc, a right-click during a drag, or the window losing focus (BR-GE44, BR-GL49): nothing is done.</summary>
    public void Cancel()
    {
        Finished = null;
        EndPress();
        ShowHover(lastX, lastY);
    }

    // ----- Press -----

    private void StartPress(double x, double y, RollButton button, RollModifiers pressModifiers, int clickCount, RollHit hit)
    {
        isPressed = true;
        isDragging = false;
        eraseImmediate = false;
        pressedButton = button;
        pressedTool = Tool;
        pressedOnDrums = IsDrumStaff;
        pressedRows = IsDrumStaff ? View.DrumRows : null;
        pressedTrack = TrackIndex;
        pressedStaff = StaffIndex;
        pressedVoice = VoiceIndex;
        pressX = x;
        pressY = y;
        lastX = x;
        lastY = y;
        pressHit = hit;
        boxAnchor = TickAndPitchAt(x, y);
        anchorTick = hit.Tick;
        anchorPitch = hit.Pitch;
        pressClickCount = clickCount;
        previousClickEdited = lastClickEdited;
        modifiers = pressModifiers;
        dragKind = DragKind.None;
        clickKind = ClickKind.None;
        box = null;
        erased.Clear();
        movingNotes = [];
        moveTicks = 0;
        movePitch = 0;
        scrubbedNotes = [];
        pan = null;
        pitchesToHear = [];
    }

    private void ChooseGesture()
    {
        if (pressedButton == RollButton.Middle)
        {
            dragKind = DragKind.Pan;
            return;
        }

        if (pressedButton == RollButton.Right)
        {
            if (modifiers.HasFlag(RollModifiers.Alt))
            {
                // Scrub (FR-C14): it plays from the first press, so it counts as a drag at once, and it never opens the menu.
                dragKind = DragKind.Scrub;
                isDragging = true;
                return;
            }

            if (StartPointDelete())
            {
                return;
            }

            dragKind = DragKind.Erase;
            clickKind = ClickKind.Menu;
            pathFrom = boxAnchor;
            return;
        }

        // The Cut tool comes before the Ctrl check: Ctrl on its release means "delete the part after the cut" (FR-B10), not a box select.
        if (pressedTool == RollTool.Cut)
        {
            StartCut();
            return;
        }

        if (modifiers.HasFlag(RollModifiers.Ctrl))
        {
            dragKind = DragKind.Box;
            clickKind = pressHit.Note is null ? ClickKind.None : ClickKind.CtrlNote;
            return;
        }

        if (pressedTool == RollTool.Erase)
        {
            dragKind = DragKind.Erase;
            eraseImmediate = true;
            pathFrom = boxAnchor;
            return;
        }

        if (pressedTool == RollTool.Stamp)
        {
            dragKind = pressedOnDrums || pressHit.Pitch < 0 ? DragKind.Forbidden : DragKind.Stamp;
            clickKind = ClickKind.Stamp;
            return;
        }

        if (pressedTool == RollTool.Brush)
        {
            StartBrush();
            return;
        }

        if (pressedTool == RollTool.Point)
        {
            StartPoint();
            return;
        }

        ChooseForPencilOrSelect();
    }

    private void ChooseForPencilOrSelect()
    {
        if (pressedTool == RollTool.Select && StartVibrato())
        {
            return;
        }

        var note = pressHit.Note;
        clickKind = note is null ? ClickKind.Empty : ClickKind.Note;
        if (note is null)
        {
            dragKind = pressedTool is RollTool.Select or RollTool.Point ? DragKind.Box : EmptySpaceDragWithPencil();
            return;
        }

        if (pressedOnDrums && pressedRows is null)
        {
            dragKind = DragKind.Forbidden;
            return;
        }

        dragKind = DragKind.Move;
        if (pressedTool == RollTool.Pencil && pressHit.Kind == RollHitKind.NoteStartEdge)
        {
            dragKind = DragKind.ResizeStart;
        }
        if (pressedTool == RollTool.Pencil && pressHit.Kind == RollHitKind.NoteEndEdge)
        {
            dragKind = DragKind.ResizeEnd;
        }
        if (dragKind == DragKind.Move)
        {
            movingNotes = NotesToMove(note);
        }
    }

    /// <summary>The pressed note, or every selected note of the edited voice when the pressed note is selected (FR-C01).</summary>
    private List<RollNote> NotesToMove(RollNote pressed)
    {
        if (!Selection.Contains(pressed.Item))
        {
            return [pressed];
        }

        return Selection.Select(Model.Find).OfType<RollNote>().Where(note => !note.IsFaint).Distinct().ToList();
    }

    // ----- Drag -----

    private void EndPress()
    {
        pressedRows = null;
        paintTicks = [];
        cutPlaces.Clear();
        brushCells.Clear();
        curvePress = null;
        curveDraft = [];
        isPressed = false;
        isDragging = false;
        eraseImmediate = false;
        dragKind = DragKind.None;
        clickKind = ClickKind.None;
        box = null;
        erased.Clear();
        movingNotes = [];
        pan = null;
        pitchesToHear = [];
    }

    private void UpdateDrag(double x, double y)
    {
        pan = null;
        pitchesToHear = [];
        if (dragKind == DragKind.Pan)
        {
            pan = (lastX - x, lastY - y);
            return;
        }

        isDragging = isDragging || Math.Abs(x - pressX) >= DragThresholdPixels || Math.Abs(y - pressY) >= DragThresholdPixels;
        if (!isDragging && !eraseImmediate)
        {
            return;
        }

        switch (dragKind)
        {
            case DragKind.Box:
                box = BoxTo(x, y);
                break;
            case DragKind.Erase:
                MarkErased(x, y);
                break;
            case DragKind.NewNote:
                UpdateNewNote(x);
                break;
            case DragKind.Paint:
                UpdatePaint(x);
                break;
            case DragKind.Cut:
                MarkCuts(x, y);
                break;
            case DragKind.Brush:
                PaintAlong(x, y);
                break;
            case DragKind.CurvePoint:
                UpdateCurveDrag(x, y);
                break;
            case DragKind.Vibrato:
                UpdateVibratoDrag(y);
                break;
            case DragKind.Scrub:
                UpdateScrub(x);
                break;
            case DragKind.Move:
                UpdateMove(x, y);
                break;
            case DragKind.ResizeStart:
            case DragKind.ResizeEnd:
                UpdateResize(x);
                break;
        }
    }

    /// <summary>
    /// The exact tick and pitch value under a point of the roll (the view's own maths, without rounding). The value is the view's vertical axis: a pitch, or with
    /// folded rows (FR-I10) or drum rows the number of the row, so the box keeps its place on the rows it was drawn over when the view scrolls.
    /// </summary>
    private (double Tick, double Pitch) TickAndPitchAt(double x, double y) =>
        (View.ScrollTick + ((x - RollViewport.KeyColumnWidth) / View.PixelsPerTick), View.TopPitch - ((y - RollViewport.RulerHeight) / View.RowHeight));

    /// <summary>A point kept by <see cref="TickAndPitchAt"/>, in the pixels of the view as it is now.</summary>
    private (double X, double Y) PointOf((double Tick, double Pitch) place) =>
        (RollViewport.KeyColumnWidth + ((place.Tick - View.ScrollTick) * View.PixelsPerTick), RollViewport.RulerHeight + ((View.TopPitch - place.Pitch) * View.RowHeight));

    /// <summary>The point held inside the note grid, so Erase and Cut go on over the notes while the pointer is outside it and the roll scrolls.</summary>
    private (double X, double Y) HeldInGrid(double x, double y) =>
        (Math.Clamp(x, RollViewport.KeyColumnWidth, Math.Max(RollViewport.KeyColumnWidth, View.Width - 1)),
            Math.Clamp(y, RollViewport.RulerHeight, Math.Max(RollViewport.RulerHeight, View.LaneTop - 1)));

    /// <summary>The box from its anchor, turned into pixels with the view as it is now, to the pointer.</summary>
    private (double X, double Y, double Width, double Height) BoxTo(double x, double y)
    {
        var (anchorX, anchorY) = PointOf(boxAnchor);
        return (Math.Min(anchorX, x), Math.Min(anchorY, y), Math.Abs(x - anchorX), Math.Abs(y - anchorY));
    }

    /// <summary>The notes under the pointer's moment are played when they change (FR-C14): every note of the voice that sounds at that tick, once each time the scrub enters them.</summary>
    private void UpdateScrub(double x)
    {
        long tick = View.TickAt(x);
        var sounding = Model.NotesIn(tick, tick + 1, 0, RollViewport.MaxPitch).Where(note => !note.IsFaint).OrderBy(note => note.Pitch).ToList();
        if (sounding.SequenceEqual(scrubbedNotes))
        {
            return;
        }

        scrubbedNotes = sounding;
        pitchesToHear = [.. sounding.Select(note => note.Pitch).Distinct()];
    }

    private void UpdateNewNote(double x)
    {
        draftStart = SnapTick(anchorTick, roundToNearest: false);
        long end = SnapTick(View.TickAt(x), roundToNearest: true, allowsPastEnd: !IsDrumStaff);
        // A click that shook has no length of its own: no other grid line was reached or, placed freely, the mouse hardly went sideways.
        bool isShakyClick = SnapsNow ? end == draftStart : !HasMovedSideways(x);
        draftTicks = isShakyClick ? NewNoteTicks : (int)Math.Max(MinimumTicks, end - draftStart);
    }

    private bool HasMovedSideways(double x) => Math.Abs(x - pressX) >= DragThresholdPixels;

    private void UpdateMove(double x, double y)
    {
        long wantedTicks = SnappedMoveTicks(View.TickAt(x) - anchorTick);
        moveTicks = RollKeyEdits.NotBeforeSong(movingNotes, wantedTicks);

        int newMovePitch = pressedRows is { } rows ? RowsMoved(rows, y) : PitchesMoved(y);
        if (newMovePitch != movePitch && pressHit.Note is { } anchor)
        {
            pitchesToHear = [MovedPitch(anchor, newMovePitch)];
        }
        movePitch = newMovePitch;
    }

    private int PitchesMoved(double y)
    {
        int pointed = Math.Clamp(View.PitchAt(y), 0, RollViewport.MaxPitch);
        // On the row of the press it is a move in time only, also when the grabbed note is outside the locked scale.
        if (pointed == anchorPitch)
        {
            return 0;
        }

        int wantedPitch = Locked(pointed) - anchorPitch;
        // The range is counted from the sounding notes: a muted note keeps its place.
        var sounding = movingNotes.Where(note => !note.IsMuted).ToList();
        if (sounding.Count == 0)
        {
            return 0;
        }

        int lowest = sounding.Min(note => note.Pitch);
        int highest = sounding.Max(note => note.Pitch);
        return Math.Clamp(wantedPitch, -lowest, RollViewport.MaxPitch - highest);
    }

    /// <summary>
    /// A nearly vertical drag keeps the start (FR-C02); else the move is a whole number of grid steps, so a note keeps its place inside the grid; a tuplet note goes to the nearest grid line.
    /// With Alt the note goes to the exact spot of the mouse (FR-C04): no vertical lock and no grid. Hits on drum rows always snap (BR-GC15).
    /// </summary>
    private long SnappedMoveTicks(long rawTicks)
    {
        if (modifiers.HasFlag(RollModifiers.Alt) && pressedRows is null)
        {
            return rawTicks;
        }

        if (IsNearlyVertical(rawTicks))
        {
            return 0;
        }

        if (!SnapsNow)
        {
            return rawTicks;
        }

        if (pressHit.Note is { InTuplet: true } grabbed)
        {
            // A move by whole beats goes as it is, so a whole tuplet group that is moved stays that group.
            long steps = RollGrid.SnapDelta(rawTicks, ExactStepTicks);
            if (steps != 0 && steps % Model.Time.BeatTicks(Model.Time.BarAt(grabbed.WrittenStart)) == 0)
            {
                return steps;
            }

            // A tuplet note follows the grid it is moved on: it lands on the grid (steps counted from its bar), so a triplet moved on a straight grid becomes straight.
            return RollGrid.Snap(Model.Time, Math.Max(0, grabbed.WrittenStart + rawTicks), ExactStepTicks, allowsPastEnd: true) - grabbed.WrittenStart;
        }

        return RollGrid.SnapDelta(rawTicks, ExactStepTicks);
    }

    /// <summary>True when a drag of so many ticks has gone too little sideways to move anything in time.</summary>
    private bool IsNearlyVertical(double movedTicks)
    {
        double stepPixels = Math.Max(GridStepTicks, 0) * View.PixelsPerTick;
        double lockPixels = Math.Max(VerticalLockPixels, stepPixels / 4);
        return Math.Abs(movedTicks) * View.PixelsPerTick < lockPixels;
    }

    private void UpdateResize(double x)
    {
        var note = pressHit.Note!;
        if (!HasMovedSideways(x))
        {
            // A shaky click on an edge: the note stays as it is, so the release only selects it.
            (draftStart, draftTicks, draftWrittenStart, draftWrittenTicks) = (note.Start, note.SoundTicks, note.WrittenStart, note.WrittenTicks);
            return;
        }

        long pointerTick = SnapTick(View.TickAt(x), roundToNearest: true);
        // A tuplet note follows the grid it is resized on: its start and end go to that grid too (a triplet resized on a straight grid becomes straight).
        bool followsGrid = note.InTuplet && SnapsNow;
        long noteStart = followsGrid ? SnapTick(note.Start, roundToNearest: true) : note.Start;
        long noteEnd = followsGrid ? SnapTick(note.Start + note.SoundTicks, roundToNearest: true) : note.Start + note.SoundTicks;
        if (dragKind == DragKind.ResizeEnd)
        {
            draftStart = noteStart;
            draftTicks = (int)Math.Max(MinimumTicks, pointerTick - noteStart);
        }
        else
        {
            long end = noteEnd;
            draftStart = Math.Max(0, Math.Min(pointerTick, end - MinimumTicks));
            draftTicks = (int)Math.Max(MinimumTicks, end - draftStart);
        }

        SetDraftWritten(note, pointerTick);
    }

    /// <summary>
    /// Where the resized note is written. On the grid the dragged edge is written on its line and the other stays where it was written. Placed freely (Alt, FR-B03) the sound is exact and the written note
    /// is the nearest grid place, so the exact length is kept as a MIDI value and a Guitar Pro save rounds it.
    /// </summary>
    private void SetDraftWritten(RollNote note, long pointerTick)
    {
        if (SnapsNow)
        {
            // A start that moved is on a grid line, and so is a dragged end; a tuplet note has both its edges on the grid.
            draftWrittenStart = draftStart == note.Start ? note.WrittenStart : draftStart;
            bool hasGridEnd = dragKind == DragKind.ResizeEnd || note.InTuplet;
            long snappedEnd = hasGridEnd ? draftStart + draftTicks : note.WrittenStart + note.WrittenTicks;
            draftWrittenTicks = (int)Math.Max(MinimumTicks, snappedEnd - draftWrittenStart);
            return;
        }

        long writtenPointer = GridTick(pointerTick);
        if (dragKind == DragKind.ResizeEnd)
        {
            draftWrittenStart = note.WrittenStart;
            draftWrittenTicks = (int)Math.Max(MinimumTicks, writtenPointer - note.WrittenStart);
            return;
        }

        long writtenEnd = note.WrittenStart + note.WrittenTicks;
        draftWrittenStart = Math.Max(0, Math.Min(writtenPointer, writtenEnd - MinimumTicks));
        draftWrittenTicks = (int)Math.Max(MinimumTicks, writtenEnd - draftWrittenStart);
    }

    private void MarkErased(double x, double y)
    {
        var (fromX, fromY) = PointOf(pathFrom);
        (x, y) = HeldInGrid(x, y);
        double distance = Math.Sqrt(Math.Pow(x - fromX, 2) + Math.Pow(y - fromY, 2));
        int samples = (int)Math.Ceiling(distance / EraseSamplePixels);
        for (int sample = 0; sample <= samples; sample++)
        {
            double part = samples == 0 ? 1 : sample / (double)samples;
            var hit = RollHitTest.At(Model, View, fromX + ((x - fromX) * part), fromY + ((y - fromY) * part));
            if (hit.Note is not null && !erased.Contains(hit.Note))
            {
                erased.Add(hit.Note);
            }
        }

        pathFrom = TickAndPitchAt(x, y);
    }

    // ----- Feedback -----

    private void ShowHover(double x, double y)
    {
        lastX = x;
        lastY = y;
        var hit = RollHitTest.At(Model, View, x, y);
        Feedback = Tool switch
        {
            RollTool.Stamp => StampHover(hit),
            RollTool.Point => PointHover(hit, x, y),
            RollTool.Cut => RollFeedback.Idle(HoverPointer(hit)) with { Status = CutHintAt(x, y) },
            _ => RollFeedback.Idle(HoverPointer(hit)),
        };
    }

    private RollPointer HoverPointer(RollHit hit)
    {
        bool isInGrid = hit.Kind is RollHitKind.NoteBody or RollHitKind.NoteStartEdge or RollHitKind.NoteEndEdge or RollHitKind.Empty;
        // Ctrl is a box select with every tool but Cut, where it chooses the half to delete.
        if (!isInGrid || (modifiers.HasFlag(RollModifiers.Ctrl) && Tool != RollTool.Cut))
        {
            return RollPointer.Arrow;
        }

        bool onNote = hit.Note is not null;
        return Tool switch
        {
            RollTool.Erase => RollPointer.Erase,
            RollTool.Cut when IsDrumStaff => RollPointer.Forbidden,
            RollTool.Cut => RollPointer.Cut,
            // Below the lowest row there is no note to draw.
            RollTool.Pencil or RollTool.Brush or RollTool.Stamp when hit.Pitch < 0 => RollPointer.Forbidden,
            RollTool.Brush when IsDrumStaff => RollPointer.Forbidden,
            RollTool.Brush => RollPointer.Brush,
            RollTool.Stamp when IsDrumStaff => RollPointer.Forbidden,
            RollTool.Pencil when IsDrumStaff && (View.DrumRows is null || hit.Pitch < 0) => RollPointer.Forbidden,
            RollTool.Stamp => RollPointer.Pencil,
            RollTool.Point when IsDrumStaff => RollPointer.Forbidden,
            RollTool.Point => onNote ? RollPointer.Pencil : RollPointer.Arrow,
            RollTool.Pencil when hit.Kind is RollHitKind.NoteStartEdge or RollHitKind.NoteEndEdge => RollPointer.ResizeLeftRight,
            RollTool.Pencil => onNote ? RollPointer.Move : RollPointer.Pencil,
            _ => onNote && (!IsDrumStaff || View.DrumRows is not null) ? RollPointer.Move : RollPointer.Arrow,
        };
    }

    private RollFeedback BuildFeedback(double x, double y)
    {
        bool active = isDragging || eraseImmediate;
        var ghosts = active ? Ghosts() : [];
        var shownBox = active && dragKind == DragKind.Box ? box : null;
        string status = active ? Status() : "";
        bool wantsAutoScroll = isDragging && dragKind != DragKind.Pan && IsNearEdge(x, y);
        long heardTick = ghosts.Count > 0 ? ghosts.Min(ghost => ghost.Start) : View.TickAt(x);
        return new RollFeedback(ghosts, shownBox, DragPointer(), status, pitchesToHear, pan, wantsAutoScroll, CurvePreviewNow()) { HeardTick = heardTick };
    }

    private RollPointer DragPointer() => dragKind switch
    {
        DragKind.Pan => RollPointer.Pan,
        DragKind.Erase => RollPointer.Erase,
        DragKind.Cut => RollPointer.Cut,
        DragKind.Brush => RollPointer.Brush,
        DragKind.CurvePoint or DragKind.Vibrato => RollPointer.Move,
        DragKind.NewNote => RollPointer.Pencil,
        DragKind.Move => modifiers.HasFlag(RollModifiers.Shift) && isDragging ? RollPointer.Copy : RollPointer.Move,
        DragKind.ResizeStart or DragKind.ResizeEnd => RollPointer.ResizeLeftRight,
        DragKind.Forbidden => RollPointer.Forbidden,
        _ => RollPointer.Arrow,
    };

    private List<RollGhost> Ghosts()
    {
        var note = pressHit.Note;
        return dragKind switch
        {
            DragKind.NewNote => [new RollGhost(draftStart, draftTicks, Locked(anchorPitch), false)],
            DragKind.Paint => paintTicks.Select(tick => new RollGhost(tick, DrumHitTicks, anchorPitch, false, IsHit: true)).ToList(),
            DragKind.Move => movingNotes.Select(moving => new RollGhost(moving.Start + moveTicks, moving.SoundTicks, MovedPitch(moving, movePitch), false, pressedRows is not null)).ToList(),
            DragKind.ResizeStart or DragKind.ResizeEnd when note is not null => [new RollGhost(draftStart, draftTicks, note.Pitch, false)],
            DragKind.Erase => erased.Select(marked => new RollGhost(marked.Start, marked.SoundTicks, marked.Pitch, true, pressedRows is not null)).ToList(),
            DragKind.Cut => CutGhosts(),
            DragKind.Brush => brushCells.Select(cell => new RollGhost(cell.Tick, cell.Ticks, cell.Pitch, false)).ToList(),
            _ => [],
        };
    }

    /// <summary>The target pitch name and bar.beat while dragging (BR-GE26).</summary>
    private string Status()
    {
        var note = pressHit.Note;
        return dragKind switch
        {
            DragKind.NewNote => StatusText(Locked(anchorPitch), draftStart),
            DragKind.Paint when paintTicks.Count > 0 => StatusText(anchorPitch, paintTicks[0]),
            DragKind.Move when note is not null => StatusText(MovedPitch(note, movePitch), note.Start + moveTicks),
            DragKind.ResizeStart when note is not null => StatusText(note.Pitch, draftStart),
            DragKind.ResizeEnd when note is not null => StatusText(note.Pitch, draftStart + draftTicks),
            DragKind.Erase when erased.Count > 0 => $"Erase {erased.Count} note" + (erased.Count == 1 ? "" : "s"),
            DragKind.Cut when CutsNow().Count > 0 => $"Cut {RollOperationSupport.Plural(CutsNow().Count, "note")}",
            DragKind.Brush when brushCells.Count > 0 => StatusText(brushCells[^1].Pitch, brushCells[^1].Tick),
            DragKind.CurvePoint => CurveStatus(),
            DragKind.Vibrato => VibratoStatus(),
            _ => "",
        };
    }

    private string StatusText(int pitch, long tick) =>
        $"{(pressedRows is null ? NoteNames.ToName(pitch + PitchLabelShift) : pressedRows.RowOf(pitch)?.Name ?? RollDrumRows.NameOf(pitch))} {Model.Time.BarBeatText(tick)}";

    /// <summary>True when the pointer is within a few pixels of an edge of the grid, or beyond it (BR-GE25).</summary>
    private bool IsNearEdge(double x, double y) =>
        x < RollViewport.KeyColumnWidth + EdgeScrollPixels
        || x > View.Width - EdgeScrollPixels
        || y < RollViewport.RulerHeight + EdgeScrollPixels
        || y > View.LaneTop - EdgeScrollPixels;
}
