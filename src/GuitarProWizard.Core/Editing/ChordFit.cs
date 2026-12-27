using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The chords that fit a key and scale: on every note of the scale, each common chord kind (triads and sevenths) whose notes are all in the scale, its root
/// named as <see cref="ScaleText"/> names the scale's note (a black-key root: the key's sharps or flats). Works for every scale, the custom ones too.
/// </summary>
public static class ChordFit
{
    private const int MinorThird = 3;
    private const int MajorThird = 4;

    private static readonly string[] FitQualities =
        ["Major", "Minor", "Diminished", "Augmented", "Dominant 7", "Major 7", "Minor 7", "Minor Major 7", "Half-diminished 7", "Diminished 7"];

    /// <summary>The chords that fit the scale, step by step from its root, triads before sevenths on each step.</summary>
    public static IReadOnlyList<ChordToken> For(ScaleChoice key)
    {
        var inScale = key.Scale.Intervals.Select(step => ClassOf(key.Root + step)).ToHashSet();
        var fits = new List<ChordToken>();
        foreach (var (step, rootName) in key.Scale.Intervals.Zip(RootNames(key)))
        {
            int root = ClassOf(key.Root + step);
            foreach (var quality in FitQualities.Select(ChordQualities.Find).OfType<ChordQuality>())
            {
                if (quality.Offsets.All(offset => inScale.Contains(ClassOf(root + offset))))
                {
                    fits.Add(new ChordToken(rootName, quality.Name));
                }
            }
        }

        return fits;
    }

    /// <summary>The chords that fit the scale a chord-list field names in a dialog's values (the song's key note stands for "Song key").</summary>
    public static IReadOnlyList<ChordToken> For(ToolField field, ToolValues values, int songRoot, string songScaleName = "Major") =>
        field.ChordScaleKeys is { } keys ? For(ScaleRemapTool.ReadChoice(values, keys.Scale, keys.Root, keys.Custom, songRoot, songScaleName)) : [];

    /// <summary>
    /// The name of the chord that sounds exactly these pitches (every chord kind of <see cref="ChordQualities"/>, each tone once or more, octaves ignored), or null when
    /// none does. The lowest note is tried as the root first; another root gives a slash chord with the lowest note as bass ("C6" before "Am7/C").
    /// </summary>
    public static string? NameOf(IReadOnlyCollection<int> pitches, bool useFlats)
    {
        if (pitches.Count == 0)
        {
            return null;
        }

        var sounding = pitches.Select(ClassOf).ToHashSet();
        int bass = ClassOf(pitches.Min());
        foreach (int root in new[] { bass }.Concat(sounding.Where(tone => tone != bass)))
        {
            var quality = ChordQualities.All.FirstOrDefault(kind => kind.Offsets.Select(offset => ClassOf(root + offset)).ToHashSet().SetEquals(sounding));
            if (quality is not null)
            {
                return ChordLabel.Name(new ChordSpec(root, quality) { Bass = bass }, useFlats);
            }
        }

        return null;
    }

    /// <summary>The root name of the chords on each note of the scale; a name the chord list cannot read (Cb, Fb, E#, B#) is B, E, F or C.</summary>
    private static IEnumerable<string> RootNames(ScaleChoice key)
    {
        var steps = key.Scale.Intervals;
        if (KeyNames.PitchClassName(ClassOf(key.Root), false).Contains('#'))
        {
            bool useFlats = UsesFlats(key);
            return steps.Select(step => KeyNames.PitchClassName(ClassOf(key.Root + step), useFlats));
        }

        return ScaleText.NoteNames(key).Zip(steps, (name, step) => ChordToken.NoteNames.Contains(name) ? name : KeyNames.PitchClassName(ClassOf(key.Root + step), false));
    }

    // A scale with a minor third and no major third is named like its relative major (D minor has B flat).
    internal static bool UsesFlats(ScaleChoice key)
    {
        bool isMinor = key.Scale.Intervals.Contains(MinorThird) && !key.Scale.Intervals.Contains(MajorThird);
        return KeyNames.UsualKey(isMinor ? key.Root + MinorThird : key.Root).Signature < 0;
    }

    private static int ClassOf(int pitch) => KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave);
}
