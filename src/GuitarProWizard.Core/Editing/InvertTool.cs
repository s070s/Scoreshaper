using AlphaTab.Model;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Mirror pitches tool: the selected notes are mirrored around an axis (<see cref="InvertIntervalsCommand"/>).
/// The axis is the first selected note (the highest note when that beat is a chord) or a typed pitch. Chromatic mirrors by semitones;
/// Diatonic mirrors by scale steps, in the song key or a chosen scale, chosen as in <see cref="ScaleRemapTool"/>.
/// </summary>
public static class InvertTool
{
    private const string AxisKey = "axis";
    private const string AxisPitchKey = "axisPitch";
    private const string ModeKey = "mode";
    private const string ScaleKey = "scale";
    private const string RootKey = "root";
    private const string CustomKey = "custom";
    private const string OutsideKey = "outside";
    private const string FirstNoteChoice = "First selected note";
    private const string TypedPitchChoice = "Typed pitch";
    private const string ChromaticChoice = "Chromatic";
    private const string DiatonicChoice = "Diatonic";
    private const string NoSelectedNote = "Select a note first, or type the axis pitch.";

    /// <summary>The settings of the Mirror pitches tool dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(AxisKey, "Mirror around", FirstNoteChoice, FirstNoteChoice, TypedPitchChoice).WithKeys("first-note", "typed-pitch"),
        ToolField.Pitch(AxisPitchKey, "Typed pitch", "C4").ShownOnlyWhen(AxisKey, TypedPitchChoice),
        ToolField.Choice(ModeKey, "Mirror by", ChromaticChoice, ChromaticChoice, DiatonicChoice).WithKeys("chromatic", "diatonic"),
        ToolField.Choice(ScaleKey, "Scale", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.ScaleNames).NamesAreData().ShownOnlyWhen(ModeKey, DiatonicChoice),
        ToolField.Choice(RootKey, "Root note", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.RootChoices).WithKeys(ScaleRemapTool.RootKeys).ShownOnlyWhen(ModeKey, DiatonicChoice),
        ToolField.NoteSet(CustomKey, "Custom notes", ScaleRemapTool.MajorScaleMask).Explained(ScaleRemapTool.CustomNotesHint).ShownOnlyWhen(ModeKey, DiatonicChoice).ShownOnlyWhen(ScaleKey, ScaleTable.CustomName),
        ToolField.Choice(OutsideKey, "Notes outside the scale first go", nameof(OutsideDirection.Up), nameof(OutsideDirection.Up), nameof(OutsideDirection.Down)).WithKeys("up", "down").ShownOnlyWhen(ModeKey, DiatonicChoice),
        FollowMaps.Field(MapKinds.Scale).ShownOnlyWhen(ModeKey, DiatonicChoice),
    ];

    /// <summary>Inverts the selected notes with the dialog settings, as one undo step. A success message names the beats that were skipped.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var (axis, scales, outside) = Read(screen, values);
        return axis is null ? EditResult.Refused(NoSelectedNote) : screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, axis.Value, scales, outside));
    }

    /// <summary>Retrograde inversion: inverts the selected notes with the dialog settings, then plays the range backwards, as one undo step.</summary>
    public static EditResult RunRetrograde(EditorScreen screen, ToolValues values)
    {
        var (axis, scales, outside) = Read(screen, values);
        return axis is null ? EditResult.Refused(NoSelectedNote) : screen.Apply(new RetrogradeInversionCommand(screen.Selection.Items, axis.Value, scales, outside));
    }

    /// <summary>The sentence under the settings: how many selected notes change pitch and which beats cannot take it.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        if (problem.Length > 0)
        {
            return problem;
        }

        var (axis, scales, outside) = Read(screen, values);
        return axis is null ? NoSelectedNote : new InvertIntervalsCommand(screen.Selection.Items, axis.Value, scales, outside).Preview(screen.Score).ChangingSentence();
    }

    private static (int? Axis, NoteScales? Scales, OutsideDirection Outside) Read(EditorScreen screen, ToolValues values)
    {
        int? axis = values.Text(AxisKey) == FirstNoteChoice
            ? PitchSelect.SelectedNotePitch(screen.Score, screen.Selection)
            : (NoteNames.TryParse(values.Text(AxisPitchKey), out int typed) ? typed : null);
        var scales = values.Text(ModeKey) == DiatonicChoice ? ScaleRemapTool.ReadScales(screen, values, ScaleKey, RootKey, CustomKey) : null;
        return (axis, scales, Enum.Parse<OutsideDirection>(values.Text(OutsideKey)));
    }
}
