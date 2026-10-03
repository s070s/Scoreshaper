using GuitarProWizard.Core.Loading;
using AlphaTab.Model;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>OWNER: module C. Spec 7.3.</summary>
public static class TrackOperationRunner
{
    /// <summary>
    /// Applies the operations whose When equals timing, in list order, changing the score in place.
    /// The score must be finished (Score.Finish) before returning. Track copies come from
    /// Loading.ScoreCopier.DeepCopy. Returns warnings; throws TrackOperationException for a clear failure.
    /// </summary>
    public static IReadOnlyList<string> Apply(
        Score score, IReadOnlyList<TrackOperationSettings> operations, OperationTiming timing)
    {
        var warnings = new List<string>();
        foreach (var settings in operations)
        {
            if (settings.When != timing)
            {
                continue;
            }

            string problem = Validate(settings);
            if (problem.Length > 0)
            {
                throw new TrackOperationException($"{settings.Kind}: {problem}");
            }

            // Each operation finishes the score itself after changing its track list.
            Create(settings.Kind)!.Apply(score, settings, warnings);
            // The score no longer matches the bytes it was loaded from, so later copies must come from an export.
            ScoreCopier.ForgetSourceBytes(score);
        }

        return warnings;
    }

    /// <summary>Checks one operation row's settings (rule, note, ranges, copies). Returns "" when fine.</summary>
    public static string Validate(TrackOperationSettings operation)
    {
        var trackOperation = Create(operation.Kind);
        if (trackOperation is null)
        {
            return "This track operation is not known.";
        }

        return trackOperation.Validate(operation);
    }

    private static ITrackOperation? Create(TrackOperationKind kind) => kind switch
    {
        TrackOperationKind.Remove => new RemoveOperation(),
        TrackOperationKind.KeepOnly => new KeepOnlyOperation(),
        TrackOperationKind.Duplicate => new DuplicateOperation(),
        TrackOperationKind.Rename => new RenameOperation(),
        TrackOperationKind.Reorder => new ReorderOperation(),
        TrackOperationKind.Merge => new MergeOperation(),
        TrackOperationKind.SplitByPitch => new SplitByPitchOperation(),
        _ => null,
    };
}
