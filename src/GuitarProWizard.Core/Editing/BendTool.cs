using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Bend and vibrato tool: the selected notes get a pitch-wheel curve (<see cref="BendCommand"/>) made from a direction, bend
/// range, depth, shape, cycle length, repeats and delay (<see cref="BendCurve"/>). The settings can be saved as a preset under a name
/// (<see cref="BendPresetStore"/>), loaded again, loaded with the depth of the dialog, or renamed (the notes are not changed by a rename).
/// </summary>
public static class BendTool
{
    /// <summary>The group of the pitch bend tools in the Tools menus.</summary>
    public const string Group = "Pitch bend";

    private const string DirectionKey = "direction";
    private const string DepthKey = "depth";
    private const string ShapeKey = "shape";
    private const string CycleKey = "cycle";
    private const string RepeatsKey = "repeats";
    private const string DelayKey = "delay";
    private const string AttackKey = "attack";
    private const string ReleaseKey = "release";
    private const string ActionKey = "presetAction";
    private const string NameKey = "presetName";
    private const string NewNameKey = "newName";
    private const string UseSettings = "Use the settings";
    private const string LoadPreset = "Load the saved preset";
    private const string LoadPresetDepth = "Load the preset, with this depth";
    private const string SavePreset = "Save the settings as the preset";
    private const string RenamePreset = "Rename the preset";

    private static readonly (string Words, BendDirection Direction)[] Directions =
    [
        ("Up", BendDirection.Up),
        ("Down", BendDirection.Down),
        ("Up and down", BendDirection.Both),
    ];

    private static readonly (string Words, BendShape Shape)[] Shapes =
    [
        ("Sine", BendShape.Sine),
        ("Triangle", BendShape.Triangle),
        ("Square", BendShape.Square),
        ("Saw", BendShape.Saw),
        ("Envelope", BendShape.Envelope),
    ];

    private static readonly (string Words, int Ticks)[] Cycles =
    [
        ("Whole", 3840),
        ("1/2", 1920),
        ("1/4", 960),
        ("1/8", 480),
        ("1/16", 240),
        ("1/32", 120),
    ];

    private static BendPresetStore? store;

    /// <summary>The saved presets. Tests give it a folder of their own.</summary>
    public static BendPresetStore Store
    {
        get => store ??= new BendPresetStore();
        set => store = value;
    }

    /// <summary>The saved presets for the dialog's buttons: Load puts a preset's settings in the rows, Save keeps the rows' settings.</summary>
    public static ISavedToolItems Saved { get; } = new SavedToolItems(
        "preset",
        () => Store.Names,
        [ActionKey, NameKey, NewNameKey],
        (name, values) => Store.Find(name) is { } preset ? (WithSettings(values, preset), "") : (values, $"There is no saved preset called {name.Trim()}."),
        (name, values) => Typed(values) is var typed && typed.Problem() is { Length: > 0 } problem ? problem : Store.Save(name, typed),
        (name, newName) => Store.Rename(name, newName),
        name => Store.Delete(name),
        renameProblem: (name, newName) => Store.RenameProblem(name, newName));

    /// <summary>The settings of the Bend and vibrato dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(DirectionKey, "Direction", Directions[0].Words, [.. Directions.Select(entry => entry.Words)]).WithKeys("up", "down", "both"),
        ToolField.Number(DepthKey, "Depth (cents)", 100, 1, BendSettings.HighestRange * BendSettings.CentsPerSemitone).Explained("100 cents are one semitone."),
        ToolField.Choice(ShapeKey, "Shape", Shapes[0].Words, [.. Shapes.Select(entry => entry.Words)]).WithKeys("sine", "triangle", "square", "saw", "envelope"),
        ToolField.Choice(CycleKey, "Cycle length", Cycles[2].Words, [.. Cycles.Select(entry => entry.Words)]).WithKeys("whole", "half", "quarter", "eighth", "sixteenth", "thirty-second"),
        ToolField.Number(RepeatsKey, "Repeats", 0, 0, BendSettings.MostRepeats).Explained("0 repeats to the end of the note."),
        ToolField.Number(DelayKey, "Delay (%)", 0, 0, BendSettings.LongestDelayPercent).Explained("The percent of the note's length."),
        ToolField.Number(AttackKey, "Envelope attack (%)", 25, 0, 100).Explained("The percent of the cycle.").ShownOnlyWhen(ShapeKey, "Envelope"),
        ToolField.Number(ReleaseKey, "Envelope release (%)", 25, 0, 100).Explained("The percent of the cycle.").ShownOnlyWhen(ShapeKey, "Envelope"),
        ToolField.Choice(ActionKey, "Presets", UseSettings, UseSettings, LoadPreset, LoadPresetDepth, SavePreset, RenamePreset)
            .WithKeys("use-settings", "load-preset", "load-preset-depth", "save-preset", "rename-preset"),
        ToolField.Text(NameKey, "Preset name", ""),
        ToolField.Text(NewNameKey, "New name", "").Explained("Type a name here only to rename the saved item."),
    ];

    /// <summary>Gives the selected notes the curve of the dialog settings, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string action = values.Text(ActionKey);
        string name = values.Text(NameKey);
        if (action == RenamePreset)
        {
            string renameProblem = Store.Rename(name, values.Text(NewNameKey));
            return renameProblem.Length > 0 ? EditResult.Refused(renameProblem) : EditResult.Done([]);
        }

        var (settings, error) = ReadSettings(values);
        if (settings is null)
        {
            return EditResult.Refused(error);
        }

        if (action == SavePreset)
        {
            string saveProblem = Store.Save(name, settings);
            if (saveProblem.Length > 0)
            {
                return EditResult.Refused(saveProblem);
            }
        }

        return screen.Apply(new BendCommand(screen.Selection.Items, settings));
    }

    /// <summary>The sentence under the settings: how many notes get the curve.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        if (values.Text(ActionKey) == RenamePreset)
        {
            return $"Renames the preset {values.Text(NameKey)} to {values.Text(NewNameKey)}.";
        }

        var (settings, error) = ReadSettings(values);
        if (settings is null)
        {
            return error;
        }

        string problem = VelocityNotes.CollectPitched(screen.Score, screen.Selection.Items, out var notes, out _);
        if (problem.Length > 0)
        {
            return problem;
        }

        string shape = settings.Shape.ToString().ToLowerInvariant();
        string what = settings.Direction switch
        {
            BendDirection.Both => "vibrato",
            BendDirection.Down => "bend down",
            _ => "bend up",
        };
        string article = "aeiou".Contains(shape[0]) ? "an" : "a";
        return $"{notes.Count} {(notes.Count == 1 ? "note gets" : "notes get")} {article} {shape} {what} of {Counts.Of(settings.DepthCents, "cent")}.";
    }

    /// <summary>The dialog settings, or the saved preset when the action loads one; "" or the sentence that says what is wrong.</summary>
    private static (BendSettings? Settings, string Error) ReadSettings(ToolValues values)
    {
        string action = values.Text(ActionKey);
        var typed = Typed(values);
        var settings = typed;
        if (action is LoadPreset or LoadPresetDepth)
        {
            string name = values.Text(NameKey);
            if (Store.Find(name) is not { } preset)
            {
                return (null, $"There is no saved preset called {name}.");
            }

            settings = action == LoadPresetDepth ? preset with { DepthCents = typed.DepthCents } : preset;
        }

        string problem = settings.Problem();
        return problem.Length == 0 ? (settings, "") : (null, problem);
    }

    /// <summary>The dialog values with a saved preset's settings in their rows.</summary>
    private static ToolValues WithSettings(ToolValues values, BendSettings preset) => values
        .With(DirectionKey, Array.Find(Directions, entry => entry.Direction == preset.Direction).Words ?? Directions[0].Words)
        .With(DepthKey, Text(preset.DepthCents))
        .With(ShapeKey, Array.Find(Shapes, entry => entry.Shape == preset.Shape).Words ?? Shapes[0].Words)
        .With(CycleKey, Array.Find(Cycles, entry => entry.Ticks == preset.CycleTicks).Words ?? Cycles[2].Words)
        .With(RepeatsKey, Text(preset.Repeats))
        .With(DelayKey, Text(preset.DelayPercent))
        .With(AttackKey, Text(preset.AttackPercent))
        .With(ReleaseKey, Text(preset.ReleasePercent));

    private static string Text(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static BendSettings Typed(ToolValues values) => new(
        Array.Find(Directions, entry => entry.Words == values.Text(DirectionKey)).Direction,
        new BendSettings().RangeSemitones,
        values.Int(DepthKey),
        Array.Find(Shapes, entry => entry.Words == values.Text(ShapeKey)).Shape,
        Array.Find(Cycles, entry => entry.Words == values.Text(CycleKey)).Ticks,
        values.Int(RepeatsKey),
        values.Int(DelayKey),
        values.Int(AttackKey),
        values.Int(ReleaseKey));
}
