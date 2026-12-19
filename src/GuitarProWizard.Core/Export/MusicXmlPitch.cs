using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Export;

/// <summary>The spelling of a pitch: its letter (C to B), its sharp (1) or flat (-1) or 0, and its octave (middle C is C4).</summary>
public readonly record struct MusicXmlSpelling(string Step, int Alter, int Octave);

/// <summary>How MusicXML names a MIDI pitch: with sharps or flats, as the key of the bar spells it.</summary>
public static class MusicXmlPitch
{
    public static MusicXmlSpelling Spell(int pitch, bool useFlats)
    {
        string name = KeyNames.PitchClassName(pitch, useFlats);
        int alter = name.Length == 1 ? 0 : name[1] == '#' ? 1 : -1;
        return new MusicXmlSpelling(name[..1], alter, KeySpelling.OctaveOf(pitch));
    }
}
