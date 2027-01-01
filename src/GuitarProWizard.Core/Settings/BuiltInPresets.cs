namespace GuitarProWizard.Core.Settings;

/// <summary>Built-in presets (spec section 10). Everything not set here keeps its default. The list order is the menu order.</summary>
public static class BuiltInPresets
{
    public const string DefaultPresetName = "Practice parts of about 16 bars, repeats left out";
    public const string CustomPresetName = "Custom";
    internal const string RepeatSignPartsPresetName = "Practice parts between repeat signs";
    /// <summary>The shortest part that preset had before it gave every repeated block its own part.</summary>
    internal const int EarlierShortestRepeatSignPart = 4;
    public const string PrintableSheetsPresetName = "Printable practice sheets, whole band on one sheet";
    public const string PrintableSheetsPerInstrumentPresetName = "Printable practice sheets, one per family";
    public const string FilesPerInstrumentPresetName = "Practice parts of about 16 bars, repeats left out, one set of files per family";
    public const string OneBarRiffsPresetName = "1-bar riffs from all songs, repeats left out";
    public const string ConvertOnlyPresetName = "Convert only";

    private const string GuitarsBassDrums = "Guitars, Bass, Drums";
    private const string RiffFileNameTemplate = "{song} - {track} - bar {start:000}";
    private const string StandardFamilyOrder = "Vocals, Guitars, Keys, Bass, Drums";

    /// <summary>
    /// Names used before 1.2.2 and the preset each one is now called. Saved settings, saved lists and the command line
    /// still use them, so they keep working: no old name is ever removed from this table.
    /// </summary>
    private static readonly Dictionary<string, string> OldNames = new()
    {
        ["Split + match + remove duplicates"] = DefaultPresetName,
        ["Every 4 bars"] = "Practice parts of 4 bars",
        ["Every 8 bars"] = "Practice parts of 8 bars",
        ["Every 16 bars"] = "Practice parts of 16 bars",
        ["Every 32 bars"] = "Practice parts of 32 bars",
        ["Practice loops: 4 bars, each once"] = "Practice parts of 4 bars, repeats left out",
        ["Every beat"] = "Practice parts of 1 beat",
        ["Every 2 beats"] = "Practice parts of 2 beats",
        ["Every 2 beats, each once"] = "Practice parts of 2 beats, repeats left out",
        ["Practice loops of 4 bars, repeats left out"] = "Practice parts of 4 bars, repeats left out",
        ["Practice loops of 1 beat"] = "Practice parts of 1 beat",
        ["Practice loops of 2 beats"] = "Practice parts of 2 beats",
        ["Practice loops of 2 beats, repeats left out"] = "Practice parts of 2 beats, repeats left out",
        ["By sections"] = "Practice parts by section",
        ["Each section once"] = "Practice parts by section, repeats left out",
        ["By repeats"] = "Practice parts between repeat signs",
        ["By empty bars"] = "Practice parts cut at empty bars",
        ["Equal parts"] = "Practice parts of equal length, 4 per song",
        ["Printable practice sheets per instrument"] = PrintableSheetsPerInstrumentPresetName,
        ["Printable practice sheets"] = PrintableSheetsPresetName,
        ["1-bar riffs, each once in all songs"] = OneBarRiffsPresetName,
        ["Remove duplicate Patterns"] = "Whole songs, repeats left out",
        ["Remove duplicate Patterns in any key"] = "Whole songs, repeats left out in any key",
        ["Whole song → MIDI"] = "Whole songs as MIDI files",
        ["Whole song → Guitar Pro"] = "Whole songs as Guitar Pro files",
        ["Whole song, repeats written out"] = "Whole songs, repeat signs written out",
        ["Plain notes only"] = "Whole songs, plain notes only",
        ["One file per instrument"] = "Whole songs, one file per family",
        ["One file per track"] = "Whole songs, one file per track",
        ["Split guitar, bass and drums separately"] = FilesPerInstrumentPresetName,
        ["Split every track separately"] = FilesPerInstrumentPresetName,
        ["Split every instrument separately"] = FilesPerInstrumentPresetName,
        ["Practice parts of about 16 bars, one set of files per instrument"] = FilesPerInstrumentPresetName,
        ["Practice parts of about 16 bars, repeats left out, one set of files per instrument"] = FilesPerInstrumentPresetName,
        ["Whole songs, one file per instrument"] = "Whole songs, one file per family",
        ["Printable practice sheets, one per instrument"] = "Printable practice sheets, one per family",
        ["Guitars only"] = "Whole songs, guitars only",
        ["Bass only"] = "Whole songs, bass only",
        ["Drums only"] = "Whole songs, drums only",
        ["Backing track without guitars → MIDI"] = "MIDI backing track without guitars",
        ["Backing track without bass → MIDI"] = "MIDI backing track without bass",
        ["Backing track without drums → MIDI"] = "MIDI backing track without drums",
        ["Split track by pitch"] = "Tracks split into low and high at middle C",
        ["Merge tracks"] = "Guitar tracks merged into one track",
        ["Standard track order"] = "Tracks in standard order",
        ["Move every song to C/Am"] = "Songs moved to C Major",
        ["Songs moved to C/Am"] = "Songs moved to C Major",
        ["Retune to standard"] = "Songs retuned to standard tuning",
        ["Retune to Drop D"] = "Songs retuned to Drop D",
        ["Practice loops at 70, 85 and 100%"] = "Practice parts of 4 bars at 70, 85 and 100 percent speed",
        ["Practice loops of 4 bars at 70, 85 and 100 percent speed"] = "Practice parts of 4 bars at 70, 85 and 100 percent speed",
        ["Library catalog only"] = "Catalogue of all songs, no new song files",
        ["Catalog of all songs, no new song files"] = "Catalogue of all songs, no new song files",
    };

    /// <summary>The two names that were merged into the preset above also changed a setting; an old name still gives it.</summary>
    private static readonly Dictionary<string, Action<WizardSettings>> OldNameChanges = new()
    {
        ["Split guitar, bass and drums separately"] = settings => settings.Tracks.KeepTracks = GuitarsBassDrums,
        ["Split every track separately"] = settings => settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack,
    };

    private static readonly Dictionary<string, Action<WizardSettings>> PresetChanges = new()
    {
        // ----- Cutting songs into parts -----
        [DefaultPresetName] = settings => { },
        ["Practice parts of 4 bars"] = settings => SetEveryNBars(settings, 4),
        ["Practice parts of 8 bars"] = settings => SetEveryNBars(settings, 8),
        ["Practice parts of 16 bars"] = settings => SetEveryNBars(settings, 16),
        ["Practice parts of 32 bars"] = settings => SetEveryNBars(settings, 32),
        ["Practice parts of 4 bars, repeats left out"] = settings =>
        {
            SetEveryNBars(settings, 4);
            settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;
        },
        ["Practice parts of 1 beat"] = settings => SetEveryNBeatsAsGuitarPro(settings, 1),
        ["Practice parts of 2 beats"] = settings => SetEveryNBeatsAsGuitarPro(settings, 2),
        ["Practice parts of 2 beats, repeats left out"] = settings =>
        {
            SetEveryNBeats(settings, 2);
            settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;
        },
        ["Practice parts by section"] = settings => SetMethodOnly(settings, SplitMethod.BySections),
        ["Practice parts by section, repeats left out"] = settings =>
        {
            settings.Split.Method = SplitMethod.BySections;
            settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;
        },
        [RepeatSignPartsPresetName] = settings =>
        {
            SetMethodOnly(settings, SplitMethod.ByRepeats);
            // A repeated riff of 2 bars is common, and every repeated block gets its own part.
            settings.Split.MinimumBarsPerPart = 1;
        },
        ["Practice parts cut at empty bars"] = settings => SetMethodOnly(settings, SplitMethod.ByEmptyBars),
        ["Practice parts of equal length, 4 per song"] = settings =>
        {
            SetMethodOnly(settings, SplitMethod.EqualParts);
            settings.Split.KeepRepeatBlocksWhole = false;
        },
        // A full-band line is spaced by its busiest instrument; one sheet per instrument stays compact, so it comes first.
        [PrintableSheetsPerInstrumentPresetName] = settings =>
        {
            SetPrintableSheets(settings);
            SetFilesPerFamily(settings);
        },
        [PrintableSheetsPresetName] = SetPrintableSheets,
        [OneBarRiffsPresetName] = SetOneBarRiffs,

        // ----- Duplicates -----
        ["Whole songs, repeats left out"] = settings =>
        {
            settings.Split.Method = SplitMethod.WholeSong;
            settings.Duplicates.Mode = DuplicateRemovalMode.InWholeSong;
        },
        ["Whole songs, repeats left out in any key"] = settings =>
        {
            settings.Split.Method = SplitMethod.WholeSong;
            settings.Duplicates.Mode = DuplicateRemovalMode.InWholeSong;
            settings.Match.TransposedCopiesMatch = true;
            settings.Match.OctaveCopiesMatch = true;
        },

        // ----- Whole songs (conversion and clean-up) -----
        // Every song as it is: no cut, no track or pitch change, nothing left out; the file type is the "Save as" setting.
        [ConvertOnlyPresetName] = settings => SetWholeSong(settings, OutputFormat.GuitarProAndMidi),
        ["Whole songs as MIDI files"] = settings => SetWholeSong(settings, OutputFormat.Midi),
        ["Whole songs as Guitar Pro files"] = settings => SetWholeSong(settings, OutputFormat.GuitarPro),
        ["Whole songs, repeat signs written out"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Split.WriteOutRepeats = true;
        },
        ["Whole songs, plain notes only"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarPro);
            settings.Keep.Lyrics = false;
            settings.Keep.ChordNames = false;
            settings.Keep.SectionMarkers = false;
            settings.Keep.Dynamics = false;
            settings.Keep.PlayingTechniques = false;
            settings.Keep.Texts = false;
        },

        // ----- Instruments in separate files -----
        ["Whole songs, one file per family"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
        },
        ["Whole songs, one file per track"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;
        },
        // Each instrument is cut and de-duplicated on its own (default cutting: every 16 bars, duplicates Both); no track list needed.
        [FilesPerInstrumentPresetName] = SetFilesPerFamily,
        ["Whole songs, guitars only"] = settings => SetOnlyTracks(settings, "Guitars"),
        ["Whole songs, bass only"] = settings => SetOnlyTracks(settings, "Bass"),
        ["Whole songs, drums only"] = settings => SetOnlyTracks(settings, "Drums"),

        // ----- Play-along backing tracks -----
        ["MIDI backing track without guitars"] = settings => SetBackingTrack(settings, "Guitars"),
        ["MIDI backing track without bass"] = settings => SetBackingTrack(settings, "Bass"),
        ["MIDI backing track without drums"] = settings => SetBackingTrack(settings, "Drums"),

        // ----- Track changes -----
        ["Tracks split into low and high at middle C"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            AddOperation(settings, new TrackOperationSettings
            {
                Kind = TrackOperationKind.SplitByPitch,
                Rule = "Guitars, Keys",
                SplitNote = "C4",
            });
        },
        ["Guitar tracks merged into one track"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            AddOperation(settings, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "Guitars" });
        },
        ["Tracks in standard order"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            AddOperation(settings, new TrackOperationSettings { Kind = TrackOperationKind.Reorder, FamilyOrder = StandardFamilyOrder });
        },

        // ----- Pitch, practice speeds and library -----
        ["Songs moved to C Major"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Pitch.Mode = TransposeMode.ToKey;
            settings.Pitch.TargetKey = "C Major";
        },
        ["Songs retuned to standard tuning"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Pitch.Retune = RetuneTarget.Standard;
        },
        ["Songs retuned to Drop D"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.GuitarProAndMidi);
            settings.Pitch.Retune = RetuneTarget.DropD;
        },
        ["Practice parts of 4 bars at 70, 85 and 100 percent speed"] = settings =>
        {
            SetEveryNBars(settings, 4);
            settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;
            settings.Practice.Speeds = "70, 85, 100";
            settings.Practice.SpeedUpFile = true;
        },
        ["Catalogue of all songs, no new song files"] = settings =>
        {
            SetWholeSong(settings, OutputFormat.CatalogOnly);
            settings.Library.WriteCatalog = true;
        },
    };

    public static IReadOnlyList<string> Names => [.. PresetChanges.Keys];

    public static bool Exists(string name) => PresetChanges.ContainsKey(name);

    /// <summary>True for a ready preset that keeps the silent bars at the start and end of a song.</summary>
    internal static bool KeepsSilentEnds(string name) => Exists(name) && !Create(name).Split.LeaveOutEmptyBars;

    /// <summary>True for the presets with a set of files per family, which wrote parts without a note before.</summary>
    internal static bool NowLeavesOutSilentParts(string name) =>
        name is PrintableSheetsPerInstrumentPresetName or FilesPerInstrumentPresetName;

    /// <summary>True for an old name whose preset had a setting the renamed preset does not have, so saved values under it are not that preset.</summary>
    public static bool KeepsOldSettings(string name) => OldNameChanges.ContainsKey(name);

    /// <summary>The current name of a preset that was called "name" before 1.2.2; null when "name" is not such an old name.</summary>
    public static string? RenamedTo(string name) => OldNames.GetValueOrDefault(name);

    /// <summary>Names a saved preset may not use: the built-in presets (old and new names) and "Custom".</summary>
    public static bool IsReservedName(string name) => name == CustomPresetName || Exists(name) || OldNames.ContainsKey(name);

    /// <summary>As <see cref="IsReservedName"/> without regard to capitals: a new name may not look like a ready one. Saved files are read by the exact one.</summary>
    public static bool LooksReserved(string name) =>
        OldNames.Keys.Concat(PresetChanges.Keys).Append(CustomPresetName).Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Returns fresh default settings with the preset applied. Folders are not touched. An old name gives the renamed
    /// preset with the settings the old name had.
    /// </summary>
    public static WizardSettings Create(string name)
    {
        string presetName = RenamedTo(name) ?? name;
        if (!PresetChanges.TryGetValue(presetName, out var applyChanges))
        {
            throw new ArgumentException($"Unknown preset \"{name}\".", nameof(name));
        }

        var settings = new WizardSettings { PresetName = presetName };
        applyChanges(settings);
        if (OldNameChanges.TryGetValue(name, out var applyOldChanges))
        {
            applyOldChanges(settings);
        }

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
        // One folder per family (Guitars, Bass, Drums …) holding the riffs of all songs.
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

    /// <summary>One set of files for each family; an instrument that rests through a part gets no file for it.</summary>
    private static void SetFilesPerFamily(WizardSettings settings)
    {
        settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
        settings.Split.LeaveOutSilentParts = true;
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
        // A whole song comes out whole: silent bars at its start and end stay. A file without any note is still not written.
        settings.Split.LeaveOutEmptyBars = false;
        settings.Split.LeaveOutSilentParts = true;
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
