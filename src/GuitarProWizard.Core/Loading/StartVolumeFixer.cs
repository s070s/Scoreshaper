using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Some songs start a track at volume 0 and turn it up with a volume change on a beat. The mixer takes the start volume as the track's own volume, so such a track gets the
/// level of its first change above 0, as long as that lets no note sound that was silent. The changes stay as they are.
/// </summary>
public static class StartVolumeFixer
{
    public static void Fix(Score score)
    {
        foreach (var track in score.Tracks.Where(track => track.PlaybackInfo.Volume == 0))
        {
            GiveFirstVolume(track);
        }
    }

    private static void GiveFirstVolume(Track track)
    {
        var beats = Building.ScoreFacts.AllBeats(track)
            .OrderBy(beat => beat.Voice.Bar.Index).ThenBy(beat => beat.DisplayStart)
            .ToList();
        var changes = beats
            .SelectMany(beat => beat.Automations.Where(change => change.Type == AutomationType.Volume).Select(change => (Beat: beat, change.Value)))
            .ToList();
        int first = changes.FindIndex(change => change.Value > 0);
        if (first < 0)
        {
            return;
        }

        var firstNoteBeat = beats.Find(beat => beat.Notes.Count > 0);
        // A note before the first change above 0 stays silent without the start volume only when a change to 0 stands at or before it.
        bool isNoNoteBefore = firstNoteBeat is null || !IsBefore(firstNoteBeat, changes[first].Beat);
        bool isSetByAnotherChange = firstNoteBeat is not null && changes.Exists(change => change.Value == 0 && !IsBefore(firstNoteBeat, change.Beat));
        if (isNoNoteBefore || isSetByAnotherChange)
        {
            track.PlaybackInfo.Volume = changes[first].Value;
        }
    }

    private static bool IsBefore(Beat beat, Beat other) =>
        beat.Voice.Bar.Index < other.Voice.Bar.Index || (beat.Voice.Bar.Index == other.Voice.Bar.Index && beat.DisplayStart < other.DisplayStart);
}
