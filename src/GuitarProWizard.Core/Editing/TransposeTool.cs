using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Transpose tool: the selected notes move by octaves and semitones
/// (<see cref="TransposeNotesCommand"/>; the editor's keys that move a note by a semitone or an octave are separate and unchanged).
/// </summary>
public static class TransposeTool
{
    private const string OctavesKey = "octaves";
    private const string SemitonesKey = "semitones";
    private const int MostOctaves = 10;
    private const int DefaultSemitones = 1;

    /// <summary>The settings of the Transpose tool dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(OctavesKey, "Octaves", 0, -MostOctaves, MostOctaves).Explained("A negative number moves down."),
        ToolField.Number(SemitonesKey, "Semitones", DefaultSemitones, -MusicLimits.SemitonesPerOctave, MusicLimits.SemitonesPerOctave).Explained("A negative number moves down."),
    ];

    /// <summary>Moves the selected notes by the dialog's amount, as one undo step. A success message names the beats that were skipped.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new TransposeNotesCommand(screen.Selection.Items, Amount(values)));

    /// <summary>The sentence under the settings: the total move, how many notes it moves and which beats cannot take it.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        int semitones = Amount(values);
        var preview = new TransposeNotesCommand(screen.Selection.Items, semitones).Preview(screen.Score);
        int count = preview.Notes;
        string direction = semitones < 0 ? "down" : "up";
        return preview.Sentence($"{count} {(count == 1 ? "note moves" : "notes move")} {Math.Abs(semitones)} {(Math.Abs(semitones) == 1 ? "semitone" : "semitones")} {direction}.");
    }

    private static int Amount(ToolValues values) => (values.Int(OctavesKey) * MusicLimits.SemitonesPerOctave) + values.Int(SemitonesKey);
}
