using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One entry of a drop-down list: the stored value and the plain words shown to the musician.</summary>
public sealed record Choice<T>(T Value, string Label);

/// <summary>The drop-down lists of the window, written in plain musical words.</summary>
public static class Choices
{
    public static IReadOnlyList<Choice<CompareMode>> CompareModes { get; } =
    [
        new(CompareMode.NotesAndRhythm, "Notes and rhythm"),
        new(CompareMode.Exact, "Exact (also playing techniques and dynamics)"),
    ];

    public static IReadOnlyList<Choice<DuplicateRemovalMode>> DuplicateModes { get; } =
    [
        new(DuplicateRemovalMode.Off, "Off"),
        new(DuplicateRemovalMode.InWholeSong, "In the whole song"),
        new(DuplicateRemovalMode.AfterSplitting, "After splitting"),
        new(DuplicateRemovalMode.Both, "Both"),
        new(DuplicateRemovalMode.RepeatedParts, "Repeated parts only"),
    ];

    public static IReadOnlyList<Choice<KeepWhichCopies>> KeepCopies { get; } =
    [
        new(KeepWhichCopies.First, "First copies"),
        new(KeepWhichCopies.Last, "Last copies"),
    ];

    public static IReadOnlyList<Choice<AnalysisTracksMode>> AnalysisModes { get; } =
    [
        new(AnalysisTracksMode.OutputTracks, "Output tracks"),
        new(AnalysisTracksMode.AllTracks, "All tracks"),
        new(AnalysisTracksMode.TrackRule, "These tracks:"),
    ];

    public static IReadOnlyList<Choice<OutputFilesMode>> OutputFilesModes { get; } =
    [
        new(OutputFilesMode.AllTogether, "All output tracks together"),
        new(OutputFilesMode.OnePerTrack, "One file per track"),
        new(OutputFilesMode.OnePerFamily, "One file per instrument family"),
    ];

    public static IReadOnlyList<Choice<OutputFormat>> OutputFormats { get; } =
    [
        new(OutputFormat.GuitarProAndMidi, "Guitar Pro + MIDI"),
        new(OutputFormat.GuitarPro, "Guitar Pro"),
        new(OutputFormat.Midi, "MIDI"),
    ];

    public static IReadOnlyList<Choice<ExistingFileMode>> ExistingFileModes { get; } =
    [
        new(ExistingFileMode.Skip, "Skip"),
        new(ExistingFileMode.Overwrite, "Overwrite"),
        new(ExistingFileMode.AddNumber, "Add a number"),
    ];

    public static IReadOnlyList<Choice<TrackOperationKind>> OperationKinds { get; } =
    [
        OperationChoice(TrackOperationKind.Remove),
        OperationChoice(TrackOperationKind.KeepOnly),
        OperationChoice(TrackOperationKind.Duplicate),
        OperationChoice(TrackOperationKind.Rename),
        OperationChoice(TrackOperationKind.Reorder),
        OperationChoice(TrackOperationKind.Merge),
        OperationChoice(TrackOperationKind.SplitByPitch),
    ];

    private static Choice<TrackOperationKind> OperationChoice(TrackOperationKind kind) => new(kind, TrackOperationNames.Of(kind));

    public static IReadOnlyList<Choice<OperationTiming>> OperationTimings { get; } =
    [
        new(OperationTiming.BeforeSplit, "Before split"),
        new(OperationTiming.AfterSplit, "After split"),
    ];
}
