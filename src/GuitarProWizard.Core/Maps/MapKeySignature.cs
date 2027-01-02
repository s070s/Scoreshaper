using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Maps;

/// <summary>
/// The key signature that fits the notes of a scale. A seven-note scale with the notes of a major scale takes its signature (E Lydian has the five sharps of
/// B major). Any other scale takes the one that leaves the fewest of its notes to be written with a sign of their own; of several such signatures the one
/// nearest to the plain major or minor key of the root.
/// </summary>
public static class MapKeySignature
{
    public const int MostAccidentals = 7;
    private const int MinorThird = 3;
    private const int MajorThird = 4;
    private const int MinorSeventh = 10;
    private const int SharpsOfFSharpMajor = 6;

    /// <summary>-7 (seven flats) to 7 (seven sharps).</summary>
    public static int For(ScaleChoice choice)
    {
        int plain = PlainSignature(choice);
        return Enumerable.Range(-MostAccidentals, (2 * MostAccidentals) + 1)
            .OrderBy(signature => NotesOutside(choice, signature))
            .ThenBy(signature => Steps(signature, plain))
            .ThenBy(Math.Abs)
            // F sharp and G flat major have six signs each: ScoreShaper names that key with sharps.
            .ThenBy(signature => signature == SharpsOfFSharpMajor ? 0 : 1)
            .First();
    }

    /// <summary>True when the scale is a kind of minor, so its signature is shown as that of a minor key: it has a minor third and no major one, or neither of them and a minor seventh.</summary>
    public static bool IsMinor(ScaleChoice choice)
    {
        var steps = choice.Scale.Intervals;
        return !steps.Contains(MajorThird) && (steps.Contains(MinorThird) || steps.Contains(MinorSeventh));
    }

    /// <summary>Whether the black keys are named with flats (Bb) in this scale. Without sharps or flats in the signature the notes outside it decide.</summary>
    public static bool UseFlats(ScaleChoice choice)
    {
        int signature = For(choice);
        return signature != 0 ? signature < 0 : ScaleText.NoteNames(choice).Any(name => name.EndsWith('b'));
    }

    /// <summary>The name of the scale's root as the scale spells it: "Db" for Db Lydian, "C#" for C# Dorian.</summary>
    public static string RootName(ScaleChoice choice) => KeyNames.PitchClassName(choice.Root, UseFlats(choice));

    private static int PlainSignature(ScaleChoice choice) =>
        KeyNames.UsualKey(IsMinor(choice) ? choice.Root + MinorThird : choice.Root).Signature;

    private static int NotesOutside(ScaleChoice choice, int signature)
    {
        int majorRoot = KeyNames.ClassOfSignature(signature);
        return choice.Scale.Intervals.Count(step => !KeyNames.Contains(majorRoot, choice.Root + step));
    }

    /// <summary>How many sharps or flats apart two signatures are, counted round the circle of twelve keys.</summary>
    private static int Steps(int first, int second)
    {
        int apart = KeyNames.Modulo(first - second, KeyNames.KeyCount);
        return Math.Min(apart, KeyNames.KeyCount - apart);
    }
}
