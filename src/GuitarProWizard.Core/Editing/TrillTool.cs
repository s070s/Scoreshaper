using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the To trill tool: the selected notes get Guitar Pro's trill mark with a second note (a scale step, a semitone or a chosen
/// fret) and a speed (<see cref="TrillCommand"/>). The scale and root are chosen as in <see cref="DiatonicTransposeTool"/>.
/// </summary>
public static class TrillTool
{
    private const string SecondKey = "second";
    private const string FretKey = "fret";
    private const string SpeedKey = "speed";
    private const string ScaleKey = "scale";
    private const string RootKey = "root";
    private const string CustomKey = "custom";
    private const int DefaultFret = 7;

    private static readonly (string Words, TrillSecond Second)[] Seconds =
    [
        ("Scale step up", TrillSecond.StepUp),
        ("Scale step down", TrillSecond.StepDown),
        ("Semitone up", TrillSecond.SemitoneUp),
        ("Semitone down", TrillSecond.SemitoneDown),
        ("Chosen fret", TrillSecond.Fret),
    ];

    private static readonly (string Words, Duration Speed)[] Speeds =
    [
        ("1/16", Duration.Sixteenth),
        ("1/32", Duration.ThirtySecond),
        ("1/64", Duration.SixtyFourth),
    ];

    /// <summary>The settings of the To trill dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(SecondKey, "Second note", Seconds[0].Words, [.. Seconds.Select(entry => entry.Words)])
            .WithKeys("scale-step-up", "scale-step-down", "semitone-up", "semitone-down", "fret"),
        ToolField.Number(FretKey, "Fret", DefaultFret, 0, MusicLimits.HighestFret).Explained("Used when the second note is a chosen fret.").ShownOnlyWhen(SecondKey, "Chosen fret"),
        ToolField.Choice(SpeedKey, "Speed", Speeds[1].Words, [.. Speeds.Select(entry => entry.Words)]).WithKeys("sixteenth", "thirty-second", "sixty-fourth"),
        ToolField.Choice(ScaleKey, "Scale", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.ScaleNames).Explained("Used for scale steps.").NamesAreData().ShownOnlyWhen(SecondKey, "Scale step up", "Scale step down"),
        ToolField.Choice(RootKey, "Root note", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.RootChoices).Explained("Used for scale steps.").WithKeys(ScaleRemapTool.RootKeys).ShownOnlyWhen(SecondKey, "Scale step up", "Scale step down"),
        ToolField.NoteSet(CustomKey, "Custom notes", ScaleRemapTool.MajorScaleMask).Explained(ScaleRemapTool.CustomNotesHint).ShownOnlyWhen(SecondKey, "Scale step up", "Scale step down").ShownOnlyWhen(ScaleKey, ScaleTable.CustomName),
        FollowMaps.Field(MapKinds.Scale).ShownOnlyWhen(SecondKey, "Scale step up", "Scale step down"),
    ];

    /// <summary>Turns the selected notes into trills with the dialog settings, as one undo step. A success message names the beats that were skipped and left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new TrillCommand(screen.Selection.Items, Read(screen, values)));

    /// <summary>The sentence under the settings: how many notes are selected and what they get.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        if (problem.Length > 0)
        {
            return problem;
        }

        int notes = notesByBeat.Values.Sum(beatNotes => beatNotes.Count);
        string second = values.Text(SecondKey) switch
        {
            "Scale step up" => "the next scale note up",
            "Scale step down" => "the next scale note down",
            "Semitone up" => "the note a semitone up",
            "Semitone down" => "the note a semitone down",
            _ => $"the note on fret {values.Int(FretKey)}",
        };
        string speed = values.Text(SpeedKey).ToLowerInvariant();
        return $"{notes} {(notes == 1 ? "note becomes a trill" : "notes become trills")} with {second}, in {speed} notes.";
    }

    private static TrillSettings Read(EditorScreen screen, ToolValues values) => new(
        Array.Find(Seconds, entry => entry.Words == values.Text(SecondKey)).Second,
        Array.Find(Speeds, entry => entry.Words == values.Text(SpeedKey)).Speed,
        ScaleRemapTool.ReadScales(screen, values, ScaleKey, RootKey, CustomKey),
        values.Int(FretKey));
}
