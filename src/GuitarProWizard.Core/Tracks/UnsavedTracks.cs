using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>Finds the tracks of a loaded song that no saved file can hold, so a pitch change does not have to fit them.</summary>
public static class UnsavedTracks
{
    /// <summary>
    /// 0-based indexes of the tracks that "Keep tracks" does not choose, or that Remove or Keep only takes out before the split. Empty when a
    /// change could still bring such a track into a file, or when it builds or renames tracks before a later choice: then every track counts.
    /// </summary>
    public static IReadOnlySet<int> Find(Score score, TrackSettings settings)
    {
        var kept = TrackRule.Parse(settings.KeepTracks).Select(score).ToHashSet();
        var present = Enumerable.Range(0, score.Tracks.Count).ToHashSet();
        bool isTrackListChanged = false;
        foreach (var operation in settings.Operations.Where(operation => operation.When == OperationTiming.BeforeSplit))
        {
            bool takesOut = operation.Kind is TrackOperationKind.Remove or TrackOperationKind.KeepOnly;
            if (!takesOut && operation.Kind != TrackOperationKind.Merge)
            {
                isTrackListChanged = true;
                continue;
            }

            // The names of this rule belong to a track list that is not made yet, or its numbers were given again when tracks were taken out.
            bool isRead = TrackRule.TryParse(operation.Rule, out TrackRule rule, out _);
            bool hasOtherNumbers = rule.NamesNumber && present.Count < score.Tracks.Count;
            if (isTrackListChanged || !isRead || hasOtherNumbers)
            {
                return new HashSet<int>();
            }

            var chosen = rule.Select(score).ToHashSet();
            if (operation.Kind == TrackOperationKind.Merge)
            {
                if (chosen.Any(index => present.Contains(index) && !kept.Contains(index)))
                {
                    return new HashSet<int>();
                }

                isTrackListChanged = true;
                continue;
            }

            present.RemoveWhere(index => chosen.Contains(index) == (operation.Kind == TrackOperationKind.Remove));
        }

        return Enumerable.Range(0, score.Tracks.Count).Where(index => !present.Contains(index) || !kept.Contains(index)).ToHashSet();
    }
}
