using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Change durations tool: the selected notes get one sound length or a percentage of the length they sound now,
/// stopping at the next note or running past it (<see cref="ChangeDurationCommand"/>).
/// </summary>
public static class ChangeDurationTool
{
    private const string ModeKey = "mode";
    private const string LengthKey = "length";
    private const string PercentKey = "percent";
    private const string OverlapKey = "overlap";
    private const string LengthChoice = "Set to a length";
    private const string PercentChoice = "Scale by percent";
    private const string DefaultLength = "1/8";
    private const int DefaultPercent = 50;
    private const int MostPercent = 1000;
    private const int HalfDivisor = 2;

    private static readonly string[] LengthNames = ["1/1", "1/2", .. QuantizeGrid.Names];

    /// <summary>The settings of the Change durations dialog. Which of the length and the percent counts follows the first choice.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(ModeKey, "Change by", LengthChoice, LengthChoice, PercentChoice).WithKeys("length", "percent"),
        ToolField.Choice(LengthKey, "Length", DefaultLength, LengthNames).NamesAreData().ShownOnlyWhen(ModeKey, LengthChoice),
        ToolField.Number(PercentKey, "Percent", DefaultPercent, 1, MostPercent).ShownOnlyWhen(ModeKey, PercentChoice),
        ToolField.Toggle(OverlapKey, "Let the sound overlap the next note", false),
    ];

    /// <summary>Changes the sound lengths of the selected notes, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        int amount = IsPercent(values) ? values.Int(PercentKey) : Ticks(values.Text(LengthKey));
        return screen.Apply(new ChangeDurationCommand(screen.Selection.Items, IsPercent(values), amount, values.Flag(OverlapKey)));
    }

    /// <summary>The sentence under the settings: what happens to how many notes.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        bool isOne = notes.Count == 1;
        string sound = isOne ? "sounds" : "sound";
        string what = IsPercent(values) ? $"{sound} {values.Int(PercentKey)}% as long" : $"{sound} {values.Text(LengthKey)} long";
        string stop = isOne ? "and stops at the next note" : "and stop at the next note";
        string end = values.Flag(OverlapKey) ? "and may overlap the next note" : stop;
        return $"{Counts.Of(notes.Count, "note")} {what}, {end}.";
    }

    private static bool IsPercent(ToolValues values) => values.Text(ModeKey) == PercentChoice;

    /// <summary>The length of a name of the list in ticks.</summary>
    private static int Ticks(string name) => name switch
    {
        "1/1" => BeatChunker.TicksPerWhole,
        "1/2" => BeatChunker.TicksPerWhole / HalfDivisor,
        _ => QuantizeGrid.Ticks(name),
    };
}
