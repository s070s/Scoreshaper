using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A Guitar Pro 6 to 8 file counts the frets of a chord box from the start of the box and writes 0 for an open string. alphaTab adds the start of the box to
/// that 0 too, so an open string of a box high on the neck reads as a fret one below the box.
/// </summary>
internal static class ChordBoxFixer
{
    /// <summary>
    /// <paramref name="isOwnFile"/>: the app writes a pressed string always as 1 or more, so there such a string is always open. In another file it is
    /// a pressed string when a beat with the chord plays that very fret on it; then the box starts one fret lower.
    /// </summary>
    public static void OpenTheOpenStrings(Score score, bool isOwnFile)
    {
        var beats = ScoreFacts.AllBeats(score).Where(beat => beat.HasChord).ToLookup(beat => beat.Chord!);
        foreach (var chord in ChordsAboveTheNut(score))
        {
            int below = (int)chord.FirstFret - 1;
            bool hasPressed = false;
            for (int index = 0; index < chord.Strings.Count; index++)
            {
                if ((int)chord.Strings[index] != below)
                {
                    continue;
                }

                // The box lists the highest string first; a note counts from the lowest.
                int stringNumber = chord.Strings.Count - index;
                if (!isOwnFile && IsPlayed(beats[chord], stringNumber, below))
                {
                    hasPressed = true;
                }
                else
                {
                    chord.Strings[index] = 0;
                }
            }

            if (hasPressed)
            {
                chord.FirstFret = below;
            }
        }
    }

    /// <summary>A box cannot show a dot below its first fret, and the Chord box window refuses it: such a box starts at its lowest dot.</summary>
    public static void StartAtTheLowestDot(Score score)
    {
        foreach (var chord in ChordsAboveTheNut(score))
        {
            var pressed = chord.Strings.Where(fret => fret > 0).ToList();
            if (pressed.Count > 0 && pressed.Min() < chord.FirstFret)
            {
                chord.FirstFret = pressed.Min();
            }
        }
    }

    // Staves may share chord objects; each is looked at once.
    private static List<Chord> ChordsAboveTheNut(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Chords?.Values() ?? [])
            .Where(chord => chord.FirstFret > ChordBox.LowestFirstFret)
            .Distinct()
            .ToList();

    private static bool IsPlayed(IEnumerable<Beat> beats, int stringNumber, int fret) =>
        beats.SelectMany(beat => beat.Notes).Any(note => (int)note.String == stringNumber && (int)note.Fret == fret);
}
