using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>Pure pitch helpers for typing notes on the staff. Pitches are MIDI numbers; a result outside 0-127 is null.</summary>
public static class PitchInput
{
    private static readonly Dictionary<char, int> LetterSemitones = new()
    {
        ['C'] = 0,
        ['D'] = 2,
        ['E'] = 4,
        ['F'] = 5,
        ['G'] = 7,
        ['A'] = 9,
        ['B'] = 11,
    };

    // The semitones of the major scale above its first note; a minor key uses the scale of its relative major.
    private static readonly int[] MajorScale = [0, 2, 4, 5, 7, 9, 11];

    // Going once round the circle of fifths adds seven semitones: one sharp = a fifth above C.
    private const int SemitonesPerFifth = 7;

    private const int HalfOctave = MusicLimits.SemitonesPerOctave / 2;

    // The staff's letters from C up, as HitTest counts them.
    private const string LetterOrder = "CDEFGAB";

    /// <summary>
    /// The note with this letter (A-G, either case) nearest to the previous note; a tritone away goes up. The key signature (sharps positive,
    /// flats negative) raises or lowers the letter as it does on the staff. Null for another character.
    /// </summary>
    public static int? FromLetter(char letter, int previousPitch, int keySignature = 0)
    {
        char name = char.ToUpperInvariant(letter);
        if (!LetterSemitones.TryGetValue(name, out int natural))
        {
            return null;
        }

        int letterSemitone = natural + HitTest.KeyShift(keySignature, LetterOrder.IndexOf(name));

        // The twelve pitches from five below to six above the previous note hold each letter once.
        int lowestCandidate = previousPitch - HalfOctave + 1;
        int pitch = lowestCandidate + Wrap(letterSemitone - lowestCandidate);
        if (pitch < MusicLimits.LowestMidiNumber)
        {
            pitch += MusicLimits.SemitonesPerOctave;
        }
        else if (pitch > MusicLimits.HighestMidiNumber)
        {
            pitch -= MusicLimits.SemitonesPerOctave;
        }

        return InRange(pitch);
    }

    /// <summary>
    /// The next note of the key's scale above (direction 1) or below (direction -1) the pitch; a pitch outside the scale
    /// goes to the nearest scale note in that direction. <paramref name="keySignature"/> is alphaTab's: sharps as
    /// positive numbers, flats as negative (-7 to 7).
    /// </summary>
    public static int? StepInKey(int pitch, int direction, int keySignature)
    {
        int tonic = Wrap(keySignature * SemitonesPerFifth);
        int step = pitch;
        do
        {
            step += direction;
        }
        while (step >= MusicLimits.LowestMidiNumber && step <= MusicLimits.HighestMidiNumber && !IsInScale(step, tonic));

        return InRange(step);
    }

    /// <summary>The same note an octave higher (direction 1) or lower (direction -1).</summary>
    public static int? StepOctave(int pitch, int direction) => InRange(pitch + direction * MusicLimits.SemitonesPerOctave);

    private static bool IsInScale(int pitch, int tonic) => MajorScale.Contains(Wrap(pitch - tonic));

    /// <summary>The number modulo 12 (0-11), also for negative numbers.</summary>
    private static int Wrap(int semitones) =>
        (semitones % MusicLimits.SemitonesPerOctave + MusicLimits.SemitonesPerOctave) % MusicLimits.SemitonesPerOctave;

    private static int? InRange(int pitch) =>
        pitch >= MusicLimits.LowestMidiNumber && pitch <= MusicLimits.HighestMidiNumber ? pitch : null;
}
