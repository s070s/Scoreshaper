namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What a press on the ruler turned into: nothing, a new play position (a click), a time selection (a drag), or a loop with a flag moved.</summary>
public enum RollRulerAction
{
    None,
    MovePlay,
    SelectTime,
    MoveLoop,
}

/// <summary>The result of a finished ruler press: <paramref name="Tick"/> for <see cref="RollRulerAction.MovePlay"/>, <paramref name="Range"/> for the other two.</summary>
public sealed record RollRulerResult(RollRulerAction Action, long Tick = 0, RollTimeRange? Range = null)
{
    public static RollRulerResult Nothing { get; } = new(RollRulerAction.None);
}

/// <summary>What the ruler needs to know at a press: the loop whose flags show (null: none), the grid step in ticks and whether snapping is on.</summary>
public sealed record RollRulerSettings(RollTimeRange? Loop, double StepTicks, bool Snaps);

/// <summary>
/// The mouse on the ruler (FR-M04, FR-D07, FR-M06): a click puts the play position there, a drag selects a stretch of time, and a drag that starts on a
/// loop flag moves that flag. Ends snap to the grid unless Alt is held (or snapping is off). Moves under 4 px are still a click (BR-GE24).
/// Like <see cref="RollGestures"/> it holds the rules only; the view model shows <see cref="Preview"/> and carries out the result.
/// </summary>
public sealed class RollRulerDrag
{
    public const double DragThresholdPixels = 4;
    public const double FlagGrabPixels = 6;

    private enum Mode
    {
        Idle,
        Click,
        Selecting,
        StartFlag,
        EndFlag,
    }

    private Mode mode = Mode.Idle;
    private RollTimeMap time = RollTimeMap.From(new AlphaTab.Model.Score());
    private RollViewport view = new();
    private RollRulerSettings settings = new(null, 0, false);
    private double pressX;
    // With this the move is measured from the time of the press, so a roll that scrolls under the pointer counts as a move.
    private long pressScrollTick;
    private long pressTick;
    private bool hasMoved;

    public bool IsActive => mode != Mode.Idle;

    /// <summary>True once the press is a drag; the roll scrolls at an edge only then.</summary>
    public bool HasMoved => hasMoved;

    /// <summary>True when the drag moves a loop flag (the preview is the loop), false when it selects time (the preview is the selection).</summary>
    public bool IsLoopDrag => mode is Mode.StartFlag or Mode.EndFlag;

    /// <summary>The selection or loop as the drag stands now; null when it holds no time yet.</summary>
    public RollTimeRange? Preview { get; private set; }

    /// <summary>True when the x is on a flag of the loop, so the pointer can show that it drags.</summary>
    public static bool IsOnFlag(RollViewport view, RollTimeRange? loop, double x) => FlagAt(view, loop, x) != Mode.Idle;

    public void Press(double x, RollViewport roll, RollTimeMap songTime, RollRulerSettings rulerSettings)
    {
        view = roll;
        time = songTime;
        settings = rulerSettings;
        pressX = x;
        pressScrollTick = view.ScrollTick;
        pressTick = Clamped(view.TickAt(x));
        hasMoved = false;
        Preview = null;
        var flag = FlagAt(view, settings.Loop, x);
        mode = flag == Mode.Idle ? Mode.Click : flag;
    }

    public void Move(double x, bool placesFreely)
    {
        if (!IsActive)
        {
            return;
        }

        double scrolled = (view.ScrollTick - pressScrollTick) * view.PixelsPerTick;
        hasMoved |= Math.Abs(x - pressX + scrolled) >= DragThresholdPixels;
        if (!hasMoved)
        {
            return;
        }

        if (mode == Mode.Click)
        {
            mode = Mode.Selecting;
        }

        Preview = RangeOfDrag(x, placesFreely);
    }

    public RollRulerResult Release(double x, bool placesFreely)
    {
        if (!IsActive)
        {
            return RollRulerResult.Nothing;
        }

        Move(x, placesFreely);
        var finished = mode;
        var range = Preview;
        Cancel();
        return finished switch
        {
            Mode.Click => new RollRulerResult(RollRulerAction.MovePlay, Placed(pressTick, placesFreely)),
            Mode.Selecting when range is not null => new RollRulerResult(RollRulerAction.SelectTime, Range: range),
            Mode.StartFlag or Mode.EndFlag when range is not null => new RollRulerResult(RollRulerAction.MoveLoop, Range: range),
            _ => RollRulerResult.Nothing,
        };
    }

    public void Cancel()
    {
        mode = Mode.Idle;
        Preview = null;
        hasMoved = false;
    }

    /// <summary>The flag under the x: the start flag or the end flag of the loop (the nearer one when both are in reach), else idle.</summary>
    private static Mode FlagAt(RollViewport view, RollTimeRange? loop, double x)
    {
        if (loop is null)
        {
            return Mode.Idle;
        }

        var range = loop.Normalized();
        double toStart = Math.Abs(x - view.XOf(range.Start));
        double toEnd = Math.Abs(x - view.XOf(range.End));
        if (Math.Min(toStart, toEnd) > FlagGrabPixels)
        {
            return Mode.Idle;
        }

        return toStart <= toEnd ? Mode.StartFlag : Mode.EndFlag;
    }

    /// <summary>The range the drag shows now, null while it holds no time (both ends on the same grid line).</summary>
    private RollTimeRange? RangeOfDrag(double x, bool placesFreely)
    {
        long tick = Clamped(view.TickAt(x));
        RollTimeRange range = mode switch
        {
            Mode.StartFlag => new RollTimeRange(tick, settings.Loop!.Normalized().End),
            Mode.EndFlag => new RollTimeRange(settings.Loop!.Normalized().Start, tick),
            _ => new RollTimeRange(pressTick, tick),
        };

        bool snaps = settings.Snaps && !placesFreely && settings.StepTicks > 0;
        var placed = snaps ? range.Snapped(time, settings.StepTicks) : range.Normalized();
        return placed.IsEmpty ? null : placed;
    }

    private long Placed(long tick, bool placesFreely) =>
        settings.Snaps && !placesFreely && settings.StepTicks > 0 ? RollGrid.Snap(time, tick, settings.StepTicks) : tick;

    private long Clamped(long tick) => Math.Clamp(tick, 0, time.SongEnd);
}
