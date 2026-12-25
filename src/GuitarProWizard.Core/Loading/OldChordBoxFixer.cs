using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A .gp3, .gp4 or .gp5 chord can show only its name. alphaTab passes over that switch and shows every box, also an empty one for a chord that names no
/// finger positions.
/// </summary>
internal static class OldChordBoxFixer
{
    /// <summary><paramref name="song"/> holds the switches of the file; null when the file could not be followed, then only empty boxes go.</summary>
    public static void Fix(Score score, OldFileSong? song)
    {
        var chords = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Chords?.Values() ?? []);
        foreach (var chord in chords.Where(chord => !chord.Strings.Any(fret => fret >= 0)))
        {
            chord.ShowDiagram = false;
        }

        foreach (var beat in (song?.Beats ?? []).Where(beat => beat.ChordBoxSwitch == 0).Select(beat => beat.Beat))
        {
            var staff = beat.Voice.Bar.Staff;
            if (beat.ChordId is { } chordId && staff.Chords?.Has(chordId) == true)
            {
                beat.Chord!.ShowDiagram = false;
            }
        }
    }
}
