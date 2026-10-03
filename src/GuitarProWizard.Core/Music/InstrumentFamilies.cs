using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

public enum InstrumentFamily { Guitars, Bass, Drums, Keys, Vocals, Strings, Winds, Synth, Other }

/// <summary>
/// Family from the track's instrument sound (General MIDI program); drum tracks → Drums;
/// names containing "vocal", "voice" or "vox" → Vocals. OWNER: module C.
/// </summary>
public static class InstrumentFamilies
{
    public static InstrumentFamily Of(Track track)
    {
        throw new NotImplementedException();
    }

    /// <summary>Accepts family names in any case ("guitars", "Bass").</summary>
    public static bool TryParse(string text, out InstrumentFamily family)
    {
        throw new NotImplementedException();
    }
}
