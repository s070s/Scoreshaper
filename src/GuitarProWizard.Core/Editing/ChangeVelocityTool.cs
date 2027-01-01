using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Change velocity tool: the selected notes get louder or softer by a number of points or by a percentage
/// (<see cref="ChangeVelocityCommand"/>), kept to 1-127.
/// </summary>
public static class ChangeVelocityTool
{
    private const string ModeKey = "mode";
    private const string PointsKey = "points";
    private const string PercentKey = "percent";
    private const string PointsChoice = "Add or subtract points";
    private const string PercentChoice = "Scale by percent";
    private const int DefaultPoints = 10;
    private const int DefaultPercent = 100;
    private const int UnchangedPercent = 100;
    private const int MostPoints = NotePerformance.MaxVelocity - NotePerformance.MinVelocity;
    private const int LeastPercent = 1;
    private const int MostPercent = 400;

    /// <summary>The settings of the Change velocity dialog: one amount row for each mode, points (negative = softer) or percent (100 = the same).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(ModeKey, "Change by", PointsChoice, PointsChoice, PercentChoice).WithKeys("points", "percent"),
        ToolField.Number(PointsKey, "Points", DefaultPoints, -MostPoints, MostPoints).Explained("A negative number makes the notes softer.").ShownOnlyWhen(ModeKey, PointsChoice),
        ToolField.Number(PercentKey, "Percent", DefaultPercent, LeastPercent, MostPercent).Explained("100 keeps the velocities as they are.").ShownOnlyWhen(ModeKey, PercentChoice),
    ];

    /// <summary>Changes the selected velocities by the dialog's amount, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new ChangeVelocityCommand(screen.Selection.Items, AmountOf(values), IsPercent(values)));

    /// <summary>The sentence under the settings: what happens to how many notes.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        int amount = AmountOf(values);
        if (amount == (IsPercent(values) ? UnchangedPercent : 0))
        {
            return IsPercent(values) ? "Nothing changes: 100% keeps the velocities." : "Nothing changes: give the points an amount.";
        }

        bool isOne = notes.Count == 1;
        string get = isOne ? "gets" : "get";
        string what = IsPercent(values) ? $"{(isOne ? "is" : "are")} scaled to {amount}%" : amount < 0 ? $"{get} {Counts.Of(-amount, "point")} softer" : $"{get} {Counts.Of(amount, "point")} louder";
        return $"{Counts.Of(notes.Count, "note")} {what}.";
    }

    private static int AmountOf(ToolValues values) => values.Int(IsPercent(values) ? PercentKey : PointsKey);

    private static bool IsPercent(ToolValues values) => values.Text(ModeKey) == PercentChoice;
}
