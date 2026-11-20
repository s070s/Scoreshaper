namespace GuitarProWizard.Core.Settings;

/// <summary>Built-in presets (spec section 10). Everything not set here keeps its default. The list order is the menu order.</summary>
public static class BuiltInPresets
{
    public const string DefaultPresetName = "Split + match + remove duplicates";
    public const string CustomPresetName = "Custom";
    public const string PrintableSheetsPresetName = "Printable practice sheets";
    public const string PrintableSheetsPerInstrumentPresetName = "Printable practice sheets per instrument";
    public const string OneBarRiffsPresetName = "1-bar riffs, each once in all songs";

    private const string GuitarsBassDrums = "Guitars, Bass, Drums";
    private const string RiffFileNameTemplate = "{song} - {track} - bar {start:000}";
    private const string StandardFamilyOrder = "Vocals, Guitars, Keys, Bass, Drums";

    private static readonly Dictionary<string, Action<WizardSettings>> PresetChanges = new()
    {
        // ----- Cutting songs into parts -----
        [DefaultPresetName] = settings => { },
        ["Every 4 bars"] = settings => SetEveryNBars(settings, 4),
        ["Every 8 bars"] = settings => SetEveryNBars(settings, 8),
        ["Every 16 bars"] = settings => SetEveryNBars(settings, 16),
        ["Every 32 bars"] = settings => SetEveryNBars(settings, 32),
        ["Practice loops: 4 bars, each once"] = settings =>
        {
            SetEveryNBars(settings, 4);
            settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;
        },
        ["Every beat"] = settings => SetEveryNBeatsAsGuitarPro(settings, 1),
        ["Every 2 beats"] = settings => SetEveryNBeatsAsGuitarPro(settings, 2),
        ["Every 2 beats, each once"] = settings =>
        {
            SetEveryNBeats(settings, 2);
            settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;
        },
        ["By sections"] = settings => SetMethodOnly(settings, SplitMethod.BySections),
        ["Each section once"] = settings =>
        {
            settings.Split.Method = SplitMethod.BySections;
            settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;
        },
        ["By repeats"] = settings => SetMethodOnly(settings, SplitMethod.ByRepeats),
        ["By empty bars"] = settings => SetMethodOnly(settings, SplitMethod.ByEmptyBars),
        ["Equal parts"] = settings =>
        {
            SetMethodOnly(settings, SplitMethod.EqualParts);
            settings.Split.KeepRepeatBlocksWhole = false;
        },
        // A full-band line is spaced by its busiest instrument; one sheet per instrument stays compact, so it comes first.
        [PrintableSheetsPerInstrumentPresetName] = settings =>
        {
            SetPrintableSheets(settings);
            settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
        },
        [PrintableSheetsPresetName] = SetPrintableSheets,
        [OneBarRiffsPresetName] = SetOneBarRiffs,

        // ----- Duplicates -----
        ["Remove duplicate Patterns"] = settings =>
        {
            settings.Split.Method = SplitMethod.WholeSong;
            settings.Duplicates.Mode = DuplicateRemovalMode.InWholeSong;
        },
        ["Remove duplicate Patterns in any key"] = settings =>
        {
            settings.Split.Method = SplitMethod.WholeSong;
            settings.Duplicates.Mode = DuplicateRemovalMode.InWholeSong;
            settings.Match.TransposedCopiesMatch = true;
            settings.Match.OctaveCopiesMatch = true;
        },

        // ----- Whole songs (conversion and clean-up) -----
        ["Whole song → MIDI"] = settings => SetWholeSong(settings, OutputFormat.Midi),
        ["Whole song → Guitar Pro"] = settings => SetWholeSong(settings, OutputFormat.GuitarPro),
        ["Whole song, repeats written out"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Split.WriteOutRepeats = true;
        },
        ["Plain notes only"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarPro);
            settings.Keep.Lyrics = false;
            settings.Keep.ChordNames = false;
            settings.Keep.SectionMarkers = false;
            settings.Keep.Dynamics = false;
            settings.Keep.PlayingTechniques = false;
        },

        // ----- Instruments in separate files -----
        ["One file per instrument"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
        },
        ["One file per track"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;
        },
        ["Split guitar, bass and drums separately"] = settings =>
        {
            // Each family is cut and de-duplicated on its own (default cutting: every 16 bars, duplicates Both).
            settings.Tracks.KeepTracks = GuitarsBassDrums;
            settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
        },
        // Every track (or instrument) is cut and de-duplicated on its own, with its own Patterns; no track list needed.
        ["Split every track separately"] = settings => settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack,
        ["Split every instrument separately"] = settings => settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily,
        ["Guitars only"] = settings => SetOnlyTracks(settings, "Guitars"),
        ["Bass only"] = settings => SetOnlyTracks(settings, "Bass"),
        ["Drums only"] = settings => SetOnlyTracks(settings, "Drums"),

        // ----- Play-along backing tracks -----
        ["Backing track without guitars → MIDI"] = settings => SetBackingTrack(settings, "Guitars"),
        ["Backing track without bass → MIDI"] = settings => SetBackingTrack(settings, "Bass"),
        ["Backing track without drums → MIDI"] = settings => SetBackingTrack(settings, "Drums"),

        // ----- Track changes -----
        ["Split track by pitch"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            AddOperation(settings, new TrackOperationSettings
            {
                Kind = TrackOperationKind.SplitByPitch,
                Rule = "Guitars, Keys",
                SplitNote = "C4",
            });
        },
        ["Merge tracks"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            AddOperation(settings, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "Guitars" });
        },
        ["Standard track order"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            AddOperation(settings, new TrackOperationSettings { Kind = TrackOperationKind.Reorder, FamilyOrder = StandardFamilyOrder });
        },

        // ----- Pitch, practice speeds and library -----
        ["Move every song to C/Am"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Pitch.Mode = TransposeMode.ToKey;
            settings.Pitch.TargetKey = "C/Am";
        },
        ["Retune to standard"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Pitch.Retune = RetuneTarget.Standard;
        },
        ["Retune to Drop D"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Pitch.Retune = RetuneTarget.DropD;
        },
        ["Practice loops at 70, 85 and 100%"] = settings =>
        {
            SetEveryNBars(settings, 4);
            settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;
            settings.Practice.Speeds = "70, 85, 100";
            settings.Practice.SpeedUpFile = true;
        },
        ["Library catalog only"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.CatalogOnly);
            settings.Library.WriteCatalog = true;
        },
    };

    public static IReadOnlyList<string> Names => [.. PresetChanges.Keys];

    public static bool Exists(string name) => PresetChanges.ContainsKey(name);

    /// <summary>Names a saved preset may not use: the built-in presets and "Custom".</summary>
    public static bool IsReservedName(string name) => name == CustomPresetName || Exists(name);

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

    /// <summary>
    /// Every bar of every track on its own, kept once in the whole run: the same notes, rhythm and techniques, also in
    /// another key or octave, count as one riff for each instrument family. Silent bars are left out.
    /// </summary>
    private static void SetOneBarRiffs(WizardSettings settings)
    {
        SetEveryNBars(settings, 1);
        settings.Split.MinimumBarsPerPart = 1;
        settings.Split.KeepRepeatBlocksWhole = false;
        settings.Split.LeaveOutSilentParts = true;
        settings.Match.Compare = CompareMode.Exact;
        settings.Match.TransposedCopiesMatch = true;
        settings.Match.OctaveCopiesMatch = true;
        settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;
        settings.Duplicates.AcrossSongs = true;
        settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;
        settings.Output.Format = OutputFormat.GuitarPro;
        // One folder per instrument (Guitars, Bass, Drums …) holding the riffs of all songs.
        settings.Output.FolderPerInstrument = true;
        settings.Output.FolderPerSong = false;
        settings.Output.FolderPerTrack = false;
        settings.Output.FileNameTemplate = RiffFileNameTemplate;
    }

    /// <summary>One part per section, each once, as a Guitar Pro file with its printable PDF sheet.</summary>
    private static void SetPrintableSheets(WizardSettings settings)
    {
        settings.Split.Method = SplitMethod.BySections;
        settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;
        settings.Output.Format = OutputFormat.GuitarPro;
        settings.Sheets.MakeSheets = true;
    }

    private static void SetEveryNBars(WizardSettings settings, int barsPerPart)
    {
        settings.Split.Method = SplitMethod.EveryNBars;
        settings.Split.BarsPerPart = barsPerPart;
        // Parts of exactly N bars, also in songs with repeat signs.
        settings.Split.KeepRepeatBlocksWhole = false;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
    }

    private static void SetEveryNBeats(WizardSettings settings, int beatsPerPart)
    {
        settings.Split.Method = SplitMethod.EveryNBeats;
        settings.Split.BeatsPerPart = beatsPerPart;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
    }

    /// <summary>Beat parts make thousands of files, so only one format is written (not Guitar Pro and MIDI).</summary>
    private static void SetEveryNBeatsAsGuitarPro(WizardSettings settings, int beatsPerPart)
    {
        SetEveryNBeats(settings, beatsPerPart);
        settings.Output.Format = OutputFormat.GuitarPro;
    }

    private static void SetMethodOnly(WizardSettings settings, SplitMethod method)
    {
        settings.Split.Method = method;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
    }

    private static void SetWholeSong(WizardSettings settings, OutputFormat format)
    {
        settings.Split.Method = SplitMethod.WholeSong;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
        settings.Output.Format = format;
    }

    /// <summary>Whole song with only these tracks; songs without them are skipped, not failed.</summary>
    private static void SetOnlyTracks(WizardSettings settings, string trackRule)
    {
        SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
        settings.Tracks.KeepTracks = trackRule;
    }

    /// <summary>Whole song as MIDI with these tracks taken out, to play along with.</summary>
    private static void SetBackingTrack(WizardSettings settings, string trackRule)
    {
        SetWholeSong(settings, OutputFormat.Midi);
        AddOperation(settings, new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = trackRule });
    }

    private static void AddOperation(WizardSettings settings, TrackOperationSettings operation)
    {
        operation.When = OperationTiming.BeforeSplit;
        settings.Tracks.Operations.Add(operation);
    }
}
