using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What the piano roll does for its view commands (FR-M05, M07, M16, R16). The App's roll implements it and the window puts it on the
/// <see cref="EditorScreen"/>; each call changes what the roll shows or plays, never the song, and says "done" or why not in plain words.
/// </summary>
public interface IRollViewHost
{
    /// <summary>Loops the time selection of the roll's ruler (FR-M05, FR-M07).</summary>
    EditResult LoopTimeSelection();

    /// <summary>Takes the loop away (FR-M07).</summary>
    EditResult ClearLoop();

    /// <summary>Stops every hanging note at once (FR-M16).</summary>
    EditResult StopAllSound();

    /// <summary>Hides the rows of a drum track that have no hits, or shows them again (FR-R16).</summary>
    EditResult ToggleHideEmptyDrumRows();

    /// <summary>Opens the list of the three likeliest keys of the notes, to pick one (FR-I05).</summary>
    EditResult ShowKeyGuesses();

    /// <summary>Opens the list of the notes outside the lit scale, with its Snap and Delete buttons (FR-I09); refused on a drum track.</summary>
    EditResult ShowOutOfScaleList();

    /// <summary>Folds the rows to the lit scale, or shows every row again (FR-I10).</summary>
    EditResult ToggleFoldToScale();

    /// <summary>Shows or hides the points of the pitch curves, so the curves can be read alone (FR-F14).</summary>
    EditResult ToggleCurvePoints();

    /// <summary>The stretch of time chosen on the roll's ruler (FR-M02), or null when none is; a host without a ruler has none.</summary>
    RollTimeRange? TimeSelection => null;
}

/// <summary>
/// The piano roll's view commands as score tools (<see cref="EditorTools"/>), so the Tools menu and Find a tool (Ctrl+Q) list them next to the roll's
/// menu lines. They need only an open song, change no music and make no undo step. The roll does the work through <see cref="EditorScreen.RollView"/>;
/// without a roll they refuse and say so.
/// </summary>
public static class RollViewTools
{
    public const string ViewGroup = "View";

    private const string NoRoll = "The piano roll is not open for this song.";

    public static EditResult LoopTimeSelection(EditorScreen screen, ToolValues values) => Run(screen, host => host.LoopTimeSelection());

    public static EditResult ClearLoop(EditorScreen screen, ToolValues values) => Run(screen, host => host.ClearLoop());

    public static EditResult StopAllSound(EditorScreen screen, ToolValues values) => Run(screen, host => host.StopAllSound());

    public static EditResult HideEmptyDrumRows(EditorScreen screen, ToolValues values) => Run(screen, host => host.ToggleHideEmptyDrumRows());

    public static EditResult ShowKeyGuesses(EditorScreen screen, ToolValues values) => Run(screen, host => host.ShowKeyGuesses());

    public static EditResult ShowOutOfScaleList(EditorScreen screen, ToolValues values) => Run(screen, host => host.ShowOutOfScaleList());

    public static EditResult ToggleFoldToScale(EditorScreen screen, ToolValues values) => Run(screen, host => host.ToggleFoldToScale());

    public static EditResult ToggleCurvePoints(EditorScreen screen, ToolValues values) => Run(screen, host => host.ToggleCurvePoints());

    private static EditResult Run(EditorScreen screen, Func<IRollViewHost, EditResult> action) =>
        screen.RollView is { } host ? action(host) : EditResult.Refused(NoRoll);
}
