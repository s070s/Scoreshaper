using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// Turns the tones of a <see cref="ChordSpec"/> into exact pitches. The lowest tone is the one the inversion names (0 = the root), in the octave of
/// the root. Close puts every tone within one octave above the lowest, Open lifts the second-lowest tone an octave, Drop 2 and Drop 3
/// lower the second or third tone from the top of the close layout an octave, so their lowest note is an inner tone and not the one the inversion
/// names. A slash bass adds its note below the chord.
/// </summary>
public static class ChordVoicings
{
    private const int OpenNeeds = 3;
    private const int Drop2Needs = 3;
    private const int Drop3Needs = 4;

    /// <summary>The pitch class (0-11) of the lowest note: the slash bass, else the tone the inversion names.</summary>
    public static int BassClass(ChordSpec spec)
    {
        var offsets = ChordTones.Offsets(spec);
        return spec.Bass ?? KeyNames.Modulo(spec.Root + offsets[Math.Min(spec.Inversion, offsets.Count - 1)], MusicLimits.SemitonesPerOctave);
    }

    /// <summary>True when the chord asks for no inversion and no slash bass.</summary>
    public static bool StandsOnItsRoot(ChordSpec spec) => spec.Inversion == 0 && spec.Bass is null;

    /// <summary>
    /// The pitches, lowest first, of a close, open or drop voicing, <paramref name="octaveShift"/> octaves above the spec's root octave.
    /// Null for the guitar shape (it follows the track's tuning), for a voicing that needs more tones than the chord has, for an
    /// inversion the chord does not have, and for pitches outside 0-127.
    /// </summary>
    public static IReadOnlyList<int>? Pitches(ChordSpec spec, int octaveShift = 0)
    {
        var offsets = ChordTones.Offsets(spec);
        if (spec.Voicing == ChordVoicing.GuitarShape || spec.Inversion >= offsets.Count)
        {
            return null;
        }

        int rootPitch = (MusicLimits.SemitonesPerOctave * (spec.RootOctave + 1 + octaveShift)) + spec.Root;
        int lowestOffset = offsets[spec.Inversion];
        int lowest = rootPitch + KeyNames.Modulo(lowestOffset, MusicLimits.SemitonesPerOctave);
        var close = offsets.Select(offset => lowest + KeyNames.Modulo(offset - lowestOffset, MusicLimits.SemitonesPerOctave)).OrderBy(pitch => pitch).ToList();

        var pitches = Lay(spec.Voicing, close);
        if (pitches is null)
        {
            return null;
        }

        if (spec.Bass is { } bass)
        {
            // The bass goes below the lowest tone, less than an octave away; a bass that is the lowest tone already adds nothing.
            int distance = KeyNames.Modulo(pitches[0] - bass, MusicLimits.SemitonesPerOctave);
            if (distance > 0)
            {
                pitches.Insert(0, pitches[0] - distance);
            }
        }

        bool isInRange = pitches[0] >= MusicLimits.LowestMidiNumber && pitches[^1] <= MusicLimits.HighestMidiNumber;
        return isInRange ? pitches : null;
    }

    /// <summary>The close pitches laid out as the voicing says, lowest first; null when the chord has too few tones for it.</summary>
    private static List<int>? Lay(ChordVoicing voicing, List<int> close)
    {
        int count = close.Count;
        switch (voicing)
        {
            case ChordVoicing.Close:
                return close;
            case ChordVoicing.Open when count >= OpenNeeds:
                return Move(close, 1, MusicLimits.SemitonesPerOctave);
            case ChordVoicing.Drop2 when count >= Drop2Needs:
                return Move(close, count - 2, -MusicLimits.SemitonesPerOctave);
            case ChordVoicing.Drop3 when count >= Drop3Needs:
                return Move(close, count - 3, -MusicLimits.SemitonesPerOctave);
            default:
                return null;
        }
    }

    private static List<int> Move(List<int> pitches, int index, int semitones)
    {
        var moved = pitches.ToList();
        moved[index] += semitones;
        moved.Sort();
        return moved;
    }
}
