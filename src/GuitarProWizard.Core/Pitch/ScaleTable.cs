using System.Diagnostics.CodeAnalysis;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// A scale as a set of pitch classes, written as semitones above its root. Mask bit n (0 to 11) is set when the note n
/// semitones above the root belongs to the scale, so one number holds any set of notes. Spelling (C# or Db) is not part
/// of a scale: it only knows which of the 12 pitch classes it holds.
/// </summary>
public sealed record Scale(string Name, int Mask)
{
    /// <summary>The scale notes in semitones above the root, ascending (0 to 11).</summary>
    public IReadOnlyList<int> Intervals { get; } = IntervalsOf(Mask);

    /// <summary>True when the MIDI pitch is a note of this scale on the given root (pitch class 0-11, 0 = C).</summary>
    public bool Contains(int root, int pitch)
    {
        int semitonesAboveRoot = KeyNames.Modulo(pitch - root, MusicLimits.SemitonesPerOctave);
        return (Mask & (1 << semitonesAboveRoot)) != 0;
    }

    private static int[] IntervalsOf(int mask) =>
        Enumerable.Range(0, MusicLimits.SemitonesPerOctave).Where(interval => (mask & (1 << interval)) != 0).ToArray();
}

/// <summary>
/// The built-in scales and the custom 12-note set, used by every tool that works "in a scale" (remap, diatonic
/// transpose, invert, harmonize, generators). Modes are listed as scales of their own, each from its own root.
/// </summary>
public static class ScaleTable
{
    public const string CustomName = "Custom";

    private const int AllTwelveNotes = (1 << MusicLimits.SemitonesPerOctave) - 1;

    /// <summary>The built-in scales, the major scale first, in the order a dialog lists them.</summary>
    public static IReadOnlyList<Scale> All { get; } =
    [
        Build("Major", 0, 2, 4, 5, 7, 9, 11),
        Build("Natural Minor", 0, 2, 3, 5, 7, 8, 10),
        Build("Dorian", 0, 2, 3, 5, 7, 9, 10),
        Build("Phrygian", 0, 1, 3, 5, 7, 8, 10),
        Build("Lydian", 0, 2, 4, 6, 7, 9, 11),
        Build("Mixolydian", 0, 2, 4, 5, 7, 9, 10),
        Build("Locrian", 0, 1, 3, 5, 6, 8, 10),
        Build("Harmonic Minor", 0, 2, 3, 5, 7, 8, 11),
        Build("Melodic Minor", 0, 2, 3, 5, 7, 9, 11),
        Build("Harmonic Major", 0, 2, 4, 5, 7, 8, 11),
        Build("Phrygian Dominant", 0, 1, 4, 5, 7, 8, 10),
        Build("Locrian Natural 6", 0, 1, 3, 5, 6, 9, 10),
        Build("Ionian Augmented", 0, 2, 4, 5, 8, 9, 11),
        Build("Dorian Sharp 4", 0, 2, 3, 6, 7, 9, 10),
        Build("Lydian Sharp 2", 0, 3, 4, 6, 7, 9, 11),
        Build("Altered Diminished", 0, 1, 3, 4, 6, 8, 9),
        Build("Lydian Dominant", 0, 2, 4, 6, 7, 9, 10),
        Build("Locrian Natural 2", 0, 2, 3, 5, 6, 8, 10),
        Build("Altered", 0, 1, 3, 4, 6, 8, 10),
        Build("Dorian Flat 2", 0, 1, 3, 5, 7, 9, 10),
        Build("Lydian Augmented", 0, 2, 4, 6, 8, 9, 11),
        Build("Mixolydian Flat 6", 0, 2, 4, 5, 7, 8, 10),
        Build("Double Harmonic", 0, 1, 4, 5, 7, 8, 11),
        Build("Hungarian Minor", 0, 2, 3, 6, 7, 8, 11),
        Build("Hungarian Major", 0, 3, 4, 6, 7, 9, 10),
        Build("Neapolitan Minor", 0, 1, 3, 5, 7, 8, 11),
        Build("Neapolitan Major", 0, 1, 3, 5, 7, 9, 11),
        Build("Major Pentatonic", 0, 2, 4, 7, 9),
        Build("Minor Pentatonic", 0, 3, 5, 7, 10),
        Build("Blues", 0, 3, 5, 6, 7, 10),
        Build("Major Blues", 0, 2, 3, 4, 7, 9),
        Build("Hirajoshi", 0, 2, 3, 7, 8),
        Build("In Sen", 0, 1, 5, 7, 10),
        Build("Egyptian", 0, 2, 5, 7, 10),
        Build("Whole Tone", 0, 2, 4, 6, 8, 10),
        Build("Augmented", 0, 3, 4, 7, 8, 11),
        Build("Diminished Whole-Half", 0, 2, 3, 5, 6, 8, 9, 11),
        Build("Diminished Half-Whole", 0, 1, 3, 4, 6, 7, 9, 10),
        Build("Bebop Dominant", 0, 2, 4, 5, 7, 9, 10, 11),
        Build("Bebop Major", 0, 2, 4, 5, 7, 8, 9, 11),
        Build("Bebop Dorian", 0, 2, 3, 4, 5, 7, 9, 10),
        Build("Chromatic", 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11),
    ];

    /// <summary>The built-in scale with this name (capitals ignored), or null.</summary>
    public static Scale? Find(string? name) =>
        All.FirstOrDefault(scale => string.Equals(scale.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The custom 12-note set for a mask (bit n = n semitones above the root). Any mask from 1 to 4095 is accepted;
    /// an empty mask or one with bits beyond the 12 notes is refused.
    /// </summary>
    public static bool TryCustom(int mask, [NotNullWhen(true)] out Scale? scale)
    {
        bool isValid = mask > 0 && mask <= AllTwelveNotes;
        scale = isValid ? new Scale(CustomName, mask) : null;
        return isValid;
    }

    private static Scale Build(string name, params int[] intervals) =>
        new(name, intervals.Aggregate(0, (mask, interval) => mask | (1 << interval)));
}
