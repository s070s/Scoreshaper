using AlphaTab.Model;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// The changes of sound, bank, volume and pan that stand on beats. They work on the whole track, so both merges of tracks
/// take those of the joined tracks out: the merged track plays the first track's sound.
/// </summary>
internal static class TrackSoundChanges
{
    // alphaTab gives Bank the number of SyncPoint; a beat holds no sync points, those are kept on the master bar.
    private static readonly AutomationType[] Types = [AutomationType.Instrument, AutomationType.Bank, AutomationType.Volume, AutomationType.Balance];

    public static void Remove(IEnumerable<Beat> beats)
    {
        foreach (var beat in beats)
        {
            foreach (var change in beat.Automations.Where(IsSoundChange).ToList())
            {
                beat.Automations.Remove(change);
            }
        }
    }

    /// <summary>The change of each kind that comes last in these beats of one bar.</summary>
    public static List<Automation> LastOfEachKind(IEnumerable<Beat> beats) =>
        [.. beats.SelectMany(beat => beat.Automations.Where(IsSoundChange).Select(change => (beat.PlaybackStart, Change: change)))
            .OrderBy(entry => entry.PlaybackStart).ThenBy(entry => entry.Change.RatioPosition)
            .GroupBy(entry => entry.Change.Type)
            .Select(kind => kind.Last().Change)];

    private static bool IsSoundChange(Automation change) => Types.Contains(change.Type);
}
