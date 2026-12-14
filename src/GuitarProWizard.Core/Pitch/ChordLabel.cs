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

    private static readonly int[] ThirdOffsets = [3, 4];
    private static readonly int[] FifthOffsets = [6, 7, 8];
    private static readonly int[] NaturalAdditions = [14, 17, 21];

    /// <summary>The chord name: root, kind, added and left-out tones, slash bass ("C7add9/E"). Notes are spelled with flats when <paramref name="useFlats"/>.</summary>
    public static string Name(ChordSpec spec, bool useFlats) =>
        Note(spec.Root, useFlats) + spec.Quality.Suffix + Extras(spec) + Slash(spec, useFlats);

    /// <summary>
    /// The Roman numeral of the chord in the key that starts on <paramref name="keyClass"/> (0-11): the major key by default ("vi" for Am in C, "V7" for G7 in C),
    /// or the natural minor key when <paramref name="isMinorKey"/> ("i" for Am in A minor, "III" for C).
    /// </summary>
    public static string Roman(ChordSpec spec, int keyClass, bool useFlats, bool isMinorKey = false)
    {
        string numeral = (isMinorKey ? MinorKeyNumerals : Numerals)[KeyNames.Modulo(spec.Root - keyClass, MusicLimits.SemitonesPerOctave)];
        int letterStart = numeral.Length - numeral.TrimStart('b', '#').Length;
        string written = numeral[..letterStart] + (spec.Quality.IsMinor ? numeral[letterStart..].ToLowerInvariant() : numeral[letterStart..]);
        return written + spec.Quality.RomanSuffix + Extras(spec) + Slash(spec, useFlats);
    }

    private static string Note(int pitchClass, bool useFlats) => KeyNames.PitchClassName(pitchClass, useFlats);

    private static string Slash(ChordSpec spec, bool useFlats)
    {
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
