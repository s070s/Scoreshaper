using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which notes have a name with a sharp or a flat, judged by the pitch as it is written (without the bend).</summary>
internal static class AccidentalNames
{
    private const int SemitonesInOctave = 12;

    private static readonly int[] BlackKeys = [1, 3, 6, 8, 10];

    /// <summary>The white keys with a second name: B sharp for C and E sharp for F.</summary>
    private static readonly int[] WhiteWithSharp = [0, 5];

    /// <summary>The white keys with a second name: F flat for E and C flat for B.</summary>
    private static readonly int[] WhiteWithFlat = [4, 11];

    /// <summary>0 (C) to 11 (B) of the note as it is drawn: a staff with a written pitch shows it higher or lower than it sounds.</summary>
    public static int WrittenPitchClass(Note note) =>
        (int)(((note.DisplayValueWithoutBend % SemitonesInOctave) + SemitonesInOctave) % SemitonesInOctave);

    public static bool IsBlackKey(Note note) => BlackKeys.Contains(WrittenPitchClass(note));

    public static bool IsBlackKey(int pitchClass) => BlackKeys.Contains(pitchClass);

    /// <summary>Whether the note can be written with this sign (<see cref="NoteAccidentalMode.ForceSharp"/> or ForceFlat).</summary>
    public static bool HasName(Note note, NoteAccidentalMode sign)
    {
        var whiteKeys = sign == NoteAccidentalMode.ForceFlat ? WhiteWithFlat : WhiteWithSharp;
        return IsBlackKey(note) || whiteKeys.Contains(WrittenPitchClass(note));
    }
}
