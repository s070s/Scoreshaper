using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Shows what a tool would do while its dialog is open: <see cref="Try"/> runs it on the song as one undo step, taking back the change shown
/// before; <see cref="Keep"/> (OK with the same settings) leaves the change as the tool's undo step; <see cref="Cancel"/> takes it back and
/// puts the cursor, the selection and the redo list back as they were. A run that would write saved items or files (Save, Rename, Delete, Move, New
/// Part) is never tried: it runs only on OK.
/// </summary>
public sealed class ToolTrial(EditorScreen screen, EditorTool tool)
{
    private static readonly string[] SavingWords = ["Save ", "Rename ", "Delete ", "Move "];
    private static readonly HashSet<string> NeverTried = ["new-part", "pitch-range"];

    private readonly List<SelectedItem> selection = [.. screen.Selection.Items];
    private readonly BeatPosition? anchor = screen.Selection.Anchor;
    // Taking a shown change back counts as an undo, which would bring the cursor to the changed bar.
    private readonly CursorPlace cursorPlace = screen.Cursor.Place;
    // A shown change that adds or takes out bars or tracks moves or drops these; taking it back puts them back.
    private readonly RollTimeRange? loop = screen.Loop;
    private readonly RollTimeRange? timeSelection = screen.RollView?.TimeSelection;
    private readonly List<Track> shownTracks = [.. screen.ShownTracks.Select(index => screen.Score.Tracks[index])];
    private IReadOnlyList<IEditCommand>? heldRedo;
    private int shownSteps;
    private IEditCommand? lastBeforeShown;
    private IEditCommand? shownCommand;

    /// <summary>The settings of the change shown now (null: none is shown).</summary>
    public ToolValues? Shown { get; private set; }

    /// <summary>The picture still shows a change that was taken out of the song again, so it has to be drawn once more.</summary>
    public bool IsPictureBehind { get; private set; }

    /// <summary>The tool's result of the change kept by <see cref="Keep"/> (its message names what changed and what was skipped).</summary>
    public EditResult? KeptResult { get; private set; }

    private EditResult? shownResult;

    /// <summary>Whether a run with these settings may be shown before OK.</summary>
    public static bool CanTry(EditorTool tool, ToolValues values) =>
        !NeverTried.Contains(tool.Id)
        && !tool.NoTrial
        // Only a drop-down holds a saving action: a title or a lyric may begin with the same word.
        && !tool.Fields.Any(field => field.Choices is not null && SavingWords.Any(word => values.Text(field.Key).StartsWith(word, StringComparison.Ordinal)));

    /// <summary>Shows the change of these settings instead of the one shown before. The tool's result; nothing is shown when it is refused.</summary>
    public EditResult Try(ToolValues values)
    {
        TakeBack();
        if (!CanTry(tool, values))
        {
            return EditResult.Refused("");
        }

        heldRedo ??= screen.History.HoldRedo();
        lastBeforeShown = screen.History.LastCommand;
        int stepsBefore = screen.History.UndoSteps;
        bool hadUnsavedChanges = screen.History.IsModified;
        // The roll draws the notes of before the change faintly (FR-L07); only a screen that has a roll needs them read.
        var notesBefore = screen.RollView is null ? null : RollNoteTools.ModelOf(screen);
        var result = tool.Run(screen, values);
        shownSteps = screen.History.UndoSteps - stepsBefore;
        shownCommand = screen.History.LastCommand;
        Shown = result.Success ? values : null;
        shownResult = result.Success ? result : null;
        screen.TrialOriginal = result.Success && shownSteps > 0 ? notesBefore : null;
        screen.ShownChange = shownSteps > 0 ? new ShownChange(TakeBack, hadUnsavedChanges) : null;
        return result;
    }

    /// <summary>
    /// Takes the shown change back and keeps the redo list held, so the song is as it was when the dialog opened (the dialog's sentence is
    /// worked out on that song) and the next <see cref="Try"/> shows the change again.
    /// </summary>
    public void TakeBackShown() => TakeBack();

    /// <summary>The window has drawn the music again, so the picture shows the song as it is.</summary>
    public void PictureDrawn() => IsPictureBehind = false;

    /// <summary>
    /// OK with the settings shown: the change stays as the tool's undo step. False when another run is needed (other settings, or none shown); the redo
    /// list is back then, for a run that is refused.
    /// </summary>
    public bool Keep(ToolValues values)
    {
        screen.TrialOriginal = null;
        bool isShown = Shown is { } shown && SameValues(shown, values);
        if (!isShown)
        {
            TakeBack();
            GiveRedoBack();
            return false;
        }

        KeptResult = shownResult;
        screen.ShownChange = null;
        shownSteps = 0;
        heldRedo = null;
        return true;
    }

    /// <summary>Cancel: the song, the cursor, the selection and the redo list are as they were before the dialog opened.</summary>
    public void Cancel()
    {
        TakeBack();
        GiveRedoBack();
    }

    private void GiveRedoBack()
    {
        // After a step of somebody else the old redo list no longer fits the song.
        if (heldRedo is not null && ReferenceEquals(screen.History.LastCommand, lastBeforeShown))
        {
            screen.History.RestoreRedo(heldRedo);
        }

        heldRedo = null;
    }

    private void TakeBack()
    {
        // Only while the shown change is still the last step: a step made after it (a recorded take) is never taken away.
        bool isWithdrawn = shownSteps > 0 && ReferenceEquals(screen.History.LastCommand, shownCommand);
        if (isWithdrawn)
        {
            screen.Withdraw(shownSteps);
            IsPictureBehind = true;
        }

        shownSteps = 0;

        Shown = null;
        screen.ShownChange = null;
        screen.TrialOriginal = null;
        screen.Selection.Restore(selection, anchor);
        if (isWithdrawn)
        {
            RestoreView();
        }
    }

    private void RestoreView()
    {
        screen.SetLoop(loop);
        screen.RollView?.RestoreTimeSelection(timeSelection);
        var indexes = shownTracks.Select(screen.Score.Tracks.IndexOf).Where(index => index >= 0).Order().ToList();
        if (!indexes.SequenceEqual(screen.ShownTracks))
        {
            screen.SetTracks(indexes);
        }

        screen.Cursor.Restore(cursorPlace);
    }

    private bool SameValues(ToolValues first, ToolValues second) => tool.Fields.All(field => first.Text(field.Key) == second.Text(field.Key));
}
