using System.Globalization;
using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Music;

/// <summary>Note names: C4 = middle C = MIDI 60; sharps and flats allowed (C#4, Db4). OWNER: module C.</summary>
public static class NoteNames
{
    private const int SemitonesPerOctave = 12;
    private const int LowestPitch = 0;
    private const int HighestPitch = 127;

    private static readonly string[] SharpNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    private static readonly Dictionary<char, int> LetterSemitones = new()
    {
        ['C'] = 0, ['D'] = 2, ['E'] = 4, ['F'] = 5, ['G'] = 7, ['A'] = 9, ['B'] = 11,
    };

    // Letter, optional sharp/flat, octave (may be negative: C-1 = 0).
    private static readonly Regex NotePattern = new(@"^([A-Ga-g])([#b]?)(-?\d{1,2})$", RegexOptions.CultureInvariant);

    public static bool TryParse(string? text, out int midiPitch)
    {
        midiPitch = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var match = NotePattern.Match(text.Trim());
        if (!match.Success)
        {
            return false;
        }

        int letterSemitone = LetterSemitones[char.ToUpperInvariant(match.Groups[1].Value[0])];
        int accidental = AccidentalOffset(match.Groups[2].Value);
        int octave = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);

        // Octave -1 starts at MIDI 0, so C4 = (4 + 1) * 12 = 60.
        int pitch = (octave + 1) * SemitonesPerOctave + letterSemitone + accidental;
        if (pitch < LowestPitch || pitch > HighestPitch)
        {
            return false;
        }

        midiPitch = pitch;
        return true;
    }

    /// <summary>MIDI pitch → name with sharps, e.g. 61 → "C#4".</summary>
    public static string ToName(int midiPitch)
    {
        int octaveStart = (int)Math.Floor(midiPitch / (double)SemitonesPerOctave);
        int semitone = midiPitch - octaveStart * SemitonesPerOctave;
        int octave = octaveStart - 1;
        return SharpNames[semitone] + octave.ToString(CultureInfo.InvariantCulture);
    }

    private static int AccidentalOffset(string accidental)
    {
        if (accidental == "#")
        {
            return 1;
        }

        if (accidental == "b")
        {
            return -1;
        }

        return 0;
    }
}
