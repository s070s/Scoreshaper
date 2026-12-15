namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Slides tool: the selected notes get one slide mark (shift, legato, in from below or above, out down or up), or lose
/// their slides (<see cref="SlideCommand"/>).
/// </summary>
public static class SlideTool
{
    private const string KindKey = "kind";

    private static readonly (string Words, SlideKind Kind)[] Kinds =
    [
        ("Shift slide", SlideKind.Shift),
        ("Legato slide", SlideKind.Legato),
        ("Slide in from below", SlideKind.InFromBelow),
        ("Slide in from above", SlideKind.InFromAbove),
        ("Slide out down", SlideKind.OutDown),
        ("Slide out up", SlideKind.OutUp),
        ("Remove slides", SlideKind.None),
    ];

    /// <summary>The settings of the Slides dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(KindKey, "Slide", Kinds[0].Words, [.. Kinds.Select(entry => entry.Words)])
            .WithKeys("shift", "legato", "in-from-below", "in-from-above", "out-down", "out-up", "none"),
    ];

    /// <summary>Sets the slide of the selected notes with the dialog settings, as one undo step. A success message names the beats that were skipped and left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new SlideCommand(screen.Selection.Items, Read(values)));

    /// <summary>The run of one Technique menu line: the selected notes get this slide at once, with no dialog, as one undo step.</summary>
    public static Func<EditorScreen, ToolValues, EditResult> RunKind(SlideKind kind) => (screen, _) => screen.Apply(new SlideCommand(screen.Selection.Items, kind));

    /// <summary>The sentence under the settings: how many notes are selected and what they get.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var notesByBeat = new Dictionary<AlphaTab.Model.Beat, List<AlphaTab.Model.Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        if (problem.Length > 0)
        {
            return problem;
        }

        int notes = notesByBeat.Values.Sum(beatNotes => beatNotes.Count);
        string what = Read(values) == SlideKind.None ? (notes == 1 ? "loses its slide" : "lose their slides") : $"{(notes == 1 ? "gets" : "get")} a {values.Text(KindKey).ToLowerInvariant()}";
        return $"{notes} {(notes == 1 ? "note" : "notes")} {what}.";
    }

    private static SlideKind Read(ToolValues values) => Array.Find(Kinds, entry => entry.Words == values.Text(KindKey)).Kind;
}
