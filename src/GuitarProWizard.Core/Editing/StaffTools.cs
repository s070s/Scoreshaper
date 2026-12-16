namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Double staff… tool (Tools menu, Drums and tracks): a keyboard track with one staff or two, split at one pitch.</summary>
public static class StaffTools
{
    public const string StavesKey = "staves";
    public const string PitchKey = "pitch";
    public const string OneChoice = "One staff";
    public const string TwoChoice = "Two staves";

    private const string DefaultSplitPitch = "C4";

    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(StavesKey, "Staves", TwoChoice, OneChoice, TwoChoice).WithKeys("one", "two")
            .Explained("Two staves: a piano-style double staff joined by a brace, upper staff with a treble clef and lower staff with a bass clef. One staff: both staves go back into one."),
        ToolField.Pitch(PitchKey, "Split at", DefaultSplitPitch).ShownOnlyWhen(StavesKey, TwoChoice)
            .Explained("The notes from this pitch up stay in the upper staff, the notes below it go to the lower staff. Middle C is C4."),
    ];

    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new SetStavesCommand(screen.Cursor.Track, values.Text(StavesKey) == TwoChoice, values.Pitch(PitchKey)));
}
