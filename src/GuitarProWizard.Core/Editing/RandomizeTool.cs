using AlphaTab.Model;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Randomize tool: each property (length, velocity, note starts, note ends, pitch) has an on/off switch and
/// an amount, and the selected notes change inside those amounts (<see cref="RandomizeCommand"/>). The seed makes a run repeatable; the
/// dialog's Roll button picks a new one. The pitch is chosen in semitones or in scale steps of a scale and root (as in Transpose diatonically).
/// </summary>
public static class RandomizeTool
{
    private const string LengthOnKey = "lengthOn";
    private const string LengthKey = "length";
    private const string VelocityOnKey = "velocityOn";
    private const string VelocityKey = "velocity";
    private const string StartsOnKey = "startsOn";
    private const string StartsKey = "starts";
    private const string EndsOnKey = "endsOn";
    private const string EndsKey = "ends";
    private const string PitchOnKey = "pitchOn";
    private const string PitchKey = "pitch";
    private const string PitchUnitKey = "pitchUnit";
    private const string ScaleKey = "scale";
    private const string RootKey = "root";
    private const string SemitonesChoice = "Semitones";
    private const string ScaleStepsChoice = "Scale steps";
    private const int DefaultPercent = 20;
    private const int DefaultVelocityPoints = 8;
    private const int MostVelocityPoints = 63;
    private const int DefaultTicks = 30;
    private const int MostTicks = 480;
    private const int DefaultPitchRange = 2;
    private const int MostPitchRange = 12;
    private const int PercentBase = 100;


    /// <summary>The settings of the Randomize dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Toggle(LengthOnKey, "Randomize length", false),
        ToolField.Number(LengthKey, "Length changes by up to (%)", DefaultPercent, 1, PercentBase).ShownOnlyWhen(LengthOnKey, ToolField.ToggleText(true)),
        ToolField.Toggle(VelocityOnKey, "Randomize velocity", true),
        ToolField.Number(VelocityKey, "Velocity changes by up to", DefaultVelocityPoints, 1, MostVelocityPoints).ShownOnlyWhen(VelocityOnKey, ToolField.ToggleText(true)),
        ToolField.Toggle(StartsOnKey, "Randomize note starts", false),
        ToolField.Number(StartsKey, "Starts move by up to (ticks)", DefaultTicks, 1, MostTicks).Explained(RollEditTools.TickScale + ".").ShownOnlyWhen(StartsOnKey, ToolField.ToggleText(true)),
        ToolField.Toggle(EndsOnKey, "Randomize note ends", false),
        ToolField.Number(EndsKey, "Ends move by up to (ticks)", DefaultTicks, 1, MostTicks).Explained(RollEditTools.TickScale + ".").ShownOnlyWhen(EndsOnKey, ToolField.ToggleText(true)),
        ToolField.Toggle(PitchOnKey, "Randomize pitch", false),
        ToolField.Choice(PitchUnitKey, "Pitch range in", SemitonesChoice, SemitonesChoice, ScaleStepsChoice).WithKeys("semitones", "scale-steps").ShownOnlyWhen(PitchOnKey, ToolField.ToggleText(true)),
        ToolField.Number(PitchKey, "Pitch moves by up to", DefaultPitchRange, 1, MostPitchRange).ShownOnlyWhen(PitchOnKey, ToolField.ToggleText(true)),
        ToolField.Choice(ScaleKey, "Scale", ScaleRemapTool.SongKeyChoice, ScaleCatalog.Listed([ScaleRemapTool.SongKeyChoice], [])).Explained("Used for scale steps.").NamesAreData().ShownOnlyWhen(PitchOnKey, ToolField.ToggleText(true)).ShownOnlyWhen(PitchUnitKey, ScaleStepsChoice),
        ToolField.Choice(RootKey, "Root note", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.RootChoices).Explained("Used for scale steps.").WithKeys(ScaleRemapTool.RootKeys).ShownOnlyWhen(PitchOnKey, ToolField.ToggleText(true)).ShownOnlyWhen(PitchUnitKey, ScaleStepsChoice),
        FollowMaps.Field(MapKinds.Scale).ShownOnlyWhen(PitchOnKey, ToolField.ToggleText(true)).ShownOnlyWhen(PitchUnitKey, ScaleStepsChoice),
        HumanizeNotes.SeedField,
    ];

    /// <summary>Randomizes the chosen properties of the selected notes, as one undo step. A success message names the beats whose pitch was skipped.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new RandomizeCommand(screen.Selection.Items, Read(screen, values), values.Int(HumanizeNotes.SeedKey)));

    /// <summary>The sentence under the settings: how many notes, which properties and which beats cannot take a new pitch.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string problem = VelocityNotes.Collect(screen.Score, screen.Selection.Items, out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        var names = new List<string>();
        AddWhenOn(names, values, LengthOnKey, "length");
        AddWhenOn(names, values, VelocityOnKey, "velocity");
        AddWhenOn(names, values, StartsOnKey, "note starts");
        AddWhenOn(names, values, EndsOnKey, "note ends");
        AddWhenOn(names, values, PitchOnKey, "pitch");
        if (names.Count == 0)
        {
            return "Nothing changes: switch a property on.";
        }

        var pitch = PitchPreview(screen, values);
        // With the pitch alone on, only the notes that get another pitch change.
        bool isPitchOnly = pitch is not null && names.Count == 1;
        int count = isPitchOnly ? pitch!.Changing : notes.Count;
        // One note has one start and one end.
        var said = count == 1 ? names.Select(name => name.Replace("note starts", "note start").Replace("note ends", "note end")).ToList() : names;
        string sentence = $"{Counts.Of(count, "note", "gets", "get")} a random {Counts.Listed(said)}.";
        return $"{sentence} {pitch?.Skipped}".TrimEnd();
    }

    /// <summary>What the pitch part of the run would do (the same numbers, so the same pitches); null when the pitch is off.</summary>
    private static PitchPreview? PitchPreview(EditorScreen screen, ToolValues values) => Read(screen, values).Pitch is { } range
        ? RandomizeCommand.PitchPart(screen.Selection.Items, range, values.Int(HumanizeNotes.SeedKey)).Preview(screen.Score)
        : null;

    private static void AddWhenOn(List<string> names, ToolValues values, string onKey, string name)
    {
        if (values.Flag(onKey))
        {
            names.Add(name);
        }
    }

    private static RandomizeSettings Read(EditorScreen screen, ToolValues values) => new(
        values.Flag(LengthOnKey) ? values.Int(LengthKey) : null,
        values.Flag(VelocityOnKey) ? values.Int(VelocityKey) : null,
        values.Flag(StartsOnKey) ? values.Int(StartsKey) : null,
        values.Flag(EndsOnKey) ? values.Int(EndsKey) : null,
        values.Flag(PitchOnKey) ? new RandomPitchRange(values.Int(PitchKey), values.Text(PitchUnitKey) == ScaleStepsChoice ? ReadScale(screen, values) : null) : null);

    // There is no custom-notes field here, so the scale choice never names the custom scale (it is not in the list).
    private static NoteScales ReadScale(EditorScreen screen, ToolValues values) => ScaleRemapTool.ReadScales(screen, values, ScaleKey, RootKey, "");
}
