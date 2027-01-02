using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Transpose diatonically tool: the selected notes move by scale steps (<see cref="DiatonicStep"/>,
/// <see cref="TransposeDiatonicallyCommand"/>); two steps are a third. The scale and root are chosen as in <see cref="ScaleRemapTool"/>:
/// a name from the scale table or Custom, and a note name or the song's key.
/// </summary>
public static class DiatonicTransposeTool
{
    private const string StepsKey = "steps";
    private const string ScaleKey = "scale";
    private const string RootKey = "root";
    private const string CustomKey = "custom";
    private const string OutsideKey = "outside";
    private const int DefaultSteps = 2;
    private const int MostSteps = 14;

    /// <summary>The settings of the Transpose diatonically tool dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(StepsKey, "Scale steps", DefaultSteps, -MostSteps, MostSteps).Explained("A negative number moves down."),
        ToolField.Choice(ScaleKey, "Scale", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.ScaleNames).NamesAreData(),
        ToolField.Choice(RootKey, "Root note", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.RootChoices).WithKeys(ScaleRemapTool.RootKeys),
        ToolField.NoteSet(CustomKey, "Custom notes", ScaleRemapTool.MajorScaleMask).Explained(ScaleRemapTool.CustomNotesHint).ShownOnlyWhen(ScaleKey, ScaleTable.CustomName),
        ToolField.Choice(OutsideKey, "Notes outside the scale first go", nameof(OutsideDirection.Up), nameof(OutsideDirection.Up), nameof(OutsideDirection.Down)).WithKeys("up", "down"),
        FollowMaps.Field(MapKinds.Scale),
    ];

    /// <summary>Moves the selected notes with the dialog settings, as one undo step. A success message names the beats that were skipped.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var (scales, steps, outside) = Read(screen, values);
        return screen.Apply(new TransposeDiatonicallyCommand(screen.Selection.Items, scales, steps, outside));
    }

    /// <summary>The sentence under the settings: how many selected notes change pitch and which beats cannot take it.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var (scales, steps, outside) = Read(screen, values);
        return new TransposeDiatonicallyCommand(screen.Selection.Items, scales, steps, outside).Preview(screen.Score).ChangingSentence();
    }

    private static (NoteScales Scales, int Steps, OutsideDirection Outside) Read(EditorScreen screen, ToolValues values) =>
        (ScaleRemapTool.ReadScales(screen, values, ScaleKey, RootKey, CustomKey), values.Int(StepsKey), Enum.Parse<OutsideDirection>(values.Text(OutsideKey)));
}
