using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The mouse and the tool bar of the piano roll: the view passes the mouse to a <see cref="RollGestures"/> (which holds every rule), this part shows
/// what it answers (faint notes, the box, the pointer, the status line, scrolling at the edges), hands a finished gesture to the Editor, and keeps the
/// tool, the snap switch and the grid step in the settings.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const int AutoScrollMilliseconds = 30;
    private const int StillScrollFactor = 6;
    private const double NoteRowInset = 1;
    private const double SmallestMarkWidth = 3;
    private const string GridStepMenuTitle = "Grid step";

    private readonly DispatcherTimer autoScrollTimer = new() { Interval = TimeSpan.FromMilliseconds(AutoScrollMilliseconds) };
    private RollGestures? gestures;
    private RollButton? gestureButton;
    private (double X, double Y) lastPoint;
    private RollModifiers lastModifiers;
    private readonly RollHeldTool held = new();
    private int? pressedNoteVelocity;

    /// <summary>The faint notes and erase marks of the drag now, in the roll's DIPs.</summary>
    [ObservableProperty]
    private IReadOnlyList<RollOverlayRect> ghostRects = [];

    /// <summary>The selection box of the drag now, or null.</summary>
    [ObservableProperty]
    private Rect? selectionBox;

    [ObservableProperty]
    private Cursor? pointerCursor = Cursors.Arrow;

    /// <summary>A right-click finished: the lines of the menu to show at the mouse.</summary>
    public event Action<IReadOnlyList<RollMenuLine>>? MenuRequested;

    // ----- Tool bar -----

    /// <summary>The tool now: the one held with its key (X for Erase), else the chosen one.</summary>
    public RollTool Tool => held.Tool ?? RollDrumMenu.ToolOn(editorSettings().RollTool, IsDrumTrack, IsFolded);

    public bool IsPencilTool
    {
        get => Tool == RollTool.Pencil;
        set => ChooseTool(RollTool.Pencil, value);
    }

    public bool IsSelectTool
    {
        get => Tool == RollTool.Select;
        set => ChooseTool(RollTool.Select, value);
    }

    public bool IsEraseTool
    {
        get => Tool == RollTool.Erase;
        set => ChooseTool(RollTool.Erase, value);
    }

    public bool IsCutTool
    {
        get => Tool == RollTool.Cut;
        set => ChooseTool(RollTool.Cut, value);
    }

    public bool IsBrushTool
    {
        get => Tool == RollTool.Brush;
        set => ChooseTool(RollTool.Brush, value);
    }

    /// <summary>Cut and Brush work on pitched notes; a drum staff shows hits, so both buttons are off there (the pointer is Forbidden).</summary>
    public bool CanUseCutAndBrush => !IsDrumTrack;

    public string CutToolTip => EditorKeys.WithKey(IsDrumTrack ? "Cut: notes cannot be cut on a drum track." : "Cut: click a note to split it, drag across notes to slice them. Ctrl on release deletes the part after the cut, Shift the part before.", EditorAction.RollCut);

    public string BrushToolTip => EditorKeys.WithKey(IsDrumTrack ? "Brush: notes cannot be painted on a drum track." : "Brush: drag across rows to paint notes of the grid step.", EditorAction.RollBrush);

    public bool IsPointTool
    {
        get => Tool == RollTool.Point;
        set => ChooseTool(RollTool.Point, value);
    }

    private const string PointNeedsAllRows = "Switch Fold off to edit bend points.";

    /// <summary>Point works on the pitch curves of pitched notes; a drum staff has none, and folded rows are not semitones, so its button is off there.</summary>
    public bool CanUsePoint => !IsDrumTrack && !IsFolded;

    public string PointToolTip => EditorKeys.WithKey(IsDrumTrack ? "Point: pitch curves cannot be edited on a drum track." : IsFolded ? PointNeedsAllRows : "Point: drag a point of a pitch curve to bend it; double-click a note to add a point, double-click a point to delete it.", EditorAction.RollPoint);

    public string SelectToolTip => EditorKeys.WithKey("Select: drag a box round notes to select them.", EditorAction.RollSelect);

    public string EraseToolTip => EditorKeys.WithKey("Erase: drag over notes to remove them. Hold the key to erase for a moment.", EditorAction.RollErase);

    public string PencilToolTip => EditorKeys.WithKey(IsDrumTrack ? "Pencil: click a drum row to add a hit or take it off, drag along a row to add a hit on every grid step, drag a hit to move it." : "Pencil: click to add a note, drag to add a longer one, drag a note to move it, drag its ends to resize it.", EditorAction.RollPencil);

    public bool SnapsToGrid
    {
        get => editorSettings().RollSnaps;
        set
        {
            editorSettings().RollSnaps = value;
            saveSettings();
            OnPropertyChanged();
        }
    }

    /// <summary>The note values of the grid picker: the straight and dotted steps (the tuplet is chosen next to it).</summary>
    public IReadOnlyList<RollGridStep> GridValues { get; } = [.. RollGrid.Steps.Where(step => step.Tuplet.IsNone)];

    /// <summary>The tuplets of the picker; any other n:m can be typed in.</summary>
    public IReadOnlyList<string> GridTuplets { get; } = [new GridTuplet().Text, "3:2", "5:4", "6:4", "7:4"];

    /// <summary>The note value of the grid step: a 1/8 for "1/8", "1/8 triplet" and "1/8 5:4".</summary>
    public RollGridStep? GridValue
    {
        get => GridValues.FirstOrDefault(step => step.Ticks == GridStep.ValueTicks && step.IsDotted == GridStep.IsDotted);
        set
        {
            if (value is not null)
            {
                GridStep = RollGrid.WithTuplet(value, GridStep.Tuplet);
            }
        }
    }

    /// <summary>The tuplet of the grid step as "3:2", or "none". The box hands over a finished text; one the grid cannot use changes nothing and is explained.</summary>
    public string GridTupletText
    {
        get => GridStep.Tuplet.Text;
        set
        {
            string problem = GridTuplet.Problem(value);
            if (problem.Length > 0)
            {
                StatusText = problem;
                return;
            }

            // "none" is no ratio and has no problem: it is the default, no tuplet.
            GridStep = RollGrid.WithTuplet(GridValue ?? GridStep, GridTuplet.TryParse(value, out var tuplet) ? tuplet : default);
        }
    }

    /// <summary>The grid step: where notes snap to and which lines the roll draws.</summary>
    public RollGridStep GridStep
    {
        get => RollChoices.GridStepNamed(editorSettings().RollGridStep);
        set
        {
            if (value is null)
            {
                return;
            }

            editorSettings().RollGridStep = value.Name;
            saveSettings();
            ShareGridWithEditor();
            OnPropertyChanged();
            OnPropertyChanged(nameof(GridValue));
            OnPropertyChanged(nameof(GridTupletText));
            needsPaint = true;
            Update();
        }
    }

    /// <summary>True when the roll shows its track as drum rows: a drum track, or a track on MIDI channel 10 (BR-GC28). Asked of the song, also while the roll is hidden.</summary>
    private bool IsDrumTrack => screen is not null && RollShown.IsDrumTrack(screen.Score, ModelTrack, StaffIndex);

    /// <summary>True from a press to the end of its drag; the keys then cancel it or play.</summary>
    public bool IsGestureActive => gestures?.IsActive == true || rulerDrag.IsActive || IsLaneActive || IsExtrasActive;

    private void ChooseTool(RollTool tool, bool isOn)
    {
        if (isOn)
        {
            stampWheel.Reset();
            held.Release();
            editorSettings().RollTool = tool;
            saveSettings();
            // Point is no use with the points hidden.
            View.ShowCurvePoints |= tool == RollTool.Point;
        }

        NotifyToolChanged();
    }

    private void NotifyToolChanged()
    {
        OnPropertyChanged(nameof(IsPencilTool));
        OnPropertyChanged(nameof(IsSelectTool));
        OnPropertyChanged(nameof(IsEraseTool));
        OnPropertyChanged(nameof(IsPointTool));
        OnPropertyChanged(nameof(IsStampTool));
        OnPropertyChanged(nameof(IsCutTool));
        OnPropertyChanged(nameof(IsBrushTool));
        // The repeat button depends on the tool.
        needsPaint = true;
        Repaint();
    }

    // ----- Mouse -----

    /// <summary>A mouse button went down at the point (the roll's DIPs). True when a gesture is under way, so the view keeps the mouse captured.</summary>
    public bool MouseDown(double x, double y, RollButton button, RollModifiers modifiers, int clickCount)
    {
        if (Model is null || screen is null)
        {
            return false;
        }

        if (rulerDrag.IsActive || IsLaneActive || IsExtrasActive)
        {
            return PressDuringOtherDrag(button);
        }

        // A change made before the press is read now, so only a change made after it ends the drag that the press starts.
        if (!IsGestureActive)
        {
            ReadModel();
        }

        if (!IsGestureActive && IsOnRuler(x, y))
        {
            lastPoint = (x, y);
            lastModifiers = modifiers;
            return RulerMouseDown(x, y, button, clickCount);
        }

        lastPoint = (x, y);
        lastModifiers = modifiers;
        if (!IsGestureActive && button == RollButton.Left && StartBoxDrag(x, y))
        {
            return true;
        }

        if (!IsGestureActive && PickPitchAt(x, y, button, modifiers, clickCount))
        {
            // A single Ctrl+click is heard as a plain click is; the second click of a double-click was heard already.
            if (clickCount == 1)
            {
                HearKeyAt(x, y, button);
            }

            return false;
        }

        if (!IsGestureActive && HearKeyAt(x, y, button))
        {
            return false;
        }

        if (!IsGestureActive && LaneMouseDown(RollHitTest.At(Model, View, x, y), x, y, button, modifiers))
        {
            gestureButton = button;
            return true;
        }

        if (!IsGestureActive && SwitchToFaintTrack(x, y, button, modifiers))
        {
            return false;
        }

        if (!IsGestureActive)
        {
            SwitchToStaffOfNewNote(x, y, button, modifiers, clickCount);
            // The change to the staff of the hand is read before the gesture starts too.
            ReadModel();
        }

        var roll = ReadyGestures();
        if (!roll.IsActive)
        {
            roll.Selection = SelectedNotes();
            gestureButton = button;
            var pressedNote = RollHitTest.At(Model, View, x, y).Note;
            pressedNoteVelocity = pressedNote?.Velocity;
            RememberLoudness(pressedNote is { IsFaint: false } ? pressedNote.Item : null);
        }

        roll.Press(x, y, button, modifiers, clickCount);
        if (!roll.IsActive)
        {
            gestureButton = null;
        }

        ShowFeedback(roll.Feedback);
        return roll.IsActive;
    }

    /// <summary>
    /// A plain left click of the Select tool on a faint note makes its track active (FR-S06), or changes to its staff of the same track: no edit, no undo step.
    /// The drawing tools keep their own click, so drawing over faint notes still draws. True when the click was used for the switch.
    /// </summary>
    private bool SwitchToFaintTrack(double x, double y, RollButton button, RollModifiers modifiers)
    {
        if (button != RollButton.Left || modifiers != RollModifiers.None || Tool != RollTool.Select || sync is null)
        {
            return false;
        }

        var faintNote = RollHitTest.OtherTrackNoteAt(Model!, sync.OtherTracks, View, x, y);
        if (faintNote is null)
        {
            return false;
        }

        if (sync.ChangeToStaffOf(faintNote))
        {
            host.ShowCursorFromRoll();
        }
        else
        {
            keptView = new RollKeptView(ModelTrack, IsDrumTrack, faintNote.Pitch);
            host.ActivateTrackFromRoll(faintNote.Position.Track);
        }

        return true;
    }

    /// <summary>A press that draws a new note on a piano with two staves changes to the staff of its hand first (BR-GC21).</summary>
    private void SwitchToStaffOfNewNote(double x, double y, RollButton button, RollModifiers modifiers, int clickCount)
    {
        if (ReadyGestures().NewNotePitchAt(x, y, button, modifiers, clickCount) is { } pitch)
        {
            ChangeToStaffOfHand(pitch, View.TickAt(x));
        }
    }

    private void ChangeToStaffOfHand(int pitch, long tick)
    {
        if (sync?.ChangeToStaffOfHand(pitch, tick) == true)
        {
            host.ShowCursorFromRoll();
        }
    }

    /// <summary>The mouse moved: with a gesture under way it drags, else it only shows the pointer and the pitch and bar.beat under it.</summary>
    public void MouseMove(double x, double y, RollModifiers modifiers)
    {
        if (Model is null || screen is null)
        {
            return;
        }

        lastPoint = (x, y);
        lastModifiers = modifiers;
        if (IsExtrasActive || rulerDrag.IsActive)
        {
            MoveOtherDrag(x, y, modifiers);
            ScrollWhileAtAnEdge();
            return;
        }

        if (gestures?.IsActive != true && IsOnRuler(x, y))
        {
            RulerMouseMove(x, y, modifiers);
            HoverAt(x, y);
            return;
        }

        if (gestures?.IsActive != true && LaneMouseMove(RollHitTest.At(Model, View, x, y), x, y, modifiers))
        {
            if (laneGestures?.IsActive == true)
            {
                ScrollWhileAtAnEdge();
            }

            return;
        }

        if (gestures?.IsActive != true && ExtrasHoverCursor(x, y) is { } extrasCursor)
        {
            PointerCursor = extrasCursor;
            return;
        }

        var roll = ReadyGestures();
        if (roll.IsActive)
        {
            PerfLog.Time(PerfLog.RollKind, "Roll drag move", () => MoveGesture(roll, x, y, modifiers));
        }
        else
        {
            MoveGesture(roll, x, y, modifiers);
        }

        if (!roll.IsActive)
        {
            HoverAt(x, y);
        }
    }

    private void MoveGesture(RollGestures roll, double x, double y, RollModifiers modifiers)
    {
        roll.Move(x, y, modifiers);
        ShowFeedback(roll.Feedback);
    }

    /// <summary>Ctrl, Shift or Alt went down or up during a drag: the last move is made again with them, so the marks show what a release would do.</summary>
    public void RepeatLastMove(RollModifiers modifiers)
    {
        if (IsGestureActive)
        {
            MouseMove(lastPoint.X, lastPoint.Y, modifiers);
        }
    }

    /// <summary>A mouse button went up, with the keys held at that moment. Only the button that started the gesture ends it (BR-GL50).</summary>
    public void MouseUp(double x, double y, RollButton button, RollModifiers modifiers)
    {
        bool hasNewKeys = modifiers != lastModifiers;
        lastModifiers = modifiers;
        if (IsExtrasActive)
        {
            if (button == RollButton.Left)
            {
                // The handles keep what the last move made, so it is made again when the keys changed since.
                if (hasNewKeys)
                {
                    ExtrasMouseMove(x, y);
                }

                ExtrasMouseUp();
            }

            return;
        }

        if (rulerDrag.IsActive)
        {
            if (button == RollButton.Left)
            {
                RulerMouseUp(x);
            }

            return;
        }

        if (IsLaneActive && gestureButton == button)
        {
            gestureButton = null;
            LaneMouseUp(x, y, modifiers);
            return;
        }

        if (gestures is not { IsActive: true } roll || gestureButton != button)
        {
            return;
        }

        roll.Release(x, y, modifiers);
        var finished = roll.Finished;
        gestureButton = null;
        ShowFeedback(roll.Feedback);
        HoverAt(x, y);
        HandleFinished(finished);
    }

    /// <summary>
    /// A press while the box, the repeat button, the ruler, the lane or its splitter is dragged: the right button cancels the drag, any other is ignored.
    /// It never starts a second gesture beside the first one.
    /// </summary>
    private bool PressDuringOtherDrag(RollButton button)
    {
        if (button != RollButton.Right)
        {
            return true;
        }

        CancelGesture();
        return false;
    }

    /// <summary>Esc, Ctrl+Z, a right-click during the drag, or the window losing the mouse or the keyboard: nothing is done (BR-GE43, GE44, GL49).</summary>
    public void CancelGesture()
    {
        if (CancelExtrasDrag())
        {
            return;
        }

        if (rulerDrag.IsActive)
        {
            CancelRulerDrag();
            return;
        }

        if (CancelLaneDrag())
        {
            gestureButton = null;
            return;
        }

        if (gestures is not { IsActive: true } roll)
        {
            return;
        }

        roll.Cancel();
        gestureButton = null;
        ShowFeedback(roll.Feedback);
        HoverAt(lastPoint.X, lastPoint.Y);
    }

    /// <summary>A key of the Editor pressed during a drag (Space plays and the drag goes on, BR-GE20).</summary>
    public bool PressEditorKey(string keyName, bool ctrl, bool shift) => host.PressKey(keyName, ctrl, shift, alt: false);

    /// <summary>A key of the Editor passed on by the roll (<see cref="RollEditorKeys"/>): after a move in the song the roll follows the cursor.</summary>
    public bool PressEditorKey(EditorAction action, string keyName, bool ctrl, bool shift, bool alt)
    {
        bool isUsed = false;
        void Press() => isUsed = host.PressKey(keyName, ctrl, shift, alt);
        if (RollEditorKeys.ChangesLength(action) && SelectedNotes().Count > 1)
        {
            host.SayEditedNotes(Press, () => [.. SelectedNotes()], "changed in");
        }
        else
        {
            Press();
        }

        if (isUsed && RollEditorKeys.MovesCursor(action))
        {
            RevealCursor(includePitch: false);
        }

        return isUsed;
    }

    // ----- Gesture and feedback -----

    private RollGestures ReadyGestures()
    {
        gestures ??= new RollGestures(Model!, View);
        gestures.PitchLabelShift = PitchLabelShift();
        if (gestures.IsActive)
        {
            return gestures;
        }

        var step = GridStep;
        gestures.Model = Model!;
        gestures.Tool = Tool;
        gestures.TrackIndex = ModelTrack;
        gestures.StaffIndex = StaffIndex;
        gestures.VoiceIndex = EditedVoice;
        gestures.IsDrumStaff = IsDrumTrack;
        gestures.Snaps = SnapsToGrid;
        gestures.GridStepTicks = step.Ticks;
        gestures.TripletGrid = step.Tuplet;
        gestures.PencilTicks = host.PencilTicks;
        gestures.VibratoSettings = host.VibratoSettings;
        gestures.CurveLimit = CurrentBendLimit;
        ShareStampWith(gestures);
        return gestures;
    }

    private void ShowFeedback(RollFeedback feedback)
    {
        PointerCursor = CursorOf(feedback.Pointer);
        ShowMarks(feedback);
        ShowCurvePreview(feedback);
        if (feedback.Status.Length > 0)
        {
            StatusText = feedback.Status;
        }

        if (feedback.Pan is { } pan)
        {
            View.ScrollBy(pan.Dx, pan.Dy);
            Repaint();
        }

        Hear(feedback.PitchesToHear, pressedNoteVelocity, feedback.HeardTick);

        RunAutoScroll(feedback.WantsAutoScroll);
    }

    private void ShowMarks(RollFeedback feedback)
    {
        if (feedback.Ghosts.Count > 0 || GhostRects.Count > 0)
        {
            GhostRects = feedback.Ghosts.Select(MarkOf).OfType<RollOverlayRect>().ToList();
        }

        SelectionBox = feedback.Box is { } box ? new Rect(box.X, box.Y, box.Width, box.Height) : null;
    }

    /// <summary>The curve a dragged point is making is drawn in place of the note's own (FR-F03); it goes away when the drag ends and the edit (or nothing) takes over.</summary>
    private void ShowCurvePreview(RollFeedback feedback)
    {
        if (View.CurvePreview is null && feedback.Curve is null)
        {
            return;
        }

        View.CurvePreview = feedback.Curve;
        Repaint();
    }

    /// <summary>The rectangle of a faint note, cut to the note grid; null when it is wholly outside it.</summary>
    private RollOverlayRect? MarkOf(RollGhost ghost)
    {
        var grid = new Rect(RollViewport.KeyColumnWidth, RollViewport.RulerHeight, View.GridWidth, View.GridHeight);
        var markArea = ghost.IsHit || View.DrumRows is not null ? AreaOfHit(ghost.Start, ghost.Pitch) : AreaOf(ghost.Start, ghost.Ticks, ghost.Pitch);
        return CutTo(markArea, grid) is { } area ? new RollOverlayRect(area, ghost.IsErase) : null;
    }

    private static Cursor CursorOf(RollPointer pointer) => pointer switch
    {
        RollPointer.Pencil => Cursors.Pen,
        RollPointer.Move => Cursors.SizeAll,
        RollPointer.ResizeLeftRight => Cursors.SizeWE,
        RollPointer.Erase => Cursors.Cross,
        RollPointer.Pan => Cursors.Hand,
        RollPointer.Copy => Cursors.ScrollAll,
        RollPointer.Cut => Cursors.IBeam,
        RollPointer.Brush => Cursors.Pen,
        RollPointer.Forbidden => Cursors.No,
        _ => Cursors.Arrow,
    };

    // ----- Edges -----

    /// <summary>While the pointer is at an edge of the grid the roll scrolls that way and the drag follows (BR-GE25).</summary>
    private void OnAutoScrollTick()
    {
        var roll = gestures is { IsActive: true } active ? active : null;
        if (roll is null && OtherDragScrollsUpDown() is null)
        {
            autoScrollTimer.Stop();
            return;
        }

        var (dx, dy) = RollEdgeScroll.Step(View, lastPoint.X, lastPoint.Y, roll is not null || OtherDragScrollsUpDown() == true);
        if (dx == 0 && dy == 0)
        {
            return;
        }

        int slowdown = AutoScrollSlowdown();
        View.ScrollBy(slowdown * dx, slowdown * dy);
        Repaint();
        MoveHeldDrag();
    }

    /// <summary>The roll moved under a held mouse: the drag is worked out again at the same place, so the marks follow and a release gives what they show.</summary>
    private void MoveHeldDrag()
    {
        if (gestures is { IsActive: true } roll)
        {
            MoveGesture(roll, lastPoint.X, lastPoint.Y, lastModifiers);
            return;
        }

        if (IsGestureActive)
        {
            MoveOtherDrag(lastPoint.X, lastPoint.Y, lastModifiers);
        }
    }

    /// <summary>Moves a drag that is not one of the notes: an arrow, a handle, the repeat button, the ruler or the lane.</summary>
    private void MoveOtherDrag(double x, double y, RollModifiers modifiers)
    {
        if (IsExtrasActive)
        {
            ExtrasMouseMove(x, y);
        }
        else if (rulerDrag.IsActive)
        {
            RulerMouseMove(x, y, modifiers);
        }
        else if (laneGestures is { IsActive: true } lane)
        {
            lane.Move(x, y, modifiers);
            ShowLaneFeedback(lane.Feedback);
        }
    }

    /// <summary>Whether the drag under way may scroll up and down; null when no such drag has moved yet.</summary>
    private bool? OtherDragScrollsUpDown()
    {
        if (IsExtrasActive)
        {
            return handlePress!.IsDragging ? extrasDrag == ExtrasDrag.BoxHandle : null;
        }

        bool isAlongTime = (rulerDrag.IsActive && rulerDrag.HasMoved) || laneGestures is { IsActive: true, IsDragging: true };
        return isAlongTime ? false : null;
    }

    private void ScrollWhileAtAnEdge()
    {
        var scrollsUpDown = OtherDragScrollsUpDown();
        bool isAtEdge = scrollsUpDown is { } upDown && RollEdgeScroll.Step(View, lastPoint.X, lastPoint.Y, upDown) != (0, 0);
        RunAutoScroll(isAtEdge);
    }

    private void RunAutoScroll(bool isWanted)
    {
        if (!isWanted)
        {
            autoScrollTimer.Stop();
            return;
        }

        autoScrollTimer.Interval = TimeSpan.FromMilliseconds(AutoScrollMilliseconds * AutoScrollSlowdown());
        autoScrollTimer.Start();
    }

    /// <summary>
    /// 1 while the app's motion is on (FR-P24): the view glides in small steps. With motion off (the Look setting, or Windows animations off) it moves as fast
    /// but in fewer, bigger steps, so nothing glides.
    /// </summary>
    private static int AutoScrollSlowdown() => AppLook.AnimationsAreOn ? 1 : StillScrollFactor;

    // ----- Finished -----

    private void HandleFinished(RollAction? action)
    {
        switch (action)
        {
            case RollEdit edit:
                ApplyToEditor(edit.Command);
                if (edit.LeftOut.Length > 0)
                {
                    StatusText = edit.LeftOut;
                }

                break;
            case RollCurveEdit curveEdit:
                host.ApplyRollCurve(curveEdit.Command);
                break;
            case RollVibratoEdit vibratoEdit:
                host.ApplyRollCurve(vibratoEdit.Command);
                break;
            case RollMessage message:
                host.ShowMessage(message.Text);
                break;
            case RollSelect select:
                SelectFromClick(select);
                break;
            // With the switch on Add or Subtract a click on an empty place keeps the selection, as in the score.
            case RollClearSelection when screen?.Selection.Mode == SelectionMode.New:
                host.ClearSelectionFromRoll();
                break;
            case RollOpenNoteMenu noteMenu:
                OpenNoteMenu(noteMenu.Item);
                break;
            case RollOpenEmptyMenu:
                OpenEmptyMenu();
                break;
        }
    }

    private RollMenuLine SelectAtCursorLine() => new(
        "Select the note at the cursor", "Enter", Run: () => SelectNoteAtCursor(), IsEnabled: Tool != RollTool.Stamp);

    private RollMenuLine AddNoteAtCursorLine() => new(
        "Add a note at the cursor", EditorKeys.ShortcutOf(EditorAction.RollInsertNote), Run: () => AddNoteAtCursor());

    /// <summary>A right-click on a note: a note outside the selection becomes the selection first, so the menu acts on what was clicked.</summary>
    private void OpenNoteMenu(SelectedItem item)
    {
        bool isChosen = SelectedNotes().Contains(item);
        // Before the cursor is put on the note, so the playing song does not take it away again.
        host.HoldForMenu();
        sync?.PlaceCursorOn(item);
        if (isChosen)
        {
            host.ShowCursorFromRoll();
        }
        else
        {
            host.SelectFromRoll([item], SelectionMode.New);
        }

        MenuAnchor = null;
        ShowNoteMenu(MouseTick());
    }

    /// <summary>The note menu: the Editor's lines, the roll's note tools and the roll's own zoom line. Its Paste lands at <paramref name="pasteTick"/>, or at the cursor when null.</summary>
    private void ShowNoteMenu(long? pasteTick)
    {
        var lines = MenuLines(onNote: true, pasteTick);
        lines.AddRange(PitchedTieLines());
        lines.Add(SelectAtCursorLine());
        lines.Add(AddNoteAtCursorLine());
        if (GuitarMenuLine() is { } guitar)
        {
            lines.Add(guitar);
        }

        lines.Add(ZoomToFitLine());
        AddViewLines(lines);
        lines.Add(CurvePointsLine());
        lines.Add(PlayMenuLine());
        MenuRequested?.Invoke(lines);
    }

    private void OpenEmptyMenu()
    {
        host.HoldForMenu();
        MenuAnchor = null;
        ShowEmptyMenu(MouseTick());
    }

    private void ShowEmptyMenu(long? pasteTick)
    {
        var lines = MenuLines(onNote: false, pasteTick);
        lines.Add(SelectAtCursorLine());
        lines.Add(AddNoteAtCursorLine());
        lines.Add(ZoomToFitLine());
        AddViewLines(lines);
        lines.Add(CurvePointsLine());
        lines.Add(PlayMenuLine());
        lines.Add(new RollMenuLine(EditorMenuBar.SnapToGridLine, IsChecked: SnapsToGrid, Run: () => SnapsToGrid = !SnapsToGrid));
        lines.Add(new RollMenuLine(EditorMenuBar.ScaleLockLine, IsChecked: IsScaleLocked, Run: () => IsScaleLocked = !IsScaleLocked, IsEnabled: CanLockScale));
        var steps = RollGrid.Steps.Select(step => new RollMenuLine(step.Name, IsChecked: step == GridStep, Run: () => GridStep = step)).ToList();
        lines.Add(new RollMenuLine(GridStepMenuTitle, Children: steps));
        MenuRequested?.Invoke(lines);
    }

    /// <summary>The roll's own menu line for Z (FR-A18); it shows its key (FR-P25).</summary>
    private RollMenuLine ZoomToFitLine() => new("Zoom to fit", EditorKeys.ShortcutOf(EditorAction.RollZoomFit), Run: () => ZoomToFit());

    /// <summary>The hold the menu that is about to open took; the view gives it back when the menu is closed.</summary>
    public IDisposable? TakeMenuHold() => host.TakeMenuHold();

    /// <summary>A line of a menu of the roll was chosen: the roll's own lines run here, the Editor's lines run in the Editor.</summary>
    public void RunMenuLine(RollMenuLine line)
    {
        if (line.Run is not null)
        {
            line.Run();
            return;
        }

        if (line.Editor is not null)
        {
            host.RunRollMenu(line.Editor);
        }
    }
}
