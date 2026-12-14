using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's lane and ghost-note tools as score tools (<see cref="EditorTools"/>): Copy lane values (FR-K19) and Ghost note (FR-L02).
/// Each works on the selected notes of the active track as the roll edits it and is one undo step; the lane values are exact MIDI velocities, which a
/// Guitar Pro save rounds with one warning.
/// </summary>
public static class RollLaneTools
{
    public const string ActionKey = "action";

    private const string CopyChoice = "Copy the velocities of the selected notes";
    private const string PasteChoice = "Paste the velocities onto the selected notes";
    private const string CopiedSentence = "The velocities are copied.";
    private const string NothingCopied = "Copy the velocities of some notes first.";

    /// <summary>The setting of Copy lane values: copy the velocities of the selected notes, or paste them.</summary>
    public static IReadOnlyList<ToolField> CopyPasteFields { get; } = [ToolField.Choice(ActionKey, "What to do", CopyChoice, CopyChoice, PasteChoice).WithKeys("copy", "paste")];

    public static EditResult CopyOrPasteLaneValues(EditorScreen screen, ToolValues values) =>
        values.Text(ActionKey) == PasteChoice ? PasteLaneValues(screen) : CopyLaneValues(screen);

    /// <summary>Ghost note: the selected notes become ghost notes, or lose the mark when every one of them is a ghost note already.</summary>
    public static EditResult GhostNote(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        var notes = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model));
        if (notes.Count == 0)
        {
            return EditResult.Refused(RollOperationSupport.NoneSelected);
        }

        bool isOn = notes.Any(note => !note.IsGhost);
        return screen.Apply(new RollGhostNoteCommand([.. notes.Select(note => note.Item)], isOn));
    }

    /// <summary>The sentence under the Copy and paste settings: what the chosen action does to the selected notes.</summary>
    public static string PreviewCopyPaste(EditorScreen screen, ToolValues values)
    {
        int count = SelectedItems(screen).Count;
        if (count == 0)
        {
            return RollOperationSupport.NoneSelected;
        }

        if (values.Text(ActionKey) != PasteChoice)
        {
            return $"The velocities of {RollOperationSupport.Plural(count, "note")} are copied.";
        }

        int held = screen.LaneClipboard.Count;
        return held == 0 ? NothingCopied : $"{RollOperationSupport.Plural(count, "note")} get the {held} copied velocities, in time order.";
    }

    private static EditResult CopyLaneValues(EditorScreen screen)
    {
        var items = SelectedItems(screen);
        if (items.Count == 0)
        {
            return EditResult.Refused(RollOperationSupport.NoneSelected);
        }

        string problem = VelocityNotes.Collect(screen.Score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        screen.LaneClipboard = [.. notes.Select(VelocityNotes.Of)];
        return EditResult.Done([]) with { Message = CopiedSentence };
    }

    private static EditResult PasteLaneValues(EditorScreen screen)
    {
        if (screen.LaneClipboard.Count == 0)
        {
            return EditResult.Refused(NothingCopied);
        }

        var items = SelectedItems(screen);
        return items.Count == 0 ? EditResult.Refused(RollOperationSupport.NoneSelected) : screen.Apply(new PasteLaneValuesCommand(items, screen.LaneClipboard));
    }

    /// <summary>The notes the roll edits that are selected, as the items a command takes.</summary>
    private static List<SelectedItem> SelectedItems(EditorScreen screen)
    {
        var model = RollNoteTools.ModelOf(screen);
        return [.. RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model)).Select(note => note.Item)];
    }
}
