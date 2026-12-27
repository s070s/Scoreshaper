using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Export;

/// <summary>The spelling of a pitch: its letter (C to B), its sharp (1) or flat (-1) or 0, and its octave (middle C is C4).</summary>
public readonly record struct MusicXmlSpelling(string Step, int Alter, int Octave);

/// <summary>How MusicXML names a MIDI pitch: as the page does, by a sign set on the note or else by the key of the bar.</summary>
public static class MusicXmlPitch
{
    // The octaves that a MusicXML file can name.
    private const int HighestOctave = 9;

    public static MusicXmlSpelling Spell(int pitch, KeySignature key, NoteAccidentalMode sign)
    {
        var name = WrittenNoteNames.Spell(pitch % MusicLimits.SemitonesPerOctave, key, sign);
        // B sharp counts to the octave below its sound, C flat to the one above.
        int octave = KeySpelling.OctaveOf(pitch - name.Alter);
        if (octave is < 0 or > HighestOctave)
        {
            // At the two ends of the range the other name has no octave: the plain one of C major stays.
            return Spell(pitch, KeySignature.C, NoteAccidentalMode.Default);
        }

        return new MusicXmlSpelling(name.Letter.ToString(), name.Alter, octave);
    }
}
