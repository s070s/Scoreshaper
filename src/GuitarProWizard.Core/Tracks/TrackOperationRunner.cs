using System.Globalization;
using GuitarProWizard.Core.Loading;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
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
    /// <param name="songBars">The song's own bar number (1-based) of each bar of the score, so a failure names the song's bar; null when they are the same.</param>
    public static IReadOnlyList<string> Apply(
        Score score, IReadOnlyList<TrackOperationSettings> operations, OperationTiming timing, IReadOnlyList<int>? songBars = null)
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
                throw new TrackOperationException($"{TrackOperationNames.Of(settings.Kind)}: {problem}");
            }

            // Each operation finishes the score itself after changing its track list.
            try
            {
                Create(settings.Kind)!.Apply(score, settings, warnings);
            }
            catch (TrackOperationException error) when (songBars is not null && error.BarNumber > 0)
            {
                throw NamingSongBar(error, songBars[error.BarNumber - 1]);
            }

            // The score no longer matches the bytes it was loaded from, so later copies must come from an export.
            ScoreCopier.ForgetSourceBytes(score);
        }

        return warnings;
    }

    private static TrackOperationException NamingSongBar(TrackOperationException error, int songBar)
    {
        string named = string.Create(CultureInfo.InvariantCulture, $"bar {error.BarNumber} ");
        string wanted = string.Create(CultureInfo.InvariantCulture, $"bar {songBar} ");
        return new TrackOperationException(error.Message.Replace(named, wanted, StringComparison.Ordinal), barNumber: songBar);
    }

    /// <summary>Checks one operation row's settings (rule, note, ranges, copies). Returns "" when fine.</summary>
    public static string Validate(TrackOperationSettings operation)
    {
        var trackOperation = Create(operation.Kind);
        if (trackOperation is null)
        {
            return "This track operation is not known.";
        }

        string choiceProblem = TrackChoiceProblem(operation);
        if (choiceProblem.Length > 0)
        {
            return choiceProblem;
        }

        return trackOperation.Validate(operation);
    }

    /// <summary>
    /// Every change except Reorder works on chosen tracks, so an empty Tracks box is a mistake, not "All".
    /// Removing all tracks would fail every song, so it is stopped before the run.
    /// </summary>
    private static string TrackChoiceProblem(TrackOperationSettings operation)
    {
        if (!SettingRules.UsesTrackRule(operation.Kind))
        {
            return "";
        }

        if (string.IsNullOrWhiteSpace(operation.Rule))
        {
            return "Enter which tracks this change is for, for example Guitars, #2 or All.";
        }

        bool removesEveryTrack = operation.Kind == TrackOperationKind.Remove
            && TrackRule.TryParse(operation.Rule, out TrackRule rule, out _) && rule.IsAll;
        return removesEveryTrack ? "Removing all tracks would leave nothing to save. Choose which tracks to remove." : "";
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
