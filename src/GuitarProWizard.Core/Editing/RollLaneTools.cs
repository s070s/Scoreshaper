using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's lane and ghost-note tools as score tools (<see cref="EditorTools"/>): Copy lane values and Paste lane values (FR-K19) and Ghost note (FR-L02).
/// The lane values work on the selected notes the roll edits, Ghost note on every selected note; each is one undo step; the lane values are exact MIDI velocities, which a
/// Guitar Pro save rounds with one warning.
/// </summary>
public static class RollLaneTools
{
    public const string CopyId = "copy-lane-values";
    public const string PasteId = "paste-lane-values";

    /// <summary>Said when Paste lane values has nothing to paste: its menu line is greyed out with it as the reason.</summary>
    public const string NothingCopied = "Copy the velocities of some notes first.";

    private const string CopiedSentence = "The velocities are copied.";

    /// <summary>Ghost note: the selected notes become ghost notes, or lose the mark when every one of them is a ghost note already.</summary>
    public static EditResult GhostNote(EditorScreen screen, ToolValues values)
    {
        var marked = MarkedNotes.Of(screen, TiePiece.First, MarkStaff.Any);
        if (marked.Refusal.Length > 0)
        {
            return EditResult.Refused(marked.Refusal);
        }

        bool isOn = marked.Notes.Any(note => !HasGhost(note));
        return marked.Apply(screen, new RollGhostNoteCommand(MarkedNotes.ItemsOf(marked.Notes), isOn));
    }

    /// <summary>Whether Ghost note would take the mark off: the menu then says Remove.</summary>
    public static bool HasGhostAlready(EditorScreen screen, IReadOnlyList<SelectedItem> items)
    {
        var marked = MarkedNotes.Of(screen, TiePiece.First, MarkStaff.Any, items: items);
        return marked.Refusal.Length == 0 && marked.Notes.All(HasGhost);
    }

    // A ghost note on a held part only counts too, so one click takes it off.
    private static bool HasGhost(AlphaTab.Model.Note note) => SkipRules.TieOf(note).Any(part => part.IsGhost);

    /// <summary>Copy lane values: keeps the velocities of the selected notes, in time order, for Paste lane values.</summary>
    public static EditResult CopyLaneValues(EditorScreen screen, ToolValues values)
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

    /// <summary>Paste lane values: the copied velocities, in time order, onto the selected notes; they start again when there are more notes than values.</summary>
    public static EditResult PasteLaneValues(EditorScreen screen, ToolValues values)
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
