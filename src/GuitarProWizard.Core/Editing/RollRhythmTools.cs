using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's rhythm and grace-note tools (FR-H11 Chop notes, FR-H08 Groove and swing, FR-Q20 Add grace note) as score tools (<see cref="EditorTools"/>).
/// Like <see cref="RollNoteTools"/>, each works on the selected notes of the active track as the roll edits it (the cursor's staff and voice) and is one undo step;
/// Groove and swing works on the whole track when nothing is selected. Notes of other tracks and grace notes are left.
/// </summary>
public static class RollRhythmTools
{
    private const string PartsKey = "parts";
    private const string SwingKey = "swingAmount";
    private const string UnitKey = "unit";
    private const string AccentKey = "accent";
    private const string FeelKey = "feel";

    private const int DefaultParts = 2;
    private const int DefaultSwing = SwingMarks.Straight;
    private const int DefaultAccent = 0;

    private const string EighthsChoice = "1/8";
    private const string SixteenthsChoice = "1/16";
    private const string EvenChoice = "On the beat";
    private const string LaidBackChoice = "Laid back";
    private const string PushingChoice = "Pushing";

    /// <summary>The settings of Chop notes: how many even parts each selected note is cut into.</summary>
    public static IReadOnlyList<ToolField> ChopFields { get; } =
        [ToolField.Number(PartsKey, "Parts", DefaultParts, RollOperations.FewestChopParts, RollOperations.MostChopParts)];

    /// <summary>The settings of Groove and swing: the swing and the unit it swings, the accent on the beat and the feel of the whole part.</summary>
    public static IReadOnlyList<ToolField> GrooveFields { get; } =
    [
        ToolField.Number(SwingKey, "Swing amount (%)", DefaultSwing, SwingMarks.Straight, SwingMarks.Hardest).Explained("50 is straight."),
        ToolField.Choice(UnitKey, "Swing the off-beat", EighthsChoice, EighthsChoice, SixteenthsChoice).WithKeys("eighths", "sixteenths"),
        ToolField.Number(AccentKey, "Accent on the beat", DefaultAccent, 0, GrooveCommand.MostAccent).Explained("The velocity added on the beat."),
        ToolField.Choice(FeelKey, "Feel", EvenChoice, EvenChoice, LaidBackChoice, PushingChoice).WithKeys("even", "laid-back", "pushing"),
    ];

    public static EditResult ChopNotes(EditorScreen screen, ToolValues values) =>
        RollNoteTools.Run(screen, (model, selection) => RollOperations.Chop(screen.Score, model, selection, values.Int(PartsKey)));

    /// <summary>Groove and swing: the selected notes of the roll, or every note of the track when none is selected (the notes the roll can time).</summary>
    public static EditResult GrooveAndSwing(EditorScreen screen, ToolValues values)
    {
        var items = GrooveItems(screen, out _);
        var command = new GrooveCommand(items, UnitOf(values), values.Int(SwingKey), values.Int(AccentKey), FeelOf(values));
        return screen.Apply(command);
    }

    /// <summary>Add grace note: a grace beat with a note a semitone below goes before each selected note; the new grace notes are the selection afterwards.</summary>
    public static EditResult AddGraceNote(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        var notes = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model));
        if (notes.Count == 0)
        {
            return EditResult.Refused(RollOperationSupport.NoneSelected);
        }

        var command = new GraceNoteCommand([.. notes.Select(note => note.Item)]);
        var result = screen.Apply(command);
        if (!result.Success)
        {
            return result;
        }

        screen.Selection.Clear();
        screen.Selection.Combine(screen.Score, command.Placed, SelectionCombine.Add);
        return result;
    }

    /// <summary>The sentence under the Chop settings: how many notes are cut into how many parts.</summary>
    public static string PreviewChop(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        int count = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model)).Count;
        return count == 0 ? RollOperationSupport.NoneSelected : $"{RollOperationSupport.Plural(count, "note", "is", "are")} cut into {values.Int(PartsKey)} even parts each.";
    }

    /// <summary>The sentence under the Groove settings: how many notes the groove reaches, and whether that is the selection or the whole track.</summary>
    public static string PreviewGroove(EditorScreen screen, ToolValues values)
    {
        var items = GrooveItems(screen, out bool isWholeTrack);
        string where = isWholeTrack ? "the whole track" : "the selection";
        return items.Count == 0
            ? "This track has no notes."
            : $"{RollOperationSupport.Plural(items.Count, "note")} of {where} {RollOperationSupport.Verb(items.Count, "gets", "get")} {values.Int(SwingKey)}% swing, accent {values.Int(AccentKey)} and the feel: {values.Text(FeelKey).ToLowerInvariant()}.";
    }

    /// <summary>The selected notes of the roll, else every note of the track; grace notes (no time of their own) are left out.</summary>
    private static List<SelectedItem> GrooveItems(EditorScreen screen, out bool isWholeTrack)
    {
        var model = RollNoteTools.ModelOf(screen);
        var selected = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model));
        isWholeTrack = selected.Count == 0;
        var notes = isWholeTrack ? RollOperationSupport.EditedNotes(model) : selected;
        return [.. notes.Where(note => !note.IsGrace).Select(note => note.Item)];
    }

    private static SwingUnit UnitOf(ToolValues values) => values.Text(UnitKey) == SixteenthsChoice ? SwingUnit.Sixteenth : SwingUnit.Eighth;

    private static GrooveFeel FeelOf(ToolValues values) => values.Text(FeelKey) switch
    {
        LaidBackChoice => GrooveFeel.LaidBack,
        PushingChoice => GrooveFeel.Pushing,
        _ => GrooveFeel.Even,
    };
}
