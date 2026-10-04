using System.Text.Json;

namespace GuitarProWizard.Core.Settings;

/// <summary>All settings for one batch run. Defaults follow spec sections 4–10.</summary>
public sealed class WizardSettings
{
    public string PresetName { get; set; } = BuiltInPresets.DefaultPresetName;
    public InputSettings Input { get; set; } = new();
    public SplitSettings Split { get; set; } = new();
    public MatchSettings Match { get; set; } = new();
    public DuplicateSettings Duplicates { get; set; } = new();
    public TrackSettings Tracks { get; set; } = new();
    public KeepSettings Keep { get; set; } = new();
    public OutputSettings Output { get; set; } = new();
    public RunSettings Run { get; set; } = new();

    /// <summary>
    /// False when a hand-edited settings file left out a section, list or text (it reads as null), which the app
    /// cannot use; such a file counts as damaged.
    /// </summary>
    public bool HasAllParts()
    {
        object?[] sections = [PresetName, Input, Split, Match, Duplicates, Tracks, Keep, Output, Run];
        if (sections.Any(section => section == null))
        {
            return false;
        }

        object?[] inner =
        [
            Input.InputFolder, Input.FileTypes, Tracks.KeepTracks, Tracks.AnalysisRule, Tracks.Operations,
            Output.OutputFolder, Output.FileNameTemplate,
        ];
        return inner.All(part => part != null) && Tracks.Operations.All(operation => operation != null);
    }

    public WizardSettings Clone()
    {
        string json = JsonSerializer.Serialize(this);
        return JsonSerializer.Deserialize<WizardSettings>(json)!;
    }
}

/// <summary>Input file endings: the one list used by the defaults, the scanner and the app's tick boxes.</summary>
public static class InputFileTypes
{
    public const string GuitarPro7 = ".gp";
    public const string GuitarPro6 = ".gpx";
    public const string GuitarPro5 = ".gp5";
    public const string GuitarPro4 = ".gp4";
    public const string GuitarPro3 = ".gp3";
    public const string Midi = ".mid";
    public const string MidiLong = ".midi";

    public static IReadOnlyList<string> All { get; } = [GuitarPro7, GuitarPro6, GuitarPro5, GuitarPro4, GuitarPro3, Midi, MidiLong];
}

public sealed class InputSettings
{
    public string InputFolder { get; set; } = "";
    public bool IncludeSubfolders { get; set; } = true;
    public List<string> FileTypes { get; set; } = [.. InputFileTypes.All];
}

public sealed class SplitSettings
{
    public SplitMethod Method { get; set; } = SplitMethod.EveryNBars;
    public int BarsPerPart { get; set; } = 16;
    /// <summary>Every N beats: quarter beats per part. Parts never cross a bar line.</summary>
    public int BeatsPerPart { get; set; } = 2;
    public bool UseSectionMarkers { get; set; } = true;
    public bool FindSectionsFromMusic { get; set; } = true;
    public int NumberOfParts { get; set; } = 4;
    public int EmptyBarsInRow { get; set; } = 2;
    public int MinimumBarsPerPart { get; set; } = 4;
    public int MaximumBarsPerPart { get; set; } = 32;
    /// <summary>0 = off. Used by Every N bars and Equal parts.</summary>
    public int SnapWithinBars { get; set; } = 2;
    public bool KeepRepeatBlocksWhole { get; set; } = true;
    public bool AllowShorterLastPart { get; set; } = true;
    public bool LeaveOutEmptyBars { get; set; } = true;
    public bool WriteOutRepeats { get; set; }
}

public sealed class MatchSettings
{
    public CompareMode Compare { get; set; } = CompareMode.NotesAndRhythm;
    public bool TransposedCopiesMatch { get; set; }
    public bool OctaveCopiesMatch { get; set; }
    /// <summary>50–100. Below 100 = "nearly the same".</summary>
    public int SimilarityPercent { get; set; } = 100;
    public bool MatchAcrossTracks { get; set; }
    public int MinimumPatternBars { get; set; } = 2;
    public int MaximumPatternBars { get; set; } = 16;
}

public sealed class DuplicateSettings
{
    public DuplicateRemovalMode Mode { get; set; } = DuplicateRemovalMode.Both;
    public int CopiesToKeep { get; set; } = 1;
    public KeepWhichCopies Keep { get; set; } = KeepWhichCopies.First;
}

public sealed class TrackSettings
{
    /// <summary>Track rule for output tracks ("All" = every track).</summary>
    public string KeepTracks { get; set; } = "All";
    public AnalysisTracksMode AnalysisMode { get; set; } = AnalysisTracksMode.OutputTracks;
    /// <summary>Used only when AnalysisMode is TrackRule.</summary>
    public string AnalysisRule { get; set; } = "";
    public OutputFilesMode OutputFiles { get; set; } = OutputFilesMode.AllTogether;
    public List<TrackOperationSettings> Operations { get; set; } = [];
}

/// <summary>One row of the ordered track operation list (spec 7.3).</summary>
public sealed class TrackOperationSettings
{
    public TrackOperationKind Kind { get; set; } = TrackOperationKind.Remove;
    public string Rule { get; set; } = "All";
    public int Copies { get; set; } = 1;
    public string ReplaceText { get; set; } = "";
    public string WithText { get; set; } = "";
    /// <summary>Family order for Reorder, e.g. "Vocals, Guitars, Keys, Bass, Drums".</summary>
    public string FamilyOrder { get; set; } = "";
    /// <summary>Merge: new track name; empty = first track's name.</summary>
    public string NewName { get; set; } = "";
    /// <summary>Split by pitch: split note (used when PitchRanges is empty).</summary>
    public string SplitNote { get; set; } = "C4";
    /// <summary>Split by pitch: ranges like "E1-B2, C3-B4, C5-". Wins over SplitNote when set.</summary>
    public string PitchRanges { get; set; } = "";
    public OperationTiming When { get; set; } = OperationTiming.BeforeSplit;
}

public sealed class KeepSettings
{
    public bool Lyrics { get; set; } = true;
    public bool ChordNames { get; set; } = true;
    public bool SectionMarkers { get; set; } = true;
    public bool Dynamics { get; set; } = true;
    public bool PlayingTechniques { get; set; } = true;
}

public sealed class OutputSettings
{
    public string OutputFolder { get; set; } = "";
    public OutputFormat Format { get; set; } = OutputFormat.GuitarProAndMidi;
    public bool FolderPerSong { get; set; } = true;
    public bool FolderPerTrack { get; set; } = true;
    public string FileNameTemplate { get; set; } = "{song} - {part:00} - {section}";
    public ExistingFileMode IfFileExists { get; set; } = ExistingFileMode.Skip;
}

public sealed class RunSettings
{
    public bool ParallelFiles { get; set; } = true;
    public bool ValidateOutputs { get; set; } = true;
}
