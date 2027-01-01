namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What the velocity lane shows after every mouse call: the velocities a drag would set (Preview), the status text and the pointer.</summary>
public sealed record RollLaneFeedback(IReadOnlyList<(SelectedItem Item, int Velocity)> Preview, string Status, RollPointer Pointer)
{
    public static RollLaneFeedback Idle { get; } = new([], "", RollPointer.Arrow);
}

/// <summary>
/// The mouse state machine of the velocity lane (FR-K02, FR-K03, FR-K17, FR-K26, FR-K27), shaped like <see cref="RollGestures"/>:
/// the App sets the context, feeds Press, Move, Release and Cancel with points of the roll area, shows <see cref="Feedback"/> and
/// does <see cref="Finished"/> when it is set. One gesture is one undo step (D-undo).
/// - Press on a stem and drag: the stem follows the pointer's height (Shift: 1 step per 4 pixels). A selected stem moves all selected notes by the same amount.
/// - Press on empty lane space and drag: draws a line; every stem it crosses gets the line's value at its x.
/// - Alt + press: with several notes selected and the press on one of them, every selected note gets the pointer's height; otherwise every stem the pointer crosses gets the value of the press.
/// </summary>
public sealed class RollLaneGestures(RollModel model, RollViewport view)
{
    private const int MinSelectedForTogether = 2;

    private enum LaneDrag
    {
        None,
        Stem,
        Line,
        PaintSelected,
        PaintCrossed,
    }

    private bool isPressed;
    private bool isDragging;
    private LaneDrag kind;
    private RollModifiers modifiers;
    private double pressX;
    // The roll may scroll under the pointer: the press keeps its time, not its pixel.
    private long pressScrollTick;
    private long stemsScrollTick;
    private double pressY;
    private int pressValue;
    private LaneStem? pressedStem;
    private IReadOnlyList<LaneStem> stems = [];
    private List<(SelectedItem Item, int Velocity)> preview = [];
    private string status = "";

    public RollModel Model { get; set; } = model;

    public RollViewport View { get; set; } = view;

    public IReadOnlySet<SelectedItem> Selection { get; set; } = new HashSet<SelectedItem>();

    public RollLaneFeedback Feedback { get; private set; } = RollLaneFeedback.Idle;

    /// <summary>Set by the call that ended a gesture (Release), else null.</summary>
    public RollVelocityEdit? Finished { get; private set; }

    public bool IsActive => isPressed;

    /// <summary>True once the press is a drag; the roll scrolls at an edge only then.</summary>
    public bool IsDragging => isDragging;

    private double PressX => pressX + ((pressScrollTick - View.ScrollTick) * View.PixelsPerTick);

    public void Press(double x, double y, RollButton button, RollModifiers pressModifiers)
    {
        Finished = null;
        if (isPressed || button != RollButton.Left || RollHitTest.At(Model, View, x, y).Kind != RollHitKind.Lane)
        {
            return;
        }

        isPressed = true;
        isDragging = false;
        modifiers = pressModifiers;
        pressX = x;
        pressScrollTick = View.ScrollTick;
        pressY = y;
        pressValue = RollLane.ValueAt(View, y);
        stems = StemsInView();
        stemsScrollTick = View.ScrollTick;
        pressedStem = RollLane.StemAt(stems, x);
        preview = [];
        status = "";
        kind = ChooseKind();
        if (kind is LaneDrag.PaintSelected or LaneDrag.PaintCrossed)
        {
            isDragging = true;
        }

        Update(x, y);
    }

    public void Move(double x, double y, RollModifiers moveModifiers)
    {
        Finished = null;
        modifiers = moveModifiers;
        if (!isPressed)
        {
            ShowHover(x, y);
            return;
        }

        Update(x, y);
    }

    public void Release(double x, double y, RollModifiers? releaseModifiers = null)
    {
        Finished = null;
        if (!isPressed)
        {
            return;
        }

        // The keys held when the button goes up count, also with no move since they went down.
        modifiers = releaseModifiers ?? modifiers;
        Update(x, y);
        bool changes = preview.Any(entry => Model.Find(entry.Item)?.Velocity != entry.Velocity);
        if (isDragging && changes)
        {
            Finished = new RollVelocityEdit(new SetVelocitiesCommand(preview));
        }

        EndPress();
        ShowHover(x, y);
    }

    /// <summary>Esc, a right-click during a drag or the window losing focus: nothing is done.</summary>
    public void Cancel()
    {
        Finished = null;
        EndPress();
        Feedback = RollLaneFeedback.Idle;
    }

    private LaneDrag ChooseKind()
    {
        bool isAlt = modifiers.HasFlag(RollModifiers.Alt);
        bool pressedIsSelected = pressedStem is not null && Selection.Contains(pressedStem.Note.Item);
        bool isTogether = pressedIsSelected && SelectedNotes().Count >= MinSelectedForTogether;
        if (isAlt)
        {
            return isTogether ? LaneDrag.PaintSelected : LaneDrag.PaintCrossed;
        }

        return pressedStem is null ? LaneDrag.Line : LaneDrag.Stem;
    }

    /// <summary>After a scroll: the places of the notes moved with it, and notes that came into view join them. Those that left stay.</summary>
    private void FollowScroll()
    {
        if (View.ScrollTick == stemsScrollTick)
        {
            return;
        }

        double shift = (stemsScrollTick - View.ScrollTick) * View.PixelsPerTick;
        var kept = stems.Select(stem => stem with { X = stem.X + shift }).ToList();
        var known = kept.Select(stem => stem.Note.Item).ToHashSet();
        stems = [.. kept, .. StemsInView().Where(stem => !known.Contains(stem.Note.Item))];
        stemsScrollTick = View.ScrollTick;
    }

    private void Update(double x, double y)
    {
        FollowScroll();
        if (!isDragging)
        {
            bool hasMoved = Math.Abs(x - PressX) >= RollGestures.DragThresholdPixels || Math.Abs(y - pressY) >= RollGestures.DragThresholdPixels;
            isDragging = hasMoved;
        }

        if (!isDragging)
        {
            Feedback = new RollLaneFeedback([], "", RollPointer.Arrow);
            return;
        }

        preview = kind switch
        {
            LaneDrag.Stem => StemPreview(y),
            LaneDrag.Line => LinePreview(x, y),
            LaneDrag.PaintSelected => SelectedPreview(RollLane.ValueAt(View, y)),
            LaneDrag.PaintCrossed => CrossedPreview(x, pressValue),
            _ => [],
        };
        Feedback = new RollLaneFeedback(preview, status, RollPointer.Move);
    }

    /// <summary>The pressed stem (and the other selected notes when it is selected) follows the pointer; the others shift by the same amount.</summary>
    private List<(SelectedItem, int)> StemPreview(double y)
    {
        var stem = pressedStem!;
        int start = stem.Note.Velocity;
        int target = modifiers.HasFlag(RollModifiers.Shift)
            ? start + (int)Math.Round((pressY - y) / RollLane.FinePixelsPerStep, MidpointRounding.AwayFromZero)
            : RollLane.ValueAt(View, y);
        int shown = Math.Clamp(target, NotePerformance.MinVelocity, NotePerformance.MaxVelocity);
        status = $"Velocity {shown}";
        int change = shown - start;
        bool isTogether = Selection.Contains(stem.Note.Item) && SelectedNotes().Count >= MinSelectedForTogether;
        var notes = isTogether ? SelectedNotes() : [stem.Note];
        return [.. notes.Select(note => (note.Item, Math.Clamp(note.Velocity + change, NotePerformance.MinVelocity, NotePerformance.MaxVelocity)))];
    }

    /// <summary>Every stem the line from the press to the pointer crosses gets the line's value at its x.</summary>
    private List<(SelectedItem, int)> LinePreview(double x, double y)
    {
        int endValue = RollLane.ValueAt(View, y);
        status = $"Velocity {endValue}";
        double start = PressX;
        double left = Math.Min(start, x);
        double right = Math.Max(start, x);
        var result = new List<(SelectedItem, int)>();
        foreach (var stem in stems.Where(stem => stem.X >= left && stem.X <= right))
        {
            double share = Math.Abs(x - start) < 1 ? 1 : (stem.X - start) / (x - start);
            double value = pressValue + ((endValue - pressValue) * share);
            result.Add((stem.Note.Item, Math.Clamp((int)Math.Round(value, MidpointRounding.AwayFromZero), NotePerformance.MinVelocity, NotePerformance.MaxVelocity)));
        }

        return result;
    }

    private List<(SelectedItem, int)> SelectedPreview(int value)
    {
        status = $"Velocity {value}";
        return [.. SelectedNotes().Select(note => (note.Item, value))];
    }

    /// <summary>Every stem between the press and the pointer (the pressed one too) gets the value of the press.</summary>
    private List<(SelectedItem, int)> CrossedPreview(double x, int value)
    {
        status = $"Velocity {value}";
        double left = Math.Min(PressX, x) - RollLane.PickDistance;
        double right = Math.Max(PressX, x) + RollLane.PickDistance;
        var crossed = stems.Where(stem => stem.X >= left && stem.X <= right);
        return [.. crossed.Select(stem => (stem.Note.Item, value))];
    }

    private List<RollNote> SelectedNotes() =>
        [.. Selection.Select(item => Model.Find(item)).OfType<RollNote>().Where(note => !note.IsFaint)];

    private void ShowHover(double x, double y)
    {
        bool isInLane = RollHitTest.At(Model, View, x, y).Kind == RollHitKind.Lane;
        var stem = isInLane ? RollLane.StemAt(StemsInView(), x) : null;
        Feedback = stem is null ? RollLaneFeedback.Idle : new RollLaneFeedback([], $"Velocity {stem.Note.Velocity}", RollPointer.Move);
    }

    // The painter's list reaches a little left of the grid, under the lane's name; a note hidden there is not edited.
    private List<LaneStem> StemsInView() =>
        [.. RollLane.Stems(Model, View).Where(stem => View.XOf(stem.Note.Start) >= RollViewport.KeyColumnWidth)];

    private void EndPress()
    {
        isPressed = false;
        isDragging = false;
        kind = LaneDrag.None;
        pressedStem = null;
        stems = [];
        preview = [];
    }
}
