using AlphaTab.Model;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>A track operation could not be done safely; the file fails with this message (never silent loss).</summary>
public sealed class TrackOperationException(string message) : Exception(message);

/// <summary>One output file's tracks. Name is "" for "All output tracks together", else the track or family name.</summary>
public sealed record TrackGroup(string Name, IReadOnlyList<int> TrackIndexes);

/// <summary>A pitch range for Split by pitch. High = null means open-ended ("C5-").</summary>
public sealed record PitchRange(string Label, int Low, int? High);

/// <summary>OWNER: module C. Spec 7.3.</summary>
public static class TrackOperationRunner
{
    /// <summary>
    /// Applies the operations whose When equals timing, in list order, changing the score in place.
    /// The score must be finished (Score.Finish) before returning. Track copies come from
    /// Loading.ScoreCopier.DeepCopy. Returns warnings; throws TrackOperationException for a clear failure.
    /// </summary>
    public static IReadOnlyList<string> Apply(
        Score score, IReadOnlyList<TrackOperationSettings> operations, OperationTiming timing) =>
        throw new NotImplementedException();

    /// <summary>Checks one operation row's settings (rule, note, ranges, copies). Returns "" when fine.</summary>
    public static string Validate(TrackOperationSettings operation) => throw new NotImplementedException();
}

/// <summary>OWNER: module C. Parses "E1-B2, C3-B4, C5-" or builds Low/High from a split note.</summary>
public static class PitchRanges
{
    public static bool TryParse(string text, out List<PitchRange> ranges, out string error) =>
        throw new NotImplementedException();

    /// <summary>Split note → "(Low)" below it and "(High)" from it upward.</summary>
    public static List<PitchRange> FromSplitNote(int splitPitch) => throw new NotImplementedException();
}

/// <summary>OWNER: module C. Spec 7.2 "Output files".</summary>
public static class OutputFileGroups
{
    /// <summary>
    /// AllTogether → one group with Name "" and all output tracks; OnePerTrack → one group per track (track name);
    /// OnePerFamily → one group per instrument family present (family name), in first-appearance order.
    /// </summary>
    public static IReadOnlyList<TrackGroup> Build(Score score, IReadOnlyList<int> outputTrackIndexes, OutputFilesMode mode) =>
        throw new NotImplementedException();
}
