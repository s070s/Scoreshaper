namespace GuitarProWizard.Core.Settings;

public enum SplitMethod { WholeSong, EveryNBars, BySections, ByRepeats, EqualParts, ByEmptyBars, EveryNBeats }

public enum CompareMode { NotesAndRhythm, Exact }

/// <summary>RepeatedParts: only whole parts that sound like an earlier part are dropped; nothing is cut out of a part.</summary>
public enum DuplicateRemovalMode { Off, InWholeSong, AfterSplitting, Both, RepeatedParts }

public enum KeepWhichCopies { First, Last }

public enum AnalysisTracksMode { OutputTracks, AllTracks, TrackRule }

public enum OutputFilesMode { AllTogether, OnePerTrack, OnePerFamily }

public enum OutputFormat { GuitarProAndMidi, GuitarPro, Midi }

public enum ExistingFileMode { Skip, Overwrite, AddNumber }

public enum TrackOperationKind { Remove, KeepOnly, Duplicate, Rename, Reorder, Merge, SplitByPitch }

public enum OperationTiming { BeforeSplit, AfterSplit }

/// <summary>The names people see for track operations, used by the app's list and by every message.</summary>
public static class TrackOperationNames
{
    public static string Of(TrackOperationKind kind) => kind switch
    {
        TrackOperationKind.Remove => "Remove",
        TrackOperationKind.KeepOnly => "Keep only",
        TrackOperationKind.Duplicate => "Duplicate",
        TrackOperationKind.Rename => "Rename",
        TrackOperationKind.Reorder => "Reorder",
        TrackOperationKind.Merge => "Merge",
        TrackOperationKind.SplitByPitch => "Split by pitch",
        _ => kind.ToString(),
    };
}

/// <summary>Rules about which settings apply, shared by the checks and the app's screen.</summary>
public static class SettingRules
{
    public const int LowestSimilarityPercent = 50;
    public const int HighestSimilarityPercent = 100;

    /// <summary>Every track change except Reorder works on chosen tracks.</summary>
    public static bool UsesTrackRule(TrackOperationKind kind) => kind != TrackOperationKind.Reorder;

    /// <summary>Only "Every N bars" and "Equal parts" move their cuts to nearby sections.</summary>
    public static bool UsesSnap(SplitMethod method) => method is SplitMethod.EveryNBars or SplitMethod.EqualParts;

    /// <summary>"By repeats" makes no sense once repeats are written out as plain bars.</summary>
    public static bool AllowsByRepeats(bool writeOutRepeats) => !writeOutRepeats;
}
