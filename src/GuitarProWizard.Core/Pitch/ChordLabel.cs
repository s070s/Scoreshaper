using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>What is written above a built chord.</summary>
public enum ChordLabelStyle
{
    /// <summary>The chord name: Am7, G7, C/E.</summary>
    ChordName,

    /// <summary>The Roman numeral in the song key: vi7, V7, I/E.</summary>
    RomanNumeral,

    /// <summary>Nothing.</summary>
    None,
}

/// <summary>The words above a chord: its name ("Am7") or its Roman numeral in a key ("vi7").</summary>
public static class ChordLabel
{
    // The step of the major scale above the key note, with its accidental: a small numeral for a minor-sounding chord.
    private static readonly string[] Numerals = ["I", "bII", "II", "bIII", "III", "IV", "#IV", "V", "bVI", "VI", "bVII", "VII"];

    // The same for a minor key counted from its first note (A in A minor): the numerals of the natural minor scale, so C in A minor is III and G is VII.
    private static readonly string[] MinorKeyNumerals = ["I", "bII", "II", "III", "#III", "IV", "#IV", "V", "VI", "#VI", "VII", "#VII"];

    // The numerals of the seven notes of a scale, in order.
    private static readonly string[] Degrees = ["I", "II", "III", "IV", "V", "VI", "VII"];
    private const int NotesOfANumeralScale = 7;
    private const int MinorThird = 3;
    private const int MajorThird = 4;

    private static readonly int[] ThirdOffsets = [3, 4];
    private static readonly int[] FifthOffsets = [6, 7, 8];
    private static readonly int[] NaturalAdditions = [14, 17, 21];

    /// <summary>The chord name: root, kind, added and left-out tones, slash bass ("C7add9/E"). Notes are spelled with flats when <paramref name="useFlats"/>.</summary>
    public static string Name(ChordSpec spec, bool useFlats) =>
        Note(spec.Root, useFlats) + spec.Quality.Suffix + Extras(spec) + Slash(spec, useFlats);

    /// <summary>
    /// The Roman numeral of the chord counted in <paramref name="key"/> ("vi" for Am in C major, "i" in A minor), so that reading it in the same scale gives
    /// the same root. A root that no numeral of the scale can say (a custom scale with a wide gap) gives the chord name.
    /// </summary>
    public static string Roman(ChordSpec spec, ScaleChoice key, bool useFlats)
    {
        string? numeral = NumeralOf(KeyNames.Modulo(spec.Root - key.Root, MusicLimits.SemitonesPerOctave), key.Scale.Intervals);
        if (numeral is null)
        {
            return Name(spec, useFlats);
        }

        int letterStart = numeral.Length - numeral.TrimStart('b', '#').Length;
        string written = numeral[..letterStart] + (spec.Quality.IsMinor ? numeral[letterStart..].ToLowerInvariant() : numeral[letterStart..]);
        return written + spec.Quality.RomanSuffix + Extras(spec) + Slash(spec, useFlats);
    }

    /// <summary>
    /// The plain numeral of the scale note; for a root outside the scale the usual major or minor word when it reads back to the same root in this scale,
    /// else the next note's numeral with "b", else the one before with "#". A scale without seven notes keeps the usual words.
    /// </summary>
    private static string? NumeralOf(int offset, IReadOnlyList<int> scale)
    {
        bool isMinor = scale.Contains(MinorThird) && !scale.Contains(MajorThird);
        string usual = (isMinor ? MinorKeyNumerals : Numerals)[offset];
        if (scale.Count != NotesOfANumeralScale)
        {
            return usual;
        }

        var steps = scale.ToList();
        int degree = steps.IndexOf(offset);
        if (degree >= 0)
        {
            return Degrees[degree];
        }

        if (OffsetReadFrom(usual, steps) == offset)
        {
            return usual;
        }

        int above = steps.IndexOf(KeyNames.Modulo(offset + 1, MusicLimits.SemitonesPerOctave));
        if (above >= 0)
        {
            return "b" + Degrees[above];
        }

        int below = steps.IndexOf(KeyNames.Modulo(offset - 1, MusicLimits.SemitonesPerOctave));
        return below >= 0 ? "#" + Degrees[below] : null;
    }

    private static int OffsetReadFrom(string numeral, List<int> steps)
    {
        int accidental = numeral[0] switch { 'b' => -1, '#' => 1, _ => 0 };
        int step = steps[Array.IndexOf(Degrees, numeral.TrimStart('b', '#'))];
        return KeyNames.Modulo(step + accidental, MusicLimits.SemitonesPerOctave);
    }

    private static string Note(int pitchClass, bool useFlats) => KeyNames.PitchClassName(pitchClass, useFlats);

    private static string Slash(ChordSpec spec, bool useFlats)
    {
        // Drop 2 and Drop 3 move an inner tone to the bottom, so a slash from the inversion alone would name the wrong lowest note.
        if (spec.Bass is null && spec.Voicing is ChordVoicing.Drop2 or ChordVoicing.Drop3)
        {
            return "";
        }

        int bass = ChordVoicings.BassClass(spec);
        return bass == KeyNames.Modulo(spec.Root, MusicLimits.SemitonesPerOctave) ? "" : "/" + Note(bass, useFlats);
    }

    /// <summary>The added interval ("add9", "(b9)") and the left-out tones ("(no3)"), only where they change the chord.</summary>
    private static string Extras(ChordSpec spec)
    {
        string text = "";
        var kind = spec.Quality.Offsets;
        if (ChordQualities.OffsetOf(spec.Added) is { } added && !kind.Any(offset => KeyNames.Modulo(offset - added, MusicLimits.SemitonesPerOctave) == 0))
        {
            text += NaturalAdditions.Contains(added) ? "add" + spec.Added : $"({spec.Added})";
        }

        var left = new List<string>();
        AddLeftOut(left, spec.OmitRoot, kind, [0], "no1");
        AddLeftOut(left, spec.OmitThird, kind, ThirdOffsets, "no3");
        AddLeftOut(left, spec.OmitFifth, kind, FifthOffsets, "no5");
        return left.Count == 0 ? text : $"{text}({string.Join(",", left)})";
    }

    private static void AddLeftOut(List<string> left, bool isOmitted, IReadOnlyList<int> kind, int[] offsets, string words)
    {
        if (isOmitted && kind.Any(offsets.Contains))
        {
            left.Add(words);
        }
    }
}
