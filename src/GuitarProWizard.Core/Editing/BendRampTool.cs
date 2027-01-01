namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Pitch bend ramp tool: a bend amount from a start to an end value over the selected notes, straight or curved, blended
/// with the bends the notes have now by an influence percent (<see cref="BendRampCommand"/>). It is the pitch bend twin of <see cref="RampVelocityTool"/>.
/// </summary>
public static class BendRampTool
{
    private const string StartKey = "start";
    private const string EndKey = "end";
    private const string CurveKey = "curve";
    private const string InfluenceKey = "influence";
    private const string StraightChoice = "Straight";
    private const string SlowStartChoice = "Slow start";
    private const string FastStartChoice = "Fast start";
    private const int DefaultStart = 0;
    private const int DefaultEnd = 200;
    private const int FullInfluence = 100;

    /// <summary>The settings of the Pitch bend ramp dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(StartKey, "Start bend (cents)", DefaultStart, -BendRampCommand.LargestCents, BendRampCommand.LargestCents).Explained("100 cents are one semitone."),
        ToolField.Number(EndKey, "End bend (cents)", DefaultEnd, -BendRampCommand.LargestCents, BendRampCommand.LargestCents).Explained("100 cents are one semitone."),
        ToolField.Choice(CurveKey, "Curve", StraightChoice, StraightChoice, SlowStartChoice, FastStartChoice).WithKeys("straight", "slow-start", "fast-start"),
        ToolField.Number(InfluenceKey, "Influence (%)", FullInfluence, 0, FullInfluence),
    ];

    /// <summary>Runs the ramp over the selected notes, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new BendRampCommand(screen.Selection.Items, values.Int(StartKey), values.Int(EndKey), CurveOf(values), values.Int(InfluenceKey)));

    /// <summary>The sentence under the settings: the ramp and how many notes it covers.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.CollectPitched(screen.Score, screen.Selection.Items, out var notes, out _);
        if (problem.Length > 0)
        {
            return problem;
        }

        int end = values.Int(EndKey);
        int influence = values.Int(InfluenceKey);
        if (influence == 0)
        {
            return RampVelocityTool.NothingRampedSentence;
        }

        if (end == values.Int(StartKey))
        {
            return RampVelocityTool.EqualEndsSentence(notes.Count, $"{CentsOf(end)} of bend", influence);
        }

        string direction = end > values.Int(StartKey) ? "up" : "down";
        return $"{notes.Count} {(notes.Count == 1 ? "note goes" : "notes go")} {direction} from {values.Int(StartKey)} to {CentsOf(end)} of bend, {values.Int(InfluenceKey)}% ramp.";
    }

    // A bend can be negative, and -1 is one cent too.
    private static string CentsOf(int cents) => Math.Abs(cents) == 1 ? $"{cents} cent" : $"{cents} cents";

    private static RampCurve CurveOf(ToolValues values) => values.Text(CurveKey) switch
    {
        SlowStartChoice => RampCurve.SlowStart,
        FastStartChoice => RampCurve.FastStart,
        _ => RampCurve.Straight,
    };
}
