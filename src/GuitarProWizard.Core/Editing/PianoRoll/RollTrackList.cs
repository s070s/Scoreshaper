using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

using GuitarProWizard.Core.Music;

/// <summary>One line of the roll's track list (FR-S07): the track's place in the song (0-based), its shown name, whether its notes are shown, and whether it is the active track.</summary>
public sealed record RollTrackRow(int Index, string Name, bool IsShown, bool IsActive, bool IsDrums);

/// <summary>
/// The track list beside the roll (FR-S07): every track of the song with an eye that shows or hides its faint notes in the roll (the Editor's own shown
/// tracks, so the score follows the eye as the check box in the track strip does). The rules: the active track is always shown (the roll edits it), and at least one track stays
/// shown. Nothing here changes the song.
/// </summary>
public static class RollTrackList
{
    /// <summary>The lines of the list, in song order; <paramref name="shownTracks"/> are the Editor's shown tracks and <paramref name="activeTrack"/> the track the roll edits.</summary>
    public static List<RollTrackRow> RowsOf(Score score, IReadOnlyList<int> shownTracks, int activeTrack)
    {
        var names = ShownTrackNames.Of(score);
        return [.. score.Tracks.Select((track, index) => new RollTrackRow(
            index, names[index], shownTracks.Contains(index) || index == activeTrack, index == activeTrack, RollDrumRows.IsDrumView(track.Staves[0])))];
    }

    /// <summary>
    /// The shown tracks after the eye of a track was clicked: a shown track is hidden and a hidden one shown, except that the active track stays shown.
    /// The result is in song order; a track that is not in the song changes nothing.
    /// </summary>
    public static IReadOnlyList<int> Toggled(IReadOnlyList<int> shownTracks, int track, int activeTrack, int trackCount)
    {
        var shown = shownTracks.Where(index => index >= 0 && index < trackCount).ToHashSet();
        if (activeTrack >= 0 && activeTrack < trackCount)
        {
            shown.Add(activeTrack);
        }

        bool isOtherTrack = track >= 0 && track < trackCount && track != activeTrack;
        if (isOtherTrack && !shown.Remove(track))
        {
            shown.Add(track);
        }

        return [.. shown.Order()];
    }
}
