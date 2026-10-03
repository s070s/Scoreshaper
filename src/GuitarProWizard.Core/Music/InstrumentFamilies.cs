using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

public enum InstrumentFamily { Guitars, Bass, Drums, Keys, Vocals, Strings, Winds, Synth, Other }

/// <summary>
/// Family from the track's instrument sound (General MIDI program); drum tracks → Drums;
/// names containing "vocal", "voice" or "vox" → Vocals. OWNER: module C.
/// </summary>
public static class InstrumentFamilies
{
    private static readonly string[] VocalNameWords = ["vocal", "voice", "vox"];

    // General MIDI program groups: last program number of each group and its family.
    // 0-23 piano, chromatic percussion, organ; 24-31 guitar; 32-39 bass; 40-51 strings and ensembles;
    // 52-54 choir and voice; 55 orchestra hit; 56-79 brass, reed, pipe; 80-103 synth; 104-127 ethnic, percussive, effects.
    private static readonly (int LastProgram, InstrumentFamily Family)[] ProgramGroups =
    [
        (23, InstrumentFamily.Keys),
        (31, InstrumentFamily.Guitars),
        (39, InstrumentFamily.Bass),
        (51, InstrumentFamily.Strings),
        (54, InstrumentFamily.Vocals),
        (55, InstrumentFamily.Other),
        (79, InstrumentFamily.Winds),
        (103, InstrumentFamily.Synth),
        (127, InstrumentFamily.Other),
    ];

    public static InstrumentFamily Of(Track track)
    {
        if (track.IsPercussion)
        {
            return InstrumentFamily.Drums;
        }

        if (HasVocalName(track.Name ?? ""))
        {
            return InstrumentFamily.Vocals;
        }

        return OfProgram((int)track.PlaybackInfo.Program);
    }

    /// <summary>Family of a General MIDI program number (0-127); not for drum tracks.</summary>
    public static InstrumentFamily OfProgram(int program)
    {
        foreach (var group in ProgramGroups)
        {
            if (program <= group.LastProgram)
            {
                return group.Family;
            }
        }

        return InstrumentFamily.Other;
    }

    /// <summary>Accepts family names in any case ("guitars", "Bass").</summary>
    public static bool TryParse(string text, out InstrumentFamily family)
    {
        string trimmed = (text ?? "").Trim();
        foreach (var candidate in Enum.GetValues<InstrumentFamily>())
        {
            if (string.Equals(candidate.ToString(), trimmed, StringComparison.OrdinalIgnoreCase))
            {
                family = candidate;
                return true;
            }
        }

        family = InstrumentFamily.Other;
        return false;
    }

    /// <summary>All family names joined with commas, for error messages.</summary>
    public static string NameList() => string.Join(", ", Enum.GetNames<InstrumentFamily>());

    private static bool HasVocalName(string name)
    {
        foreach (string word in VocalNameWords)
        {
            if (name.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
