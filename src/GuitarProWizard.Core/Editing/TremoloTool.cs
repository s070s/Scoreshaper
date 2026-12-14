using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Convert to Tremolo tool: the selected beats get Guitar Pro's tremolo picking mark at the chosen speed
/// (<see cref="TremoloCommand"/>).
/// </summary>
public static class TremoloTool
{
    private const string SpeedKey = "speed";

    private static readonly (string Words, Duration Speed)[] Speeds =
    [
        ("Eighth", Duration.Eighth),
        ("Sixteenth", Duration.Sixteenth),
        ("Thirty-second", Duration.ThirtySecond),
    ];

    /// <summary>The settings of the Convert to Tremolo dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(SpeedKey, "Speed", Speeds[1].Words, [.. Speeds.Select(entry => entry.Words)]).WithKeys("eighth", "sixteenth", "thirty-second"),
    ];

    /// <summary>Sets the tremolo picking of the selected beats with the dialog settings, as one undo step. A success message names the beats that were skipped and left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new TremoloCommand(screen.Selection.Items, Read(values)));

    /// <summary>The sentence under the settings: how many beats are selected and what they get.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var beats = new List<Beat>();
        string problem = ChordWriting.CollectBeats(screen.Score, screen.Selection.Items, beats);
        if (problem.Length > 0)
        {
            return problem;
        }

        int notes = beats.Count(beat => beat.Notes.Count > 0);
        return $"{notes} {(notes == 1 ? "beat gets" : "beats get")} tremolo picking in {values.Text(SpeedKey).ToLowerInvariant()} notes (a beat as short as that speed is only found when OK runs).";
    }

    /// <summary>The speed the settings name (the drum roll tool reads the same setting).</summary>
    internal static Duration Read(ToolValues values) => Array.Find(Speeds, entry => entry.Words == values.Text(SpeedKey)).Speed;
}
