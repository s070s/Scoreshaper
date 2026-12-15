namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Bend dialog: a kind (bend, bend and release, pre-bend, pre-bend and release, release, hold) and a height in tones (<see cref="GuitarBendCommand"/>).</summary>
public static class GuitarBendTool
{
    private const string TypeKey = "type";
    private const string HeightKey = "height";
    private const int SlightBend = 1;

    /// <summary>The settings of the Bend dialog: the kind, and its height (a release and a hold take theirs from the bend before them).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(TypeKey, "Type", GuitarBendKind.Bend.Name, [.. GuitarBendKind.All.Select(kind => kind.Name)]).WithKeys("bend", "bend-release", "pre-bend", "pre-bend-release", "release", "hold"),
        ToolField.Choice(HeightKey, "Height", HeightWords(GuitarBendSettings.Default.Quarters), [.. GuitarBendSettings.Heights.Select(HeightWords)]).WithKeys([.. GuitarBendSettings.Heights.Select(quarters => $"quarters{quarters}")])
            .Explained("How far the note is bent up, in tones. A pre-bend is 1/2, 1 or 1 1/2 tones; for other heights use the Point tool in the roll.")
            .ShownOnlyWhen(values => !IsContinuation(values)),
    ];

    /// <summary>Gives the selected notes the bend of the dialog, as one undo step. A success message names the beats that were skipped and left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new GuitarBendCommand(screen.Selection.Items, Read(values)));

    /// <summary>"Slight bend (1/4 tone)", "1/2 tone", "1 1/2 tones": a height in quarter tones, in words.</summary>
    public static string HeightWords(int quarters) => quarters == SlightBend ? $"Slight bend ({WhammyTool.ToneWords(quarters)})" : WhammyTool.ToneWords(quarters);

    private static bool IsContinuation(ToolValues values) => GuitarBendKind.All.FirstOrDefault(kind => kind.Name == values.Text(TypeKey))?.IsContinuation == true;

    private static GuitarBendSettings Read(ToolValues values)
    {
        var kind = GuitarBendKind.All.FirstOrDefault(entry => entry.Name == values.Text(TypeKey));
        int quarters = GuitarBendSettings.Heights.FirstOrDefault(entry => HeightWords(entry) == values.Text(HeightKey), GuitarBendSettings.Default.Quarters);
        return new GuitarBendSettings(kind, quarters);
    }
}
