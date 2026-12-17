using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the runs of the piano roll's Shorten by and Lengthen by: the amount is a number of the roll's grid steps, milliseconds or a
/// percentage of each note's own length. The roll's Set length operation writes the new lengths (<see cref="RollOperations.LengthBy"/>), as one
/// undo step. The score's twins are in <see cref="LengthByTool"/>.
/// </summary>
public static class RollLengthByTool
{
    private const string UnitKey = "unit";
    private const string StepsKey = "steps";
    private const string MillisecondsKey = "milliseconds";
    private const string PercentKey = "percent";
    private const string StepsChoice = "Grid steps";
    private const string MillisecondsChoice = "Milliseconds";
    private const string PercentChoice = "Percent";
    private const int DefaultSteps = 1;
    private const int MostSteps = 64;
    private const int DefaultMilliseconds = 100;
    private const int MostMilliseconds = 10000;
    private const int DefaultPercent = 25;
    private const int MostPercentShorter = 100;
    private const int MostPercentLonger = 1000;

    /// <summary>The settings of the roll's Shorten by: the unit, then one amount row for it (a percentage cannot go over 100).</summary>
    public static IReadOnlyList<ToolField> ShortenFields { get; } = FieldsFor(MostPercentShorter);

    /// <summary>The settings of the roll's Lengthen by: the unit, then one amount row for it.</summary>
    public static IReadOnlyList<ToolField> LengthenFields { get; } = FieldsFor(MostPercentLonger);

    public static EditResult RunShorten(EditorScreen screen, ToolValues values) => Run(screen, values, longer: false);

    public static EditResult RunLengthen(EditorScreen screen, ToolValues values) => Run(screen, values, longer: true);

    public static string PreviewShorten(EditorScreen screen, ToolValues values) => Preview(screen, values, longer: false);

    public static string PreviewLengthen(EditorScreen screen, ToolValues values) => Preview(screen, values, longer: true);

    private static List<ToolField> FieldsFor(int mostPercent) =>
    [
        ToolField.Choice(UnitKey, "Change by", StepsChoice, StepsChoice, MillisecondsChoice, PercentChoice).WithKeys("grid-steps", "milliseconds", "percent"),
        ToolField.Number(StepsKey, "Grid steps", DefaultSteps, 1, MostSteps).Explained("Counted in the step of the roll's grid.").ShownOnlyWhen(UnitKey, StepsChoice),
        ToolField.Number(MillisecondsKey, "Milliseconds", DefaultMilliseconds, 1, MostMilliseconds).ShownOnlyWhen(UnitKey, MillisecondsChoice),
        ToolField.Number(PercentKey, "Percent", DefaultPercent, 1, mostPercent).Explained("Of the length each note has now.").ShownOnlyWhen(UnitKey, PercentChoice),
    ];

    private static EditResult Run(EditorScreen screen, ToolValues values, bool longer)
    {
        var grid = screen.RollGridChoice;
        bool isSteps = IsSteps(values);
        int amount = AmountOf(values, grid.Ticks);
        return RollNoteTools.Run(screen, (model, selection) =>
            RollOperations.LengthBy(screen.Score, model, selection, longer, UnitOf(values), amount, isSteps ? grid.Ticks : 0, isSteps ? grid.Tuplet : default));
    }

    /// <summary>The sentence under the settings: how many notes get how much shorter or longer.</summary>
    private static string Preview(EditorScreen screen, ToolValues values, bool longer)
    {
        int count = RollNoteTools.SelectedNoteCount(screen);
        if (count == 0)
        {
            return RollOperationSupport.NoneSelected;
        }

        string amount = values.Text(UnitKey) switch
        {
            MillisecondsChoice => $"{values.Int(MillisecondsKey)} ms",
            PercentChoice => $"{values.Int(PercentKey)}%",
            _ => $"{RollOperationSupport.Plural(values.Int(StepsKey), "grid step")} ({screen.RollGridChoice.Name})",
        };
        string direction = longer ? "longer" : "shorter";
        return $"{RollOperationSupport.Plural(count, "note", "is", "are")} made {amount} {direction}.";
    }

    private static bool IsSteps(ToolValues values) => values.Text(UnitKey) == StepsChoice;

    private static LengthByUnit UnitOf(ToolValues values) => values.Text(UnitKey) switch
    {
        MillisecondsChoice => LengthByUnit.Milliseconds,
        PercentChoice => LengthByUnit.Percent,
        _ => LengthByUnit.Ticks,
    };

    /// <summary>The amount in the unit's own numbers; grid steps become ticks of the roll's grid step.</summary>
    private static int AmountOf(ToolValues values, int gridTicks) => values.Text(UnitKey) switch
    {
        MillisecondsChoice => values.Int(MillisecondsKey),
        PercentChoice => values.Int(PercentKey),
        _ => values.Int(StepsKey) * gridTicks,
    };
}
