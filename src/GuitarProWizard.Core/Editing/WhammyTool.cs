namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Whammy bar dialog: a shape (dive, dip, rise, scoop, slack) and its height, or None to take the whammy bar off (<see cref="WhammyCommand"/>).</summary>
public static class WhammyTool
{
    private const string TypeKey = "type";
    private const string HeightKey = "height";
    private const string None = "None";
    private const int QuartersPerTone = 4;

    private static readonly int[] Heights = [.. Enumerable.Range(WhammySettings.LowestQuarters, WhammySettings.HighestQuarters - WhammySettings.LowestQuarters + 1).Where(quarters => quarters != 0)];

    /// <summary>The settings of the Whammy bar dialog: the type (Continue keeps the height the beat before ended at), and its height (down to 3 tones below the note and up to 1 tone above it).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(TypeKey, "Type", WhammyKind.Dive.Name, [.. WhammyKind.All.Select(kind => kind.Name), None]).WithKeys("dive", "dip", "rise", "scoop", "slack", "continue", "none"),
        ToolField.Choice(HeightKey, "Height", HeightWords(WhammySettings.Default.Quarters), [.. Heights.Select(HeightWords)]).WithKeys([.. Heights.Select(quarters => $"quarters{quarters}")])
            .Explained("How far the bar goes from the note's pitch, in tones.")
            .ShownOnlyWhen(values => values.Text(TypeKey) != None && values.Text(TypeKey) != WhammyKind.Continue.Name),
    ];

    /// <summary>Gives the beats of the selected notes the whammy bar of the dialog, or takes it off, as one undo step. A success message names the beats that were skipped and left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new WhammyCommand(screen.Selection.Items, Read(values)));

    /// <summary>"Down 1 tone", "Up 1/4 tone", "Down 1 1/2 tones": the height in quarter tones, in words.</summary>
    public static string HeightWords(int quarters) => $"{(quarters < 0 ? "Down" : "Up")} {ToneWords(Math.Abs(quarters))}";

    /// <summary>"1/4 tone", "1 tone", "1 1/2 tones": a size in quarter tones, in tones as fractions (the Bend dialog lists its heights the same way).</summary>
    public static string ToneWords(int size)
    {
        int whole = size / QuartersPerTone;
        string fraction = (size % QuartersPerTone) switch
        {
            1 => "1/4",
            2 => "1/2",
            3 => "3/4",
            _ => "",
        };
        string amount = whole == 0 ? fraction : fraction.Length == 0 ? $"{whole}" : $"{whole} {fraction}";
        string unit = size > QuartersPerTone ? "tones" : "tone";
        return $"{amount} {unit}";
    }

    private static WhammySettings Read(ToolValues values)
    {
        var kind = WhammyKind.All.FirstOrDefault(entry => entry.Name == values.Text(TypeKey));
        int quarters = Heights.FirstOrDefault(entry => HeightWords(entry) == values.Text(HeightKey), WhammySettings.Default.Quarters);
        return new WhammySettings(kind, quarters);
    }
}
