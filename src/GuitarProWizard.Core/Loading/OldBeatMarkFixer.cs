using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Two marks of a beat of a Guitar Pro 3 file that alphaTab does not read right: it takes the finger vibrato for a vibrato of the whammy bar,
/// and it passes over the depth of a dive with the bar. The byte reader hands over both.
/// Versions 4 and 5 also set a vibrato on single points of a bend, which alphaTab drops; the note or the beat gets the mark.
/// </summary>
internal static class OldBeatMarkFixer
{
    private const int FingerVibratoBit = 0x01;
    private const int BarVibratoBit = 0x02;

    // The file counts 100 for a whole tone, alphaTab 4 quarter tones.
    private const double DepthPerQuarterTone = 25;

    // The places of a whammy curve run from 0 to 60 over the beat.
    private const double DiveMiddle = 30;
    private const double BeatEnd = 60;

    public static void Fix(OldFileSong song)
    {
        foreach (var fileBeat in song.Beats)
        {
            MoveFingerVibratoToTheNotes(fileBeat);
            AddDive(fileBeat);
            MarkCurveVibrato(fileBeat);
        }
    }

    // Guitar Pro 7 and 8 keep no place inside the bend either. A mark the note or beat has already stays.
    private static void MarkCurveVibrato(OldFileBeat fileBeat)
    {
        if (fileBeat.DiveVibrato > 0 && fileBeat.Beat.Vibrato == VibratoType.None)
        {
            fileBeat.Beat.Vibrato = VibratoType.Slight;
        }

        foreach (var note in fileBeat.Notes.Where(note => note.BendVibrato > 0 && note.Note.Vibrato == VibratoType.None))
        {
            note.Note.Vibrato = VibratoType.Slight;
        }
    }

    private static void MoveFingerVibratoToTheNotes(OldFileBeat fileBeat)
    {
        if ((fileBeat.VibratoBits & FingerVibratoBit) == 0)
        {
            return;
        }

        foreach (var note in fileBeat.Beat.Notes)
        {
            note.Vibrato = VibratoType.Slight;
        }

        if ((fileBeat.VibratoBits & BarVibratoBit) == 0)
        {
            fileBeat.Beat.Vibrato = VibratoType.None;
        }
    }

    // The bar goes down to the depth of the file and comes back.
    private static void AddDive(OldFileBeat fileBeat)
    {
        if (fileBeat.DiveDepth is not > 0)
        {
            return;
        }

        double lowest = -fileBeat.DiveDepth.Value / DepthPerQuarterTone;
        fileBeat.Beat.AddWhammyBarPoint(new BendPoint(0, 0));
        fileBeat.Beat.AddWhammyBarPoint(new BendPoint(DiveMiddle, lowest));
        fileBeat.Beat.AddWhammyBarPoint(new BendPoint(BeatEnd, 0));
    }
}
