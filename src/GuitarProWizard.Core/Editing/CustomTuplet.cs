using System.Globalization;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The Other tuplet dialog (last item of the tuplet lines of the Note menu): a ratio typed as "5:3" (five notes in the time of three), from 3:2 to 13:8. A Guitar Pro save
/// keeps every such ratio (probe RHY-007). Nested tuplets and the look of the number and bracket are lost by the file (probes RHY-008, RHY-010) and are not built; a series
/// of tuplets is copy and paste.
/// </summary>
public static class CustomTuplet
{
    internal const string RatioKey = "ratio";

    private const string DefaultRatio = "5:3";
    private const char Separator = ':';
    public const int FewestNotes = 3;
    public const int MostNotes = 13;
    public const int FewestInTimeOf = 2;
    public const int MostInTimeOf = 8;

    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Text(RatioKey, "Ratio", DefaultRatio, CheckText).Explained("Type the notes, a colon and the time they fit in: 5:3 is five notes in the time of three."),
    ];

    /// <summary>"" when <paramref name="notes"/> in the time of <paramref name="inTimeOf"/> can be written, else the plain reason why not.</summary>
    public static string Problem(int notes, int inTimeOf)
    {
        if (notes < FewestNotes || notes > MostNotes || inTimeOf < FewestInTimeOf || inTimeOf > MostInTimeOf)
        {
            return $"A Guitar Pro file keeps ratios from {FewestNotes}:{FewestInTimeOf} to {MostNotes}:{MostInTimeOf}: {FewestNotes} to {MostNotes} notes in the time of {FewestInTimeOf} to {MostInTimeOf}.";
        }

        return inTimeOf >= notes ? $"{notes}:{inTimeOf} is not a tuplet: it needs fewer notes in the time than the notes it has." : "";
    }

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        if (!TryParse(values.Text(RatioKey), out int notes, out int inTimeOf))
        {
            return EditResult.Refused(CheckText(values.Text(RatioKey)));
        }

        string problem = Problem(notes, inTimeOf);
        return problem.Length > 0 ? EditResult.Refused(problem) : new EditorToolbar(screen).Tuplet(notes, inTimeOf);
    }

    private static string CheckText(string text)
    {
        if (!TryParse(text, out int notes, out int inTimeOf))
        {
            return "Ratio: type two whole numbers with a colon, such as 5:3.";
        }

        return Problem(notes, inTimeOf);
    }

    private static bool TryParse(string text, out int notes, out int inTimeOf)
    {
        notes = 0;
        inTimeOf = 0;
        var parts = text.Split(Separator, StringSplitOptions.TrimEntries);
        return parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out notes)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out inTimeOf);
    }
}
