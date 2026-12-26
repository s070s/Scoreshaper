using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>A note's name on a staff: its letter (C to B) and its sharps (1, 2) or flats (-1, -2), 0 for none.</summary>
public readonly record struct NoteSpelling(char Letter, int Alter);

/// <summary>The name a staff gives a pitch: as its key signature shows it, or as a sign set on the note says.</summary>
public static class WrittenNoteNames
{
    private const string Letters = "CDEFGAB";

    // The order in which a key signature takes sharps; flats come in the opposite order.
    private const string SharpOrder = "FCGDAEB";

    private static readonly int[] LetterSemitones = [0, 2, 4, 5, 7, 9, 11];

    /// <param name="pitchClass">0 (C) to 11 (B).</param>
    /// <param name="sign">A forced sign decides the name when the pitch has one with that sign; otherwise the key does.</param>
    public static NoteSpelling Spell(int pitchClass, KeySignature key, NoteAccidentalMode sign) =>
        Forced(pitchClass, sign) ?? InKey(pitchClass, (int)key);

    private static NoteSpelling? Forced(int pitchClass, NoteAccidentalMode sign)
    {
        int? alter = sign switch
        {
            NoteAccidentalMode.ForceNatural => 0,
            NoteAccidentalMode.ForceSharp => 1,
            NoteAccidentalMode.ForceDoubleSharp => 2,
            NoteAccidentalMode.ForceFlat => -1,
            NoteAccidentalMode.ForceDoubleFlat => -2,
            _ => null,
        };
        return alter is { } wanted ? Named(pitchClass, _ => wanted) : null;
    }

    private static NoteSpelling InKey(int pitchClass, int fifths) =>
        // A note of the key, else a plain note with its natural sign, else the black key on the side of the key.
        Named(pitchClass, letter => AlterInKey(letter, fifths))
        ?? Named(pitchClass, _ => 0)
        ?? Named(pitchClass, _ => fifths < 0 ? -1 : 1)!.Value;

    private static int AlterInKey(char letter, int fifths)
    {
        int position = SharpOrder.IndexOf(letter, StringComparison.Ordinal);
        if (position < fifths)
        {
            return 1;
        }

        return position >= SharpOrder.Length + fifths ? -1 : 0;
    }

    private static NoteSpelling? Named(int pitchClass, Func<char, int> alterOf)
    {
        for (int index = 0; index < Letters.Length; index++)
        {
            int alter = alterOf(Letters[index]);
            int semitone = (LetterSemitones[index] + alter + MusicLimits.SemitonesPerOctave) % MusicLimits.SemitonesPerOctave;
            if (semitone == pitchClass)
            {
                return new NoteSpelling(Letters[index], alter);
            }
        }

        return null;
    }
}
