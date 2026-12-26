using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Repairs harmonics of old Guitar Pro files. A value in memory is a distance above the held fret. Version 5 stores the tapped fret itself, and alphaTab takes it
/// as the distance. It also loses the sounding note of some artificial ones. Version 3 has one kind of artificial harmonic, an octave up.
/// </summary>
internal static class OldHarmonicFixer
{
    private const int Octave = 12;
    private const int SemitonesPerOctave = 12;

    public static void Fix(Score score, int version, OldFileSong? song)
    {
        if (version == 3)
        {
            foreach (var note in NotesOfKind(score, HarmonicType.Artificial))
            {
                note.HarmonicValue = Octave;
            }
        }

        if (version != 5)
        {
            return;
        }

        foreach (var note in NotesOfKind(score, HarmonicType.Tap))
        {
            note.HarmonicValue = TappedValue((int)note.Fret, note.HarmonicValue);
        }

        // Null when the file cannot be followed: the artificial harmonics then stay as alphaTab read them.
        foreach (var fileNote in song?.Beats.SelectMany(beat => beat.Notes) ?? [])
        {
            FixArtificial(fileNote);
        }
    }

    private static IEnumerable<Note> NotesOfKind(Score score, HarmonicType kind) =>
        ScoreFacts.AllNotes(score).Where(note => note.HarmonicType == kind);

    /// <summary>The value of a tapped harmonic, from the value alphaTab made of the tapped fret.</summary>
    private static double TappedValue(int heldFret, double stored)
    {
        // Many tapped frets give 12, and songs write it for the octave of any held fret.
        if (stored == Octave)
        {
            return Octave;
        }

        // Cutting off the decimals would make fret 9 of fret 10, so the frets are looked up.
        var tappedFrets = HarmonicPitches.PlacesOfValue(stored);
        if (tappedFrets.Count == 0)
        {
            tappedFrets.Add((int)stored);
        }

        if (tappedFrets.Contains(heldFret + Octave))
        {
            return Octave;
        }

        foreach (int tapped in tappedFrets)
        {
            if (HarmonicPitches.TryValueOfPlace(tapped - heldFret, out double value))
            {
                return value;
            }
        }

        return Octave;
    }

    /// <summary>The file names the note that sounds and its octave mark; the value follows from how far that note is from the held one.</summary>
    private static void FixArtificial(OldFileNote fileNote)
    {
        var note = fileNote.Note;
        if (fileNote.Harmonic is not { } harmonic || note.HarmonicType != HarmonicType.Artificial)
        {
            return;
        }

        int sounding = harmonic.Note + (sbyte)harmonic.Accidental;
        int above = (sounding - (int)note.RealValueWithoutHarmonic) % SemitonesPerOctave;
        int interval = (above + SemitonesPerOctave) % SemitonesPerOctave;
        note.HarmonicValue = (harmonic.Octave, interval) switch
        {
            (2, 0) => 5,
            (2, 4) => 4,
            (2, 7) => 3.2,
            (1, 0) => Octave,
            (1, 7) => 7,
            _ => note.HarmonicValue,
        };
    }
}
