using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// A kind of chord: its dialog name, the letters written after the root ("m7"), the letters written after a Roman numeral ("7": the
/// minor sign is the small numeral itself), whether the Roman numeral is small, and its tones in semitones above the root.
/// A tone of 12 or more is a 9th, 11th or 13th (14 = the 9th), so the tones also give the order the chord is stacked in.
/// </summary>
public sealed record ChordQuality(string Name, string Suffix, string RomanSuffix, bool IsMinor, IReadOnlyList<int> Offsets);

/// <summary>The chord kinds a chord tool offers, plus the single added intervals.</summary>
public static class ChordQualities
{
    /// <summary>The "added interval" choice that adds nothing.</summary>
    public const string NoAddition = "None";

    /// <summary>The added intervals (each with its distance in semitones above the root) in the order a dialog lists them.</summary>
    private static readonly (string Name, int Offset)[] Additions = [("b9", 13), ("9", 14), ("#9", 15), ("11", 17), ("#11", 18), ("b13", 20), ("13", 21)];

    public static IReadOnlyList<ChordQuality> All { get; } =
    [
        new("Major", "", "", false, [0, 4, 7]),
        new("Minor", "m", "", true, [0, 3, 7]),
        new("Diminished", "dim", "°", true, [0, 3, 6]),
        new("Augmented", "aug", "+", false, [0, 4, 8]),
        new("Suspended 2", "sus2", "sus2", false, [0, 2, 7]),
        new("Suspended 4", "sus4", "sus4", false, [0, 5, 7]),
        new("6", "6", "6", false, [0, 4, 7, 9]),
        new("Minor 6", "m6", "6", true, [0, 3, 7, 9]),
        new("Dominant 7", "7", "7", false, [0, 4, 7, 10]),
        new("Major 7", "maj7", "maj7", false, [0, 4, 7, 11]),
        new("Minor 7", "m7", "7", true, [0, 3, 7, 10]),
        new("Minor Major 7", "mMaj7", "maj7", true, [0, 3, 7, 11]),
        new("Half-diminished 7", "m7b5", "ø7", true, [0, 3, 6, 10]),
        new("Diminished 7", "dim7", "°7", true, [0, 3, 6, 9]),
        new("7 Suspended 4", "7sus4", "7sus4", false, [0, 5, 7, 10]),
        new("Dominant 9", "9", "9", false, [0, 4, 7, 10, 14]),
        new("Major 9", "maj9", "maj9", false, [0, 4, 7, 11, 14]),
        new("Minor 9", "m9", "9", true, [0, 3, 7, 10, 14]),
        new("Dominant 11", "11", "11", false, [0, 4, 7, 10, 14, 17]),
        new("Minor 11", "m11", "11", true, [0, 3, 7, 10, 14, 17]),
        // The 13th chords leave out the 11th, as players do (it clashes with the third).
        new("Dominant 13", "13", "13", false, [0, 4, 7, 10, 14, 21]),
        new("Major 13", "maj13", "maj13", false, [0, 4, 7, 11, 14, 21]),
        new("Minor 13", "m13", "13", true, [0, 3, 7, 10, 14, 21]),
    ];

    /// <summary>The power chord (root and fifth): not in the Chord builder's list; the chord names and the piano roll's stamp know it.</summary>
    public static ChordQuality Power { get; } = new("Power", "5", "5", false, [0, 7]);

    /// <summary>The names an "added interval" setting lists: None, then b9 to 13.</summary>
    public static IReadOnlyList<string> AdditionNames { get; } = [NoAddition, .. Additions.Select(addition => addition.Name)];

    public static ChordQuality? Find(string? name) => All.FirstOrDefault(quality => quality.Name == name);

    /// <summary>The distance above the root of an added interval ("9" = 14), or null for <see cref="NoAddition"/> and unknown names.</summary>
    public static int? OffsetOf(string? addition)
    {
        int index = Array.FindIndex(Additions, entry => entry.Name == addition);
        return index < 0 ? null : Additions[index].Offset;
    }
}

/// <summary>How the tones of a chord are laid out in pitches. Guitar shape is a fretboard shape of the track's tuning, the others are exact pitch layouts.</summary>
public enum ChordVoicing
{
    GuitarShape,
    Close,
    Open,
    Drop2,
    Drop3,
}

/// <summary>
/// A chord to build: a root (pitch class 0-11), its kind, tones left out, one added interval, a slash bass (a pitch class, null = the
/// lowest chord tone), the inversion (0 = the root lowest, 1 = the next tone lowest ...), the voicing and the octave of the root (middle C is C4).
/// </summary>
public sealed record ChordSpec(int Root, ChordQuality Quality)
{
    public bool OmitRoot { get; init; }

    public bool OmitThird { get; init; }

    public bool OmitFifth { get; init; }

    /// <summary>One of <see cref="ChordQualities.AdditionNames"/>.</summary>
    public string Added { get; init; } = ChordQualities.NoAddition;

    public int? Bass { get; init; }

    public int Inversion { get; init; }

    public ChordVoicing Voicing { get; init; } = ChordVoicing.Close;

    public int RootOctave { get; init; } = 3;

    /// <summary>"" when the chord can be built, else the plain sentence that says what is wrong.</summary>
    public string Problem()
    {
        int toneCount = ChordTones.Offsets(this).Count;
        if (toneCount < 2)
        {
            return "A chord needs at least two notes: leave fewer tones out.";
        }

        return Inversion < toneCount ? "" : $"This chord has {toneCount} notes, so the inversion can be 0 to {toneCount - 1}.";
    }
}

/// <summary>The tones of a chord (root, kind, omitted tones, added interval).</summary>
public static class ChordTones
{
    private static readonly int[] ThirdOffsets = [3, 4];
    private static readonly int[] FifthOffsets = [6, 7, 8];

    /// <summary>
    /// The tones in semitones above the root, lowest first: the kind's tones plus the added interval (unless the chord has that note
    /// already), less the omitted root, third and fifth.
    /// </summary>
    public static IReadOnlyList<int> Offsets(ChordSpec spec)
    {
        var offsets = spec.Quality.Offsets.ToList();
        if (ChordQualities.OffsetOf(spec.Added) is { } added && !offsets.Any(offset => KeyNames.Modulo(offset - added, MusicLimits.SemitonesPerOctave) == 0))
        {
            offsets.Add(added);
        }

        offsets.RemoveAll(offset => (spec.OmitRoot && offset == 0) || (spec.OmitThird && ThirdOffsets.Contains(offset)) || (spec.OmitFifth && FifthOffsets.Contains(offset)));
        offsets.Sort();
        return offsets;
    }

    /// <summary>The pitch classes (0-11) of the tones, in the order of <see cref="Offsets"/>.</summary>
    public static IReadOnlyList<int> PitchClasses(ChordSpec spec) =>
        Offsets(spec).Select(offset => KeyNames.Modulo(spec.Root + offset, MusicLimits.SemitonesPerOctave)).ToList();
}
