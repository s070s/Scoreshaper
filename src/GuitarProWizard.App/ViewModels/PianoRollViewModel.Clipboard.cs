using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The roll's clipboard and menus: Copy, Cut and Paste of roll notes (FR-E11, FR-E12), the menu key, the lines the roll swaps into the Editor's menu, and the
/// repeated click that goes down a stack of notes (FR-C16). The rules are in <see cref="RollOperations"/>; this part keeps the copy in memory, hands
/// the edits to the Editor and fills the Editor's own clipboard too, so the score can paste what the roll copied.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const string NoNotesSelected = RollOperations.NoneSelected;

    private IReadOnlyList<RollClipboardNote> rollClipboard = [];

    /// <summary>How many of the roll's copied notes were still unchecked (a song made from audio).</summary>
    private int rollUncheckedCount;

    /// <summary>The Editor's clipboard as it was right after the roll's last copy: a different one means the score copied since, and its copy is the newer.</summary>
    private ClipboardContent? editorCopyOfRoll;

    /// <summary>The note that the last plain click hit; a click on it again, while it or a note of its stack is the whole selection, goes one note down.</summary>
    private SelectedItem? lastClickedTop;

    /// <summary>Where the menu opens when the menu key asked for it, in the roll's DIPs; null opens it at the mouse.</summary>
    public (double X, double Y)? MenuAnchor { get; private set; }

    /// <summary>The roll's grid step is the one the roll's tools (Split notes at the grid, Duplicate after, Set length) use.</summary>
    private void ShareGridWithEditor()
    {
        View.GridStepTicks = GridStep.Ticks;
        if (screen is not null)
        {
            screen.RollGridChoice = GridStep;
        }
    }

    // ----- Copy, cut and paste -----

    /// <summary>Ctrl+C: the selected notes are copied for the roll, and for the score too when it can take them. Always the roll's key while the roll has the keyboard.</summary>
    public bool CopyNotes()
    {
        if (Model is null || screen is null)
        {
            return false;
        }

        var selected = SelectedNotes();
        var copied = RollOperations.Copy(screen.Score, Model, selected, out string skipped);
        if (copied.Count == 0)
        {
            // Only grace notes selected: both clipboards stay as they are.
            host.ShowMessage(skipped.Length > 0 ? skipped : NoNotesSelected);
            return true;
        }

        rollClipboard = copied;
        rollUncheckedCount = UncheckedNotes.CountAmong(screen.Score, screen.Review, selected.ToList());
        var scoreCopy = ClipboardContent.Copy(screen.Score, selected.ToList(), out _);
        if (scoreCopy is not null)
        {
            scoreCopy.UncheckedCount = rollUncheckedCount;
        }

        host.EditorClipboard = scoreCopy ?? host.EditorClipboard;
        editorCopyOfRoll = host.EditorClipboard;
        if (skipped.Length > 0)
        {
            host.ShowMessage(skipped);
        }

        return true;
    }

    /// <summary>Ctrl+X: Copy, then the selected notes are deleted as one undo step.</summary>
    public bool CutNotes()
    {
        if (Model is null || screen is null)
        {
            return false;
        }

        if (SelectedNotes().Count == 0)
        {
            host.ShowMessage(NoNotesSelected);
            return true;
        }

        CopyNotes();
        return ApplyKeyEdit(RollKeyEdits.Delete(Model, SelectedNotes(), KeyContext(), "Cut"));
    }

    /// <summary>
    /// Ctrl+V or the menu's Paste: the copied notes land at the tick (the Editor's cursor when null), as one undo step, and become the selection. When the
    /// score copied after the roll, its copy is pasted the score's way instead (one copy buffer, FR-E12): at the tick, else at the cursor.
    /// </summary>
    public bool PasteNotes(long? atTick)
    {
        if (Model is null || screen is null)
        {
            return false;
        }

        if (host.EditorClipboard is { } scoreCopy && !ReferenceEquals(scoreCopy, editorCopyOfRoll))
        {
            PasteScoreCopy(atTick);
            return true;
        }

        long tick = atTick ?? CursorTick();
        var step = GridStep;
        var made = RollOperations.PasteAt(Model, rollClipboard, tick, pitchShift: null, step.Ticks, step.Tuplet);
        if (made.Command is not { } command)
        {
            host.ShowMessage(made.Refusal);
            return true;
        }

        if (!ApplyToEditor(command))
        {
            return true;
        }

        ShowSkipped(command, made.Skipped);
        SayUnchecked(command, made.Skipped);
        RollFollow.RevealTicks(View, tick, tick);
        Repaint();
        return true;
    }

    // The score's paste goes to the cursor, so the cursor moves to the clicked place first and the place is shown afterwards.
    private void PasteScoreCopy(long? atTick)
    {
        if (atTick is { } clicked)
        {
            RollPlayLine.MoveCursorToTick(screen!, Model!.Time, ModelTrack, clicked, StaffIndex);
        }

        host.RunEditorAction(EditorAction.Paste);
        if (atTick is { } place)
        {
            RollFollow.RevealTicks(View, place, place);
            Repaint();
        }
    }

    // A paste takes no mark along; the sentence follows what the paste left out, so neither hides the other.
    private void SayUnchecked(RollChangeCommand command, string skipped)
    {
        string sentence = UncheckedNotes.Sentence(rollUncheckedCount, "song");
        if (sentence.Length == 0)
        {
            return;
        }

        host.ShowMessage(skipped.Length > 0 ? $"{RollEditorKeys.JoinedMessage(command.Notice, skipped)} {sentence}" : sentence);
    }

    // ----- Menus -----

    /// <summary>Apps or Shift+F10: the note menu for the selection, else the menu of empty space, at the first selected note (BR-GE37).</summary>
    public bool OpenMenuByKey()
    {
        if (Model is null || screen is null)
        {
            return false;
        }

        host.HoldForMenu();
        var selected = SelectedNotes();
        var first = selected.Select(Model.Find).OfType<RollNote>().OrderBy(note => note.Start).FirstOrDefault();
        var (x, y) = first is null
            ? (View.XOf(CursorTick()), RollViewport.RulerHeight + View.RowHeight)
            : (View.XOf(first.Start), View.YOf(first.Pitch) + View.RowHeight);
        MenuAnchor = View.PointInGrid(x, y);
        if (selected.Count > 0)
        {
            ShowNoteMenu(pasteTick: null);
        }
        else
        {
            ShowEmptyMenu(pasteTick: null);
        }

        return true;
    }

    /// <summary>The tick under the mouse at the last press, on the grid when the roll snaps; where a menu's Paste lands.</summary>
    private long MouseTick()
    {
        long tick = Math.Max(0, RollHitTest.At(Model!, View, lastPoint.X, lastPoint.Y).Tick);
        return SnapsToGrid && Model!.Time.BarCount > 0 ? RollGrid.Snap(Model.Time, tick, GridStep.ExactTicks) : tick;
    }

    /// <summary>The Editor's lines for the menu, where Copy, Cut, Paste and Select all are the roll's own (they work on the roll's notes and its clipboard).</summary>
    private List<RollMenuLine> MenuLines(bool onNote, long? pasteTick) =>
        host.RollMenuEntries(onNote).Select(entry => OwnLineFor(entry, pasteTick) ?? DrumAwareLine(entry)).ToList();

    /// <summary>The Editor's line for the entry, greyed out when the Editor has it off or the track in the roll cannot take it.</summary>
    private RollMenuLine DrumAwareLine(MenuEntry entry) =>
        RollMenuLine.From(entry) with { Children = entry.Children?.Select(DrumAwareLine).ToList(), IsEnabled = RollDrumMenu.IsLineOn(entry, TrackKind) };

    private RollTrackKind TrackKind
    {
        get
        {
            if (IsDrumTrack)
            {
                return RollTrackKind.Drums;
            }

            return StringsOfTrack(ModelTrack) is null ? RollTrackKind.Neither : RollTrackKind.Strings;
        }
    }

    private RollMenuLine? OwnLineFor(MenuEntry entry, long? pasteTick) => entry.Action switch
    {
        EditorAction.Copy => new RollMenuLine(entry.Label, entry.Shortcut, Run: () => CopyNotes()),
        EditorAction.Cut => new RollMenuLine(entry.Label, entry.Shortcut, Run: () => CutNotes()),
        EditorAction.Paste => new RollMenuLine(entry.Label, entry.Shortcut, Run: () => PasteNotes(pasteTick)),
        EditorAction.SelectAll => new RollMenuLine(entry.Label, entry.Shortcut, Run: () => SelectAllNotes()),
        _ => null,
    };

    // ----- Clicks -----

    /// <summary>
    /// A finished selection of the mouse. A plain click on the note that was clicked before, while the selection is one note of the same stack, selects
    /// the note underneath, and so on down the stack and back to the top (FR-C16). Every other selection is made as the gesture says.
    /// </summary>
    private void SelectFromClick(RollSelect select)
    {
        bool isPlainClick = select.Mode == SelectionMode.New && select.Items.Count == 1;
        // A gesture without a key of its own asks for New: the Editor's Select switch decides then (R2-B11-009).
        var mode = select.Mode == SelectionMode.New ? screen!.Selection.Mode : select.Mode;
        if (isPlainClick && mode == SelectionMode.New && NoteUnderneathOfRepeatedClick(select.Items[0]) is { } underneath)
        {
            sync?.PlaceCursorOn(underneath);
            host.SelectFromRoll([underneath], SelectionMode.New);
            return;
        }

        lastClickedTop = isPlainClick ? select.Items[0] : null;
        if (isPlainClick)
        {
            // FR-T04: clicking a note puts the score's cursor on it.
            sync?.PlaceCursorOn(select.Items[0]);
        }

        host.SelectFromRoll(select.Items, mode);
    }

    private SelectedItem? NoteUnderneathOfRepeatedClick(SelectedItem clicked)
    {
        if (Model is null || clicked != lastClickedTop)
        {
            return null;
        }

        var selected = SelectedNotes();
        var current = selected.Count == 1 ? Model.Find(selected.First()) : null;
        var top = Model.Find(clicked);
        bool isSameStack = current is not null && top is not null && current.Pitch == top.Pitch
            && current.Start < top.Start + top.SoundTicks && top.Start < current.Start + current.SoundTicks;
        return isSameStack ? RollHitTest.NoteBelowUnderClick(Model, View, lastPoint.X, clicked, current!.Item) : null;
    }
}
