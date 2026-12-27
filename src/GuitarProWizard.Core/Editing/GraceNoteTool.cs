using System.Globalization;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Grace notes dialog: the kind (acciaccatura before the beat, appoggiatura on the beat) and up
/// to four grace notes in order, each as the semitones from the main note. The selected notes get their grace beats (<see cref="GraceNoteCommand"/>); a drum hit
/// gets that many grace hits on the same drum, so the steps only count there.
/// </summary>
public static class GraceNoteTool
{
    private const string KindKey = "kind";
    private const string StepsKey = "steps";
    private const int LargestStep = 24;

    /// <summary>The settings of the Grace notes dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        // The saved keys stand for the timing, which is what a remembered choice must keep: they were written when the two names were the wrong way round.
        ToolField.Choice(KindKey, "Kind", GraceKind.Acciaccatura.Name, [.. GraceKind.All.Select(kind => kind.Name)]).WithKeys("appoggiatura", "acciaccatura"),
        ToolField.Text(StepsKey, "Semitones from the note", "-1", CheckSteps)
            .Explained($"One number per grace note, in order, up to {GraceSettings.MostGraceNotes}: -1 is a semitone below the note, 2 a whole tone above; for example -2 -1. On a drum track only the count matters."),
    ];

    /// <summary>Gives the selected notes their grace notes with the dialog settings, as one undo step. A success message names the beats that were skipped and left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string problem = CheckSteps(values.Text(StepsKey));
        return problem.Length > 0 ? EditResult.Refused(problem) : screen.Apply(new GraceNoteCommand(screen.Selection.Items, Read(values)));
    }

    /// <summary>The sentence under the settings: what each selected note gets.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = CheckSteps(values.Text(StepsKey));
        if (problem.Length > 0)
        {
            return problem;
        }

        var settings = Read(values);
        int count = settings.Steps.Count;
        string length = LengthWords(count);
        string written = count == 1 ? $"it is written as a {length} note" : $"they are written as {length} notes";
        return $"Each selected note gets {RollOperationSupport.Plural(count, "grace note")}, {settings.Kind.Name.ToLowerInvariant()}; {written}.";
    }

    /// <summary>The length the song gives the grace notes of one beat: it follows how many there are, and cannot be chosen.</summary>
    private static string LengthWords(int graceCount) => graceCount switch
    {
        1 => "1/8",
        2 => "1/16",
        _ => "1/32",
    };

    private static GraceSettings Read(ToolValues values)
    {
        var kind = GraceKind.All.First(entry => entry.Name == values.Text(KindKey));
        return new GraceSettings(kind, Steps(values.Text(StepsKey)));
    }

    private static List<int> Steps(string text) =>
        [.. text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(word => int.Parse(word, CultureInfo.InvariantCulture))];

    /// <summary>"" when the text is one to four whole numbers from -24 to 24, else one plain sentence about the problem.</summary>
    private static string CheckSteps(string text)
    {
        var words = text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return "Type the semitones of at least one grace note, for example -1.";
        }

        if (words.Length > GraceSettings.MostGraceNotes)
        {
            return $"A note takes at most {GraceSettings.MostGraceNotes} grace notes.";
        }

        bool isEveryWordGood = words.All(word => int.TryParse(word, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int step) && Math.Abs(step) <= LargestStep);
        return isEveryWordGood ? "" : $"Each grace note is a whole number of semitones from -{LargestStep} to {LargestStep}.";
    }
}
