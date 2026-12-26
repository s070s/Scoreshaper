using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A text song can say that a track sounds higher or lower than it is written (\transpose). A Guitar Pro file has no place
/// for that, so the shift is moved into the notes; every note sounds as before.
/// </summary>
internal static class TranspositionFixer
{
    public static void Fix(Score score)
    {
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            int shift = (int)staff.TranspositionPitch;
            if (!staff.IsPercussion && shift != 0)
            {
                MoveIntoNotes(staff, shift);
            }
        }
    }

    private static void MoveIntoNotes(Staff staff, int shift)
    {
        var notes = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();
        if (!staff.IsStringed)
        {
            foreach (var note in notes)
            {
                int writtenPitch = (int)note.Octave * MusicLimits.SemitonesPerOctave + (int)note.Tone;
                note.Octave = (writtenPitch - shift) / MusicLimits.SemitonesPerOctave;
                note.Tone = (writtenPitch - shift) % MusicLimits.SemitonesPerOctave;
            }
        }
        else if (notes.All(note => FitsOnTheFrets(staff, note, shift)))
        {
            notes.ForEach(note => note.Fret -= shift);
        }
        else
        {
            // A new list: tunings of alphaTab's standard list are shared between songs.
            var lowered = staff.StringTuning.Tunings.Select(openString => openString - shift).ToList();
            staff.StringTuning = new Tuning(staff.StringTuning.Name, lowered, false);
        }

        // The second note of a trill is stored as a finished pitch.
        foreach (var note in notes.Where(note => note.IsTrill))
        {
            note.TrillValue -= shift;
        }

        staff.TranspositionPitch = 0;
    }

    /// <summary>A natural harmonic takes its pitch from the string, not from the fret, so it needs the tuning.</summary>
    private static bool FitsOnTheFrets(Staff staff, Note note, int shift) =>
        note.HarmonicType != HarmonicType.Natural
        && StaffPitch.FretFits(staff, (int)note.Fret - shift)
        && (!note.IsTrill || note.TrillValue - shift >= note.StringTuning);
}
