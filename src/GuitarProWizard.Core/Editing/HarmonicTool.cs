using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Harmonic dialog: the selected notes get the chosen harmonic kind, or lose their harmonics (<see cref="HarmonicCommand"/>).</summary>
public static class HarmonicTool
{
    private const string TypeKey = "type";
    private const string FretKey = "fret";
    private const int LowestTouchFret = 3;
    private const int HighestTouchFret = 24;

    private static readonly (string Words, HarmonicType Kind)[] Kinds =
    [
        ("Natural", HarmonicType.Natural),
        ("Artificial", HarmonicType.Artificial),
        ("Pinch", HarmonicType.Pinch),
        ("Tapped", HarmonicType.Tap),
        ("Semi", HarmonicType.Semi),
        ("Feedback", HarmonicType.Feedback),
        ("None", HarmonicType.None),
    ];

    /// <summary>The settings of the Harmonic dialog: the kind, and for an artificial or tapped harmonic the touch fret above the note (12 rings an octave up).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(TypeKey, "Type", Kinds[0].Words, [.. Kinds.Select(entry => entry.Words)]).WithKeys("natural", "artificial", "pinch", "tapped", "semi", "feedback", "none"),
        ToolField.Number(FretKey, "Fret", HarmonicCommand.OctaveTouch, LowestTouchFret, HighestTouchFret)
            .Explained("How many frets above the note the string is touched. The note keeps its pitch where another fret rings it, else it sounds higher.")
            .ShownOnlyWhen(TypeKey, "Artificial", "Tapped"),
    ];

    /// <summary>Sets the harmonic of the selected notes with the dialog settings, as one undo step. A success message names the beats that were skipped and left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var kind = Array.Find(Kinds, entry => entry.Words == values.Text(TypeKey)).Kind;
        return screen.Apply(new HarmonicCommand(screen.Selection.Items, kind, values.Int(FretKey)));
    }
}
