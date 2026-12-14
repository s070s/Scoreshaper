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
        ToolField.Number(InfluenceKey, "Influence (percent)", FullInfluence, 0, FullInfluence),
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

        string direction = values.Int(EndKey) >= values.Int(StartKey) ? "up" : "down";
        return $"{notes.Count} {(notes.Count == 1 ? "note goes" : "notes go")} {direction} from {values.Int(StartKey)} to {values.Int(EndKey)}, {values.Int(InfluenceKey)} percent ramp.";
    }

    private static RampCurve CurveOf(ToolValues values) => values.Text(CurveKey) switch
    {
        SlowStartChoice => RampCurve.SlowStart,
        FastStartChoice => RampCurve.FastStart,
        _ => RampCurve.Straight,
    };
}
