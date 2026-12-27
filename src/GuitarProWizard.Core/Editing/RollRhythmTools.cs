using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's rhythm and grace-note tools (FR-H11 Chop notes, FR-H08 Groove and swing, FR-Q20 Add grace note) as score tools (<see cref="EditorTools"/>).
/// Like <see cref="RollNoteTools"/>, Chop and Add grace note work on the selected notes of the active track as the roll edits it (the cursor's staff and voice)
/// and are one undo step each. Groove and swing takes the selected notes of the track in any staff and voice, or the whole track when nothing is selected.
/// Notes of other tracks and grace notes are left.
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
        ToolField.Number(SwingKey, "Swing amount (%)", DefaultSwing, SwingMarks.Straight, SwingMarks.Hardest).Explained("50 leaves the swing as it is."),
        ToolField.Choice(UnitKey, "Swing the off-beat", EighthsChoice, EighthsChoice, SixteenthsChoice).WithKeys("eighths", "sixteenths"),
        ToolField.Number(AccentKey, "Accent on the beat", DefaultAccent, 0, GrooveCommand.MostAccent).Explained("The velocity added on the beat."),
        ToolField.Choice(FeelKey, "Feel", EvenChoice, EvenChoice, LaidBackChoice, PushingChoice).WithKeys("even", "laid-back", "pushing"),
    ];

    public static EditResult ChopNotes(EditorScreen screen, ToolValues values) =>
        RollNoteTools.Run(screen, (model, selection) => RollOperations.Chop(screen.Score, model, selection, values.Int(PartsKey)));

    /// <summary>Groove and swing: the selected notes of the track, or every note of the track when none is selected.</summary>
    public static EditResult GrooveAndSwing(EditorScreen screen, ToolValues values)
    {
        var items = GrooveItems(screen, out _, out string nothingToDo);
        if (items.Count == 0)
        {
            return EditResult.Refused(nothingToDo);
        }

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
        var items = GrooveItems(screen, out bool isWholeTrack, out string nothingToDo);
        string where = isWholeTrack ? "the whole track" : "the selection";
        // 50 leaves the swing alone, so it is not named.
        string swing = values.Int(SwingKey) == SwingMarks.Straight ? "" : $"{values.Int(SwingKey)}% swing, ";
        return items.Count == 0
            ? nothingToDo
            : $"{RollOperationSupport.Plural(items.Count, "note")} of {where} {RollOperationSupport.Verb(items.Count, "gets", "get")} {swing}accent {values.Int(AccentKey)} and the feel: {values.Text(FeelKey).ToLowerInvariant()}.";
    }

    /// <summary>
    /// The selected notes of the active track, else every note of all its staves and voices; grace notes (no time of their own) are left out and a tied
    /// note counts once. With none, <paramref name="nothingToDo"/> says why.
    /// </summary>
    private static List<SelectedItem> GrooveItems(EditorScreen screen, out bool isWholeTrack, out string nothingToDo)
    {
        var selected = screen.Selection.Items.Where(item => item.Position.Track == screen.ActiveTrack).ToList();
        isWholeTrack = selected.Count == 0;
        var notes = isWholeTrack
            ? AllNotesOf(screen.Score.Tracks[screen.ActiveTrack])
            : selected.SelectMany(item => NotesOf(screen.Score, item)).ToList();
        var items = notes.Where(note => note.Beat.GraceType == GraceType.None).Select(ItemOfFirstPart).Distinct().ToList();

        string nothingSelected = notes.Count > 0 ? "Select the main notes: a grace note follows its main note." : RollOperationSupport.NoneSelected;
        nothingToDo = isWholeTrack ? "This track has no notes." : nothingSelected;
        return items;
    }

    private static List<Note> AllNotesOf(Track track) =>
        [.. track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)];

    private static IEnumerable<Note> NotesOf(Score score, SelectedItem item)
    {
        var beat = Selection.Find(score, item.Position);
        if (beat is null)
        {
            return [];
        }

        if (item.NoteKey is not { } key)
        {
            return beat.Notes;
        }

        return Selection.NoteByKey(beat, key) is { } note ? [note] : [];
    }

    private static SelectedItem ItemOfFirstPart(Note note)
    {
        var first = note.IsTieDestination ? SkipRules.FirstOfTie(note) : note;
        return new SelectedItem(BeatPosition.Of(first.Beat), Selection.NoteKey(first));
    }

    private static SwingUnit UnitOf(ToolValues values) => values.Text(UnitKey) == SixteenthsChoice ? SwingUnit.Sixteenth : SwingUnit.Eighth;

    private static GrooveFeel FeelOf(ToolValues values) => values.Text(FeelKey) switch
    {
        LaidBackChoice => GrooveFeel.LaidBack,
        PushingChoice => GrooveFeel.Pushing,
        _ => GrooveFeel.Even,
    };
}
