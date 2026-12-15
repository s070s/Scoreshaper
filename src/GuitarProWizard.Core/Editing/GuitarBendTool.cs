using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Bend dialog: a kind (bend, bend and release, pre-bend, pre-bend and release, release, hold) and a height in tones (<see cref="GuitarBendCommand"/>), or "No bend" to take the bends off (the roll's Remove bends).</summary>
public static class GuitarBendTool
{
    private const string TypeKey = "type";
    private const string HeightKey = "height";
    private const int SlightBend = 1;
    private const string NoBend = "No bend";

    /// <summary>The id of the tool Shape in piano roll, listed under Bend in the Technique menu.</summary>
    public const string ShapeInRollId = "shape-bend-in-roll";

    /// <summary>The settings of the Bend dialog: the kind, and its height (a release and a hold take theirs from the bend before them).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(TypeKey, "Type", GuitarBendKind.Bend.Name, [.. GuitarBendKind.All.Select(kind => kind.Name), NoBend]).WithKeys("bend", "bend-release", "pre-bend", "pre-bend-release", "release", "hold", "unison", "none"),
        ToolField.Choice(HeightKey, "Height", HeightWords(GuitarBendSettings.Default.Quarters), [.. GuitarBendSettings.Heights.Select(HeightWords)]).WithKeys([.. GuitarBendSettings.Heights.Select(quarters => $"quarters{quarters}")])
            .Explained("How far the note is bent up, in tones. A pre-bend is 1/2, 1 or 1 1/2 tones; for other heights use the Point tool in the roll.")
            .ShownOnlyWhen(values => !HasNoHeight(values)),
    ];

    /// <summary>Gives the selected notes the bend of the dialog, as one undo step. A success message names the beats that were skipped and left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => values.Text(TypeKey) == NoBend
        ? screen.Apply(new RollCurveClearCommand(screen.Selection.Items, RollCurveClear.Bends))
        : screen.Apply(new GuitarBendCommand(screen.Selection.Items, Read(values)));

    /// <summary>Shape in piano roll (the Bend lines of the Technique menu): the cursor goes to the first selected note and the roll opens on it with the Point tool, so a point of its bend can be dragged; each drag is one undo step and repaints its bar.</summary>
    public static EditResult ShapeInRoll(EditorScreen screen, ToolValues values)
    {
        var item = screen.Selection.Items.FirstOrDefault(selected => !selected.IsWholeBeat);
        var beat = item is null ? null : Selection.Find(screen.Score, item.Position);
        if (beat is null)
        {
            return EditResult.Refused("Select a note to shape its bend.");
        }

        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return EditResult.Refused("A drum track has no bends.");
        }

        if (!staff.IsStringed)
        {
            return EditResult.Refused("A keyboard track has no strings, so it has no bends.");
        }

        if (screen.RollView is not { } roll)
        {
            return EditResult.Refused(RollViewTools.ShowRollFirst);
        }

        screen.Cursor.MoveTo(beat, screen.Cursor.Kind, null, null);
        return roll.ShapeBendInRoll();
    }

    /// <summary>"Slight bend (1/4 tone)", "1/2 tone", "1 1/2 tones": a height in quarter tones, in words.</summary>
    public static string HeightWords(int quarters) => quarters == SlightBend ? $"Slight bend ({WhammyTool.ToneWords(quarters)})" : WhammyTool.ToneWords(quarters);

    /// <summary>A release and a hold take their height from the bend before them, a unison bend from the gap between its two notes, and No bend has none.</summary>
    private static bool HasNoHeight(ToolValues values) =>
        values.Text(TypeKey) == NoBend || GuitarBendKind.All.FirstOrDefault(kind => kind.Name == values.Text(TypeKey)) is { IsContinuation: true } or { IsUnison: true };

    private static GuitarBendSettings Read(ToolValues values)
    {
        var kind = GuitarBendKind.All.FirstOrDefault(entry => entry.Name == values.Text(TypeKey));
        int quarters = GuitarBendSettings.Heights.FirstOrDefault(entry => HeightWords(entry) == values.Text(HeightKey), GuitarBendSettings.Default.Quarters);
        return new GuitarBendSettings(kind, quarters);
    }
}
