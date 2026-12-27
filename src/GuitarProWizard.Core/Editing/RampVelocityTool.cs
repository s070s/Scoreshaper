using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Velocity ramp tool: a crescendo or decrescendo over the selected notes, from a start to an end velocity,
/// straight or curved, blended with the current velocities by an influence percent (<see cref="RampVelocityCommand"/>).
/// </summary>
public static class RampVelocityTool
{
    private const string StartKey = "start";
    private const string EndKey = "end";
    private const string CurveKey = "curve";
    private const string InfluenceKey = "influence";
    private const string StraightChoice = "Straight";
    private const string SlowStartChoice = "Slow start";
    private const string FastStartChoice = "Fast start";
    private const int DefaultStart = 40;
    private const int DefaultEnd = 110;
    private const int FullInfluence = 100;

    /// <summary>The settings of the Velocity ramp dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(StartKey, "Start velocity", DefaultStart, NotePerformance.MinVelocity, NotePerformance.MaxVelocity),
        ToolField.Number(EndKey, "End velocity", DefaultEnd, NotePerformance.MinVelocity, NotePerformance.MaxVelocity),
        ToolField.Choice(CurveKey, "Curve", StraightChoice, StraightChoice, SlowStartChoice, FastStartChoice).WithKeys("straight", "slow-start", "fast-start"),
        ToolField.Number(InfluenceKey, "Influence (%)", FullInfluence, 0, FullInfluence),
    ];

    /// <summary>Runs the ramp over the selected notes, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new RampVelocityCommand(screen.Selection.Items, values.Int(StartKey), values.Int(EndKey), CurveOf(values), values.Int(InfluenceKey)));

    /// <summary>The sentence under the settings: the ramp and how many notes it covers.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        int end = values.Int(EndKey);
        int influence = values.Int(InfluenceKey);
        if (influence == 0)
        {
            return NothingRampedSentence;
        }

        if (end == values.Int(StartKey))
        {
            return EqualEndsSentence(notes.Count, $"velocity {end}", influence);
        }

        string direction = end > values.Int(StartKey) ? "up" : "down";
        return $"{notes.Count} {(notes.Count == 1 ? "note goes" : "notes go")} {direction} from {values.Int(StartKey)} to {values.Int(EndKey)}, {values.Int(InfluenceKey)}% ramp.";
    }

    internal const string NothingRampedSentence = "Nothing changes: 0% ramp keeps the notes as they are.";

    /// <summary>The preview of a ramp (also the bend ramp) with equal ends: with less than the whole influence the old value keeps its share.</summary>
    internal static string EqualEndsSentence(int notes, string target, int influence)
    {
        if (influence < FullInfluence)
        {
            return $"{Counts.Of(notes, "note", "moves", "move")} {influence}% of the way to {target}.";
        }

        return $"{Counts.Of(notes, "note", "gets", "all get")} {target}.";
    }

    private static RampCurve CurveOf(ToolValues values) => values.Text(CurveKey) switch
    {
        SlowStartChoice => RampCurve.SlowStart,
        FastStartChoice => RampCurve.FastStart,
        _ => RampCurve.Straight,
    };
}
