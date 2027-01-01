using System.Windows.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The selection extras of the roll's mouse (FR-D08, D10, D11, D17, D18): the arrows and the x of the time selection, the eight handles of the selection box,
/// the repeat button, and the double-clicks on a key and on the ruler. <see cref="RollSelectionExtras"/> holds every rule and place; this part only routes the
/// mouse to them, shows the faint marks of a drag and hands the finished edit to the Editor (one undo step).
/// </summary>
public sealed partial class PianoRollViewModel
{
    private enum ExtrasDrag
    {
        None,
        BoxHandle,
        RepeatButton,
        TimeHandle,
    }

    private ExtrasDrag extrasDrag = ExtrasDrag.None;
    private RollHandlePress? handlePress;
    private RollBoxHandle draggedBoxHandle;
    private RollNoteBox? boxBeforeDrag;
    private RollNoteBox? boxNow;
    private List<RollNote> boxNotes = [];
    private int repeatCopies = 1;
    private RollTimeHandle draggedTimeHandle;
    private RollTimeRange? timeBeforeDrag;

    /// <summary>True from a press on a handle or the repeat button to its end; the keys then cancel it.</summary>
    private bool IsExtrasActive => extrasDrag != ExtrasDrag.None;

    // ----- Press -----

    /// <summary>A left press on a handle of the selection box or on the repeat button starts a drag. False when the point is on neither.</summary>
    private bool StartBoxDrag(double x, double y)
    {
        var selected = SelectedNotes();
        var chrome = View.IsInGrid(x, y) ? RollSelectionExtras.ChromeOf(Model!, View, selected, IsDrumTrack) : null;
        if (chrome is null)
        {
            return false;
        }

        var area = RollSelectionExtras.AreaOf(View, chrome.Box);
        var handle = chrome.HasHandles ? RollSelectionExtras.HandleAt(area, chrome.Box, x, y) : null;
        if (handle is null && !RollSelectionExtras.TakesPress(RepeatButton(selected), x, y, lastModifiers))
        {
            return false;
        }

        extrasDrag = handle is null ? ExtrasDrag.RepeatButton : ExtrasDrag.BoxHandle;
        draggedBoxHandle = handle ?? default;
        handlePress = RollHandlePress.At(View, x, y);
        boxBeforeDrag = chrome.Box;
        boxNow = chrome.Box;
        boxNotes = RollSelectionExtras.NotesOf(Model!, selected);
        repeatCopies = 1;
        return true;
    }

    /// <summary>
    /// A left press on the ruler's time selection: the x clears it at once; an arrow starts a drag of that end. True when the press was on one of them;
    /// <paramref name="keepsMouse"/> is true while an arrow is dragged.
    /// </summary>
    private bool TimeHandleMouseDown(double x, double y, out bool keepsMouse)
    {
        keepsMouse = false;
        var handle = RollSelectionExtras.TimeHandleAt(View, TimeSelection, x, y);
        if (handle == RollTimeHandle.None)
        {
            return false;
        }

        if (handle == RollTimeHandle.Clear)
        {
            SetTimeSelection(null);
            return true;
        }

        extrasDrag = ExtrasDrag.TimeHandle;
        draggedTimeHandle = handle;
        handlePress = RollHandlePress.At(View, x, y);
        timeBeforeDrag = TimeSelection;
        keepsMouse = true;
        return true;
    }

    /// <summary>A double-click or Ctrl+click on a piano key (or a drum name) selects every note of that pitch (FR-D17). False for any other press.</summary>
    private bool PickPitchAt(double x, double y, RollButton button, RollModifiers modifiers, int clickCount)
    {
        var hit = RollHitTest.At(Model!, View, x, y);
        if (RollSelectionExtras.PickedByKey(Model!, hit, button, modifiers, clickCount) is not { } items)
        {
            return false;
        }

        host.SelectFromRoll(items, screen!.Selection.Mode);
        StatusText = items.Count == 0 ? RollSelectionExtras.NothingOfPitch(Model!, hit.Pitch, PitchName(hit.Pitch, hit.Tick)) : SelectedAfterDoubleClick(items.Count, PitchName(hit.Pitch, hit.Tick));
        return true;
    }

    /// <summary>A double-click on the ruler selects the notes that start in the bar under the mouse (FR-D18).</summary>
    private void SelectBarByDoubleClick(double x)
    {
        string refusal = RollSelectionExtras.BarDoubleClickRefusal(Model!, View.TickAt(x));
        if (refusal.Length > 0)
        {
            StatusText = refusal;
            return;
        }

        var items = RollSelectionExtras.NotesOfBarAt(Model!, View.TickAt(x));
        host.SelectFromRoll(items, screen!.Selection.Mode);
        int bar = Model!.Time.BarAt(View.TickAt(x)) + 1;
        StatusText = items.Count == 0 ? RollSelectionExtras.NothingInBar(Model!, bar - 1) : SelectedAfterDoubleClick(items.Count, $"bar {bar}");
    }

    /// <summary>How many notes are selected now: with Add or Subtract on the Select switch that is not the number the double-click found.</summary>
    private string SelectedAfterDoubleClick(int found, string what) => screen!.Selection.Mode == SelectionMode.New
        ? $"{NoteCountText(found)} of {what} selected."
        : $"{NoteCountText(SelectedNotes().Count)} selected now.";

    private static string NoteCountText(int count) => count == 1 ? "1 note" : $"{count} notes";

    // ----- Move -----

    /// <summary>The mouse moved during a drag of an arrow, a handle or the repeat button: the faint marks (or the time selection) follow it.</summary>
    private void ExtrasMouseMove(double x, double y)
    {
        var step = GridStep;
        bool placesFreely = lastModifiers.HasFlag(RollModifiers.Alt);
        double snapStep = SnapsToGrid && !placesFreely ? step.ExactTicks : 0;
        switch (extrasDrag)
        {
            case ExtrasDrag.TimeHandle:
                TimeSelection = RollSelectionExtras.TimeAfterDrag(View, timeBeforeDrag!, draggedTimeHandle, handlePress!, x, y, Model!.Time, snapStep);
                Repaint();
                StatusText = $"Time selection: bar.beat {Model.Time.BarBeatText(TimeSelection.Start)} to {Model.Time.BarBeatText(TimeSelection.End)}";
                break;
            case ExtrasDrag.BoxHandle:
                boxNow = RollSelectionExtras.BoxAfterDrag(View, boxBeforeDrag!, draggedBoxHandle, handlePress!, x, y, Model!.Time, snapStep);
                ShowGhosts(RollSelectionExtras.StretchGhosts(boxNotes, boxBeforeDrag!, boxNow, BoxScaleLock()));
                StatusText = "Stretch the selected notes: let go to apply, Esc to cancel.";
                break;
            case ExtrasDrag.RepeatButton:
                // A drag, once the pointer has moved: only then does the roll scroll at its edge.
                handlePress!.Move(View, x, y);
                var shifts = RollOperations.RepeatShifts(screen!.Score, Model!, SelectedNotes(), RollSelectionExtras.MostRepeats, step.Ticks, step.Tuplet);
                repeatCopies = RollSelectionExtras.RepeatCount(boxBeforeDrag!, View.TickAt(x), shifts);
                ShowGhosts(RollOperations.RepeatGhosts(screen!.Score, Model!, SelectedNotes(), repeatCopies, step.Ticks, step.Tuplet));
                StatusText = repeatCopies == 1 ? "Repeat: 1 copy. Drag right for more." : $"Repeat: {repeatCopies} copies.";
                break;
        }
    }

    /// <summary>The scale Scale lock keeps a stretch in: that at the start of the box; none while Ctrl is held.</summary>
    private RollScale? BoxScaleLock() => lastModifiers.HasFlag(RollModifiers.Ctrl) ? null : ScaleLockAt(boxBeforeDrag!.StartTick);

    private void ShowGhosts(IReadOnlyList<RollGhost> ghosts) => GhostRects = ghosts.Select(MarkOf).OfType<RollOverlayRect>().ToList();

    // ----- Release and cancel -----

    /// <summary>The left button went up: the time selection is the new one, the box is stretched or the copies are made, each as one undo step.</summary>
    private void ExtrasMouseUp()
    {
        var finished = extrasDrag;
        extrasDrag = ExtrasDrag.None;
        GhostRects = [];
        if (Model is null || screen is null)
        {
            return;
        }

        if (finished == ExtrasDrag.TimeHandle)
        {
            // A click on an arrow changes nothing.
            if (handlePress!.IsDragging)
            {
                SelectTime(TimeSelection!);
            }

            return;
        }

        var step = GridStep;
        bool isClickOnHandle = finished == ExtrasDrag.BoxHandle && boxNow == boxBeforeDrag;
        if (isClickOnHandle)
        {
            return;
        }

        var result = finished == ExtrasDrag.BoxHandle
            ? RollOperations.StretchBox(screen.Score, Model, SelectedNotes(), boxNow!, BoxScaleLock())
            : RollOperations.Repeat(screen.Score, Model, SelectedNotes(), repeatCopies, step.Ticks, step.Tuplet);
        if (result.Command is not { } command)
        {
            host.ShowMessage(result.Refusal);
            return;
        }

        // A refused change keeps its reason on screen; what a done one left out is news, not a failure.
        if (!ApplyToEditor(command))
        {
            return;
        }

        if (result.Skipped.Length > 0)
        {
            host.ShowNotice(RollEditorKeys.JoinedMessage(command.Notice, result.Skipped));
        }
    }

    /// <summary>Esc or a lost mouse: the drag is dropped and nothing is changed. True when a drag was under way.</summary>
    private bool CancelExtrasDrag()
    {
        if (!IsExtrasActive)
        {
            return false;
        }

        if (extrasDrag == ExtrasDrag.TimeHandle)
        {
            TimeSelection = timeBeforeDrag;
            Repaint();
        }

        extrasDrag = ExtrasDrag.None;
        GhostRects = [];
        ShowIdleStatus();
        return true;
    }

    // ----- Pointer -----

    /// <summary>The pointer over a handle of the selection box or the repeat button, or null when the point is on neither.</summary>
    private Cursor? ExtrasHoverCursor(double x, double y)
    {
        var chrome = RollSelectionExtras.ChromeOf(Model!, View, SelectedNotes(), IsDrumTrack);
        if (chrome is null)
        {
            return null;
        }

        var area = RollSelectionExtras.AreaOf(View, chrome.Box);
        if (chrome.HasHandles && RollSelectionExtras.HandleAt(area, chrome.Box, x, y) is { } handle)
        {
            return CursorOfHandle(handle);
        }

        return RollSelectionExtras.TakesPress(RepeatButton(SelectedNotes()), x, y, lastModifiers) ? Cursors.Hand : null;
    }

    private RollScreenRect? RepeatButton(IEnumerable<SelectedItem> selected) =>
        RollSelectionExtras.RepeatButtonFor(Model!, View, RollSelectionExtras.NotesOf(Model!, selected), Tool);

    private static Cursor CursorOfHandle(RollBoxHandle handle) => handle switch
    {
        RollBoxHandle.TopLeft or RollBoxHandle.BottomRight => Cursors.SizeNWSE,
        RollBoxHandle.TopRight or RollBoxHandle.BottomLeft => Cursors.SizeNESW,
        RollBoxHandle.Top or RollBoxHandle.Bottom => Cursors.SizeNS,
        _ => Cursors.SizeWE,
    };
}
