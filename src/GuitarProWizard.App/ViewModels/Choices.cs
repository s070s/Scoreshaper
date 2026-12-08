using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One entry of a drop-down list: the stored value and the plain words shown to the musician.</summary>
public sealed record Choice<T>(T Value, string Label)
{
    /// <summary>A screen reader reads an entry of a drop-down by this text, so it is the label and not "Choice { Value = ... }".</summary>
    public override string ToString() => Label;
}

/// <summary>A choice that also says in one line what it does, for a list of rows with a meaning under each label.</summary>
public sealed record DescribedChoice<T>(T Value, string Label, string Meaning)
{
    public override string ToString() => Label;
}

/// <summary>The drop-down lists of the window, written in plain musical words.</summary>
public static class Choices
{
    public static IReadOnlyList<Choice<CompareMode>> CompareModes { get; } =
    [
        new(CompareMode.NotesAndRhythm, "Notes and rhythm"),
        new(CompareMode.Exact, "Exact"),
    ];

    /// <summary>The four Remove choices, and a fifth for the older "After split" that shows only while it is the saved value.</summary>
    public static IReadOnlyList<DescribedChoice<DuplicateRemovalMode>> DuplicateModes { get; } =
    [
        RemoveChoice(DuplicateRemovalMode.Off, "Off"),
        RemoveChoice(DuplicateRemovalMode.InWholeSong, "Repeated bars"),
        RemoveChoice(DuplicateRemovalMode.RepeatedParts, "Repeated parts"),
        RemoveChoice(DuplicateRemovalMode.Both, "Both"),
        // Listed only while a setting holds it (see SettingsViewModel.ShowsAfterCutting).
        RemoveChoice(DuplicateRemovalMode.AfterSplitting, "After cutting (older setting)"),
    ];

    private static DescribedChoice<DuplicateRemovalMode> RemoveChoice(DuplicateRemovalMode mode, string label) =>
        new(mode, label, ResultSentences.RemoveMeaning(mode));

    public static IReadOnlyList<Choice<KeepWhichCopies>> KeepCopies { get; } =
    [
        new(KeepWhichCopies.First, "First"),
        new(KeepWhichCopies.Last, "Last"),
    ];

    public static IReadOnlyList<Choice<AnalysisTracksMode>> AnalysisModes { get; } =
    [
        new(AnalysisTracksMode.OutputTracks, "The saved tracks"),
        new(AnalysisTracksMode.AllTracks, "All tracks"),
        new(AnalysisTracksMode.TrackRule, "These tracks"),
    ];

    public static IReadOnlyList<Choice<OutputFilesMode>> OutputFilesModes { get; } =
    [
        new(OutputFilesMode.AllTogether, "One file"),
        new(OutputFilesMode.OnePerTrack, "File per track"),
        new(OutputFilesMode.OnePerFamily, "File per family"),
    ];

    public static IReadOnlyList<Choice<PaperSize>> PaperSizes { get; } =
    [
        new(PaperSize.A4, "A4"),
        new(PaperSize.Letter, "Letter"),
    ];

    public static IReadOnlyList<Choice<SheetStaves>> SheetStaves { get; } =
    [
        new(Core.Settings.SheetStaves.NotesAndTab, "Notes and tab"),
        new(Core.Settings.SheetStaves.TabOnly, "Tab only"),
        new(Core.Settings.SheetStaves.NotesOnly, "Notes only"),
    ];

    public static IReadOnlyList<Choice<SheetNoteSize>> SheetNoteSizes { get; } =
    [
        new(SheetNoteSize.Normal, "Normal"),
        new(SheetNoteSize.Large, "Large"),
    ];

    public static IReadOnlyList<Choice<SheetGapLimit>> SheetGapLimits { get; } =
    [
        new(SheetGapLimit.Off, "Off"),
        new(SheetGapLimit.ThirtySecond, "Up to 1/32"),
        new(SheetGapLimit.Sixteenth, "Up to 1/16"),
    ];

    public static IReadOnlyList<Choice<OutputFormat>> OutputFormats { get; } =
    [
        new(OutputFormat.GuitarProAndMidi, "Guitar Pro + MIDI"),
        new(OutputFormat.GuitarPro, "Guitar Pro"),
        new(OutputFormat.Midi, "MIDI"),
        new(OutputFormat.CatalogOnly, "Catalog only"),
    ];

    public static IReadOnlyList<Choice<ExistingFileMode>> ExistingFileModes { get; } =
    [
        new(ExistingFileMode.Skip, "Skip"),
        new(ExistingFileMode.Overwrite, "Overwrite"),
        new(ExistingFileMode.AddNumber, "Add number"),
    ];

    public static IReadOnlyList<Choice<int>> DragGaps { get; } =
    [
        new(0, "No gap"),
        new(1, "1 bar"),
        new(2, "2 bars"),
        new(3, "3 bars"),
        new(4, "4 bars"),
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

    public static IReadOnlyList<Choice<TransposeMode>> TransposeModes { get; } =
    [
        new(TransposeMode.Off, "Off"),
        new(TransposeMode.BySemitones, "By semitones"),
        new(TransposeMode.ToKey, "To key"),
    ];

    public static IReadOnlyList<Choice<TransposeDirection>> Directions { get; } =
    [
        new(TransposeDirection.Nearest, "Nearest"),
        new(TransposeDirection.Up, "Up"),
        new(TransposeDirection.Down, "Down"),
    ];

    /// <summary>The twelve keys in their usual spelling, from C/Am up by semitones.</summary>
    public static IReadOnlyList<string> Keys { get; } =
        Enumerable.Range(0, KeyNames.KeyCount).Select(keyClass => KeyNames.UsualKey(keyClass).Text).ToList();

    public static IReadOnlyList<Choice<RetuneTarget>> RetuneTargets { get; } =
    [
        new(RetuneTarget.Off, "Off"),
        new(RetuneTarget.Standard, "Standard"),
        new(RetuneTarget.EbStandard, "Eb standard"),
        new(RetuneTarget.DStandard, "D standard"),
        new(RetuneTarget.DropD, "Drop D"),
        new(RetuneTarget.DropCSharp, "Drop C#"),
        new(RetuneTarget.DropC, "Drop C"),
        new(RetuneTarget.Custom, "Custom"),
        new(RetuneTarget.SameFrets, "Same frets"),
    ];

    public static IReadOnlyList<Choice<CopyMode>> CopyModes { get; } =
    [
        new(CopyMode.Keep, "Keep"),
        new(CopyMode.Skip, "Skip"),
        new(CopyMode.RecycleBin, "Recycle Bin"),
    ];
}
