using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A beat whose chord name points to no chord of its staff (a damaged file, or one saved after "Double staff" of an older version) stops alphaTab's drawing,
/// so such a name is taken off when the song is read.
/// </summary>
internal static class MissingChordFixer
{
    public static void Fix(Score score)
    {
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            Fix(staff);
        }
    }

    public static void Fix(Staff staff)
    {
        var beats = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
        foreach (var beat in beats.Where(beat => !string.IsNullOrEmpty(beat.ChordId)))
        {
            if (staff.Chords == null || !staff.Chords.Has(beat.ChordId!))
            {
                beat.ChordId = null;
            }
        }
    }
}
