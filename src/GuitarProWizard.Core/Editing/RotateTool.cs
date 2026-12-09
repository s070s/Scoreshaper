using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Rotate Selection tool: the selected pitches turn round over the rhythm that stays
/// (<see cref="RotatePitchesCommand"/>). A positive number moves every pitch that many beats later (the last pitch comes round to the first), a negative one earlier.
/// </summary>
public static class RotateTool
{
    private const string PlacesKey = "places";
    private const int MostPlaces = 999;

    /// <summary>The settings of the Rotate Selection tool dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(PlacesKey, "Places (negative = back)", 1, -MostPlaces, MostPlaces),
    ];

    /// <summary>Rotates the selected pitches by the dialog's number of places, as one undo step. A success message names the beats that were skipped.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new RotatePitchesCommand(screen.Selection.Items, values.Int(PlacesKey)));

    /// <summary>The sentence under the settings: how many beats the rotation covers (a beat without a playable place is only found when OK runs).</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        if (problem.Length > 0)
        {
            return problem;
        }

        int places = values.Int(PlacesKey);
        int count = notesByBeat.Count;
        return $"{count} {(count == 1 ? "beat turns" : "beats turn")} round by {Math.Abs(places)} {(Math.Abs(places) == 1 ? "place" : "places")} {(places < 0 ? "back" : "forward")}.";
    }
}
