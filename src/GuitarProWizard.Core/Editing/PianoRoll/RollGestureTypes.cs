namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The tool that decides what a plain left press does in the roll.</summary>
public enum RollTool
{
    Pencil,
    Select,
    Erase,
    Stamp,
    Cut,
    Brush,
    Point,
}

public enum RollButton
{
    Left,
    Right,
    Middle,
}

[Flags]
public enum RollModifiers
{
    None = 0,
    Shift = 1,
    Ctrl = 2,
    Alt = 4,
}

/// <summary>The shape of the mouse pointer the roll shows (FR-B30, BR-GE27).</summary>
public enum RollPointer
{
    Arrow,
    Pencil,
    Move,
    ResizeLeftRight,
    Erase,
    Pan,
    Copy,
    Forbidden,
    Cut,
    Brush,
}

/// <summary>
/// A faint note the roll draws to show where a drag will put a note (or, with <paramref name="IsErase"/>, which note it will remove).
/// <paramref name="IsHit"/> is true on a drum staff: <paramref name="Pitch"/> is a drum sound, the ghost is a hit mark centred on <paramref name="Start"/> and
/// <paramref name="Ticks"/> does not matter (<see cref="RollHitTest.DrawnLeft"/> and <see cref="RollHitTest.DrawnWidth"/> give its place).
/// </summary>
public sealed record RollGhost(long Start, int Ticks, int Pitch, bool IsErase, bool IsHit = false);

/// <summary>
/// What the roll shows after every mouse call. <paramref name="Box"/> is the selection box in pixels; <paramref name="Pan"/> is the amount
/// to pass to <see cref="RollViewport.ScrollBy"/> (the picture follows the mouse); <paramref name="PitchesToHear"/> are the pitches to
/// preview now; <paramref name="WantsAutoScroll"/> is true while a drag has the pointer at (or beyond) an edge of the grid;
/// <paramref name="Curve"/> is the pitch curve a dragged point is making, drawn in place of the note's own (FR-F03); a point drag also names the pitch it
/// reaches in <paramref name="PitchesToHear"/>, as a note drag does (FR-C25).
/// </summary>
public sealed record RollFeedback(
    IReadOnlyList<RollGhost> Ghosts,
    (double X, double Y, double Width, double Height)? Box,
    RollPointer Pointer,
    string Status,
    IReadOnlyList<int> PitchesToHear,
    (double Dx, double Dy)? Pan,
    bool WantsAutoScroll,
    RollCurvePreview? Curve = null)
{
    /// <summary>Where in the song the pitches to hear are (written ticks): the drawn or moved note, else the place under the mouse.</summary>
    public long HeardTick { get; init; }

    public static RollFeedback Idle(RollPointer pointer) => new([], null, pointer, "", [], null, false);
}

/// <summary>What a finished gesture asks the App to do.</summary>
public abstract record RollAction;

/// <summary>One song edit (one undo step).</summary>
public sealed record RollEdit(RollChangeCommand Command) : RollAction
{
    /// <summary>What the gesture could not change beside the edit ("Skipped 1 note of a tuplet."); "" for nothing.</summary>
    public string LeftOut { get; init; } = "";
}

/// <summary>Nothing is changed; the sentence says why.</summary>
public sealed record RollMessage(string Text) : RollAction;

/// <summary>A pitch-curve edit of the Point tool (one undo step): a point added, moved or deleted.</summary>
public sealed record RollCurveEdit(RollCurvePointCommand Command) : RollAction;

/// <summary>A vibrato pulled up over the selected notes (one undo step); it goes to the Editor the way a curve point edit does.</summary>
public sealed record RollVibratoEdit(RollVibratoCommand Command) : RollAction;

/// <summary>A velocity-lane edit (one undo step): the exact velocities of several notes.</summary>
public sealed record RollVelocityEdit(SetVelocitiesCommand Command) : RollAction;

/// <summary>Change the selection: New replaces it, Add joins it, Subtract takes the items out.</summary>
public sealed record RollSelect(IReadOnlyList<SelectedItem> Items, SelectionMode Mode) : RollAction;

public sealed record RollClearSelection : RollAction;

/// <summary>A right-click on a note (FR-B04).</summary>
public sealed record RollOpenNoteMenu(SelectedItem Item) : RollAction;

/// <summary>A right-click on empty space.</summary>
public sealed record RollOpenEmptyMenu : RollAction;
