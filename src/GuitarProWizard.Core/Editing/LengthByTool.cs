using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the runs of the Shorten by and Lengthen by tools of the score: the amount is a note value, milliseconds or a percentage of
/// each note's own length (<see cref="LengthByCommand"/>). The piano roll's twins are in <see cref="RollLengthByTool"/>.
/// </summary>
public static class LengthByTool
{
    private const string UnitKey = "unit";
    private const string NoteValueKey = "value";
    private const string MillisecondsKey = "milliseconds";
    private const string PercentKey = "percent";
    private const string NoteValueChoice = "Note value";
    private const string MillisecondsChoice = "Milliseconds";
    private const string PercentChoice = "Percent";
    private const string DefaultNoteValue = "1/16";
    private const string DottedSuffix = " dotted";
    private const int DefaultMilliseconds = 100;
    private const int MostMilliseconds = 10000;
    private const int DefaultPercent = 25;
    private const int MostPercentShorter = 100;
    private const int MostPercentLonger = 1000;
    private const int DottedLengthNumerator = 3;
    private const int DottedLengthDenominator = 2;

    private static readonly int[] PlainDivisors = [1, 2, 4, 8, 16, 32, 64];
    private static readonly int[] DottedDivisors = [2, 4, 8, 16, 32];

    /// <summary>The note values of the list with their ticks: 1/1 to 1/64, then the dotted 1/2 to 1/32.</summary>
    private static readonly List<(string Name, int Ticks)> NoteValues =
    [
        .. PlainDivisors.Select(divisor => ($"1/{divisor}", BeatChunker.TicksPerWhole / divisor)),
        .. DottedDivisors.Select(divisor => ($"1/{divisor}{DottedSuffix}", BeatChunker.TicksPerWhole / divisor * DottedLengthNumerator / DottedLengthDenominator)),
    ];

    /// <summary>The settings of Shorten by: the unit, then one amount row for it (a percentage cannot go over 100).</summary>
    public static IReadOnlyList<ToolField> ShortenFields { get; } = FieldsFor(MostPercentShorter);

    /// <summary>The settings of Lengthen by: the unit, then one amount row for it.</summary>
    public static IReadOnlyList<ToolField> LengthenFields { get; } = FieldsFor(MostPercentLonger);

    public static EditResult RunShorten(EditorScreen screen, ToolValues values) => Run(screen, values, longer: false);

    public static EditResult RunLengthen(EditorScreen screen, ToolValues values) => Run(screen, values, longer: true);

    public static string PreviewShorten(EditorScreen screen, ToolValues values) => Preview(screen, values, longer: false);

    public static string PreviewLengthen(EditorScreen screen, ToolValues values) => Preview(screen, values, longer: true);

    private static List<ToolField> FieldsFor(int mostPercent) =>
    [
        ToolField.Choice(UnitKey, "Change by", NoteValueChoice, NoteValueChoice, MillisecondsChoice, PercentChoice).WithKeys("note-value", "milliseconds", "percent"),
        ToolField.Choice(NoteValueKey, "Note value", DefaultNoteValue, NoteValues.Select(entry => entry.Name).ToArray()).NamesAreData().ShownOnlyWhen(UnitKey, NoteValueChoice),
        ToolField.Number(MillisecondsKey, "Milliseconds", DefaultMilliseconds, 1, MostMilliseconds).ShownOnlyWhen(UnitKey, MillisecondsChoice),
        ToolField.Number(PercentKey, "Percent", DefaultPercent, 1, mostPercent).Explained("Of the length each note has now.").ShownOnlyWhen(UnitKey, PercentChoice),
    ];

    /// <summary>Changes the length of the selected beats by the dialog's amount, as one undo step; the selection follows the changed beats.</summary>
    private static EditResult Run(EditorScreen screen, ToolValues values, bool longer)
    {
        var positions = screen.Selection.Items.Select(item => item.Position).Distinct().ToList();
        var command = new LengthByCommand(positions, longer, UnitOf(values), AmountOf(values));
        var followed = FollowedSelection.Capture(screen.Score, screen.Selection);
        var result = screen.Apply(command);
        if (result.Success && command.ChangedPositions.Count > 0)
        {
            followed.Select(screen.Selection, command.ChangedPositions);
        }

        return result;
    }

    /// <summary>The sentence under the settings: how many beats get how much shorter or longer.</summary>
    private static string Preview(EditorScreen screen, ToolValues values, bool longer)
    {
        var positions = screen.Selection.Items.Select(item => item.Position).Distinct().ToList();
        int count = positions.Count;
        if (count == 0)
        {
            return "Select notes first.";
        }

        string amount = values.Text(UnitKey) switch
        {
            MillisecondsChoice => $"{values.Int(MillisecondsKey)} ms",
            PercentChoice => $"{values.Int(PercentKey)}%",
            _ => values.Text(NoteValueKey),
        };
        string direction = longer ? "longer" : "shorter";
        int changed = new LengthByCommand(positions, longer, UnitOf(values), AmountOf(values)).CountChanged(screen.Score);
        if (changed == 0)
        {
            return $"No beat changes: {amount} is too little for another note value.";
        }

        string beats = changed < count ? $"{changed} of {count} beats {(changed == 1 ? "is" : "are")}" : $"{count} {(count == 1 ? "beat is" : "beats are")}";
        return $"{beats} made {amount} {direction}, written as the closest note value.";
    }

    private static LengthByUnit UnitOf(ToolValues values) => values.Text(UnitKey) switch
    {
        MillisecondsChoice => LengthByUnit.Milliseconds,
        PercentChoice => LengthByUnit.Percent,
        _ => LengthByUnit.Ticks,
    };

    private static int AmountOf(ToolValues values) => values.Text(UnitKey) switch
    {
        MillisecondsChoice => values.Int(MillisecondsKey),
        PercentChoice => values.Int(PercentKey),
        _ => NoteValues.First(entry => entry.Name == values.Text(NoteValueKey)).Ticks,
    };
}
