using System.Globalization;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Split notes tool: where the notes are cut, and whether the pieces are attacked again or tied (<see cref="SplitNotesCommand"/>).</summary>
public static class SplitNotesTool
{
    private const string PlaceKey = "place";
    private const string GridKey = "grid";
    private const string PiecesKey = "pieces";
    private const string CursorChoice = "At the cursor (over another voice)";
    private const string BeatsChoice = "At every beat";
    private const string GridChoice = "At every subdivision";
    private const string AttackChoice = "Played again";
    private const string TiedChoice = "Tied";
    private const string DefaultGrid = "1/8";
    private const int PlainGridCount = 5;
    private const string CursorProblem = "Place the cursor on a beat first.";

    /// <summary>The settings of the Split notes dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(PlaceKey, "Split at", BeatsChoice, BeatsChoice, GridChoice, CursorChoice).WithKeys("beats", "grid", "cursor"),
        ToolField.Choice(GridKey, "Subdivision", DefaultGrid, [.. QuantizeGrid.Names.Take(PlainGridCount)]).WithKeys([.. QuantizeGrid.Keys.Take(PlainGridCount)]).ShownOnlyWhen(PlaceKey, GridChoice),
        ToolField.Choice(PiecesKey, "Pieces", AttackChoice, AttackChoice, TiedChoice).WithKeys("attack", "tied"),
    ];

    /// <summary>Splits the selected notes, as one undo step. A success message names the beats that could not be cut.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var place = PlaceOf(values);
        double cursorTick = CursorTick(screen);
        if (place == SplitPlace.Cursor && cursorTick < 0)
        {
            return EditResult.Refused(CursorProblem);
        }

        return screen.Apply(CommandFor(screen, values));
    }

    private static SplitNotesCommand CommandFor(EditorScreen screen, ToolValues values) =>
        new(screen.Selection.Items, PlaceOf(values), QuantizeGrid.Ticks(values.Text(GridKey)), CursorTick(screen), values.Text(PiecesKey) == TiedChoice);

    /// <summary>The sentence under the settings: how many notes are cut where and how the pieces are written, or why none is.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        if (screen.Selection.IsEmpty)
        {
            return "Select the notes to split first.";
        }

        var place = PlaceOf(values);
        if (place == SplitPlace.Cursor && CursorTick(screen) < 0)
        {
            return CursorProblem;
        }

        var command = CommandFor(screen, values);
        int cutNotes = command.CountCutNotes(screen.Score, out string problem);
        if (cutNotes == 0)
        {
            return problem.Length > 0 ? problem : command.NothingToCut;
        }

        string where = place switch
        {
            SplitPlace.Cursor => "at the cursor",
            SplitPlace.Beats => "at every beat",
            _ => $"at every {values.Text(GridKey)}",
        };
        string pieces = values.Text(PiecesKey) == TiedChoice ? "tied to each other" : "attacked again";
        string counted = cutNotes == 1 ? "1 selected note is" : $"{cutNotes.ToString(CultureInfo.InvariantCulture)} selected notes are";
        return $"{counted} cut {where}; the pieces are {pieces}.";
    }

    private static SplitPlace PlaceOf(ToolValues values) => values.Text(PlaceKey) switch
    {
        BeatsChoice => SplitPlace.Beats,
        GridChoice => SplitPlace.Subdivision,
        _ => SplitPlace.Cursor,
    };

    /// <summary>The song position in ticks of the beat under the cursor; -1 when the cursor is on no beat.</summary>
    private static double CursorTick(EditorScreen screen) =>
        screen.Cursor.CurrentBeat is { } beat ? beat.Voice.Bar.MasterBar.Start + TupletTime.WrittenSpan(beat).Start : -1;
}
