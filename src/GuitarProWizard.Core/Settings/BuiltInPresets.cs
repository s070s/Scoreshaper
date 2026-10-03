namespace GuitarProWizard.Core.Settings;

/// <summary>Built-in presets (spec section 10). Everything not set here keeps its default.</summary>
public static class BuiltInPresets
{
    public const string DefaultPresetName = "Split + match + remove duplicates";
    public const string CustomPresetName = "Custom";

    private static readonly Dictionary<string, Action<WizardSettings>> PresetChanges = new()
    {
        [DefaultPresetName] = settings => { },
        ["Whole song → MIDI"] = settings =>
        {
            settings.Split.Method = SplitMethod.WholeSong;
            settings.Duplicates.Mode = DuplicateRemovalMode.Off;
            settings.Output.Format = OutputFormat.Midi;
        },
        ["Every 8 bars"] = settings => SetEveryNBars(settings, 8),
        ["Every 16 bars"] = settings => SetEveryNBars(settings, 16),
        ["Every 32 bars"] = settings => SetEveryNBars(settings, 32),
        ["By sections"] = settings => SetMethodOnly(settings, SplitMethod.BySections),
        ["By repeats"] = settings => SetMethodOnly(settings, SplitMethod.ByRepeats),
        ["By empty bars"] = settings => SetMethodOnly(settings, SplitMethod.ByEmptyBars),
        ["Equal parts"] = settings => SetMethodOnly(settings, SplitMethod.EqualParts),
        ["Remove duplicate Patterns"] = settings =>
        {
            settings.Split.Method = SplitMethod.WholeSong;
            settings.Duplicates.Mode = DuplicateRemovalMode.InWholeSong;
        },
        ["One file per instrument"] = settings =>
        {
            settings.Split.Method = SplitMethod.WholeSong;
            settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
        },
        ["Split track by pitch"] = settings =>
        {
            settings.Split.Method = SplitMethod.WholeSong;
            settings.Tracks.Operations.Add(new TrackOperationSettings
            {
                Kind = TrackOperationKind.SplitByPitch,
                Rule = "Guitars, Keys",
                SplitNote = "C4",
                When = OperationTiming.BeforeSplit,
            });
        },
        ["Merge tracks"] = settings =>
        {
            settings.Split.Method = SplitMethod.WholeSong;
            settings.Tracks.Operations.Add(new TrackOperationSettings
            {
                Kind = TrackOperationKind.Merge,
                Rule = "Guitars",
                When = OperationTiming.BeforeSplit,
            });
        },
    };

    public static IReadOnlyList<string> Names => [.. PresetChanges.Keys];

    public static bool Exists(string name) => PresetChanges.ContainsKey(name);

    /// <summary>Returns fresh default settings with the preset applied. Folders are not touched.</summary>
    public static WizardSettings Create(string name)
    {
        if (!PresetChanges.TryGetValue(name, out var applyChanges))
        {
            throw new ArgumentException($"Unknown preset \"{name}\".", nameof(name));
        }

        var settings = new WizardSettings { PresetName = name };
        applyChanges(settings);
        return settings;
    }

    private static void SetEveryNBars(WizardSettings settings, int barsPerPart)
    {
        settings.Split.Method = SplitMethod.EveryNBars;
        settings.Split.BarsPerPart = barsPerPart;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
    }

    private static void SetMethodOnly(WizardSettings settings, SplitMethod method)
    {
        settings.Split.Method = method;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
    }
}
