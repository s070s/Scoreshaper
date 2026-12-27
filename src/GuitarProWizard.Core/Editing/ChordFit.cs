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
    private const int PerfectFifth = 7;

    private static readonly string[] AddedNinthKinds = ["Major", "Minor"];
    private static readonly string[] NoFifthKinds = ["Dominant 7", "Major 7", "Minor 7"];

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
    /// none does. The lowest note is tried as the root first; another root gives a slash chord with the lowest note as bass ("C6" before "Am7/C"). When no kind
    /// fits, the lowest note may be the root of a chord with an added ninth or without its fifth (see <see cref="SpecOf"/>).
    /// </summary>
    public static string? NameOf(IReadOnlyCollection<int> pitches, bool useFlats)
    {
        if (pitches.Count == 0)
        {
            return null;
        }

        var spec = SpecOf(pitches, ChordQualities.All);
        return spec is null ? null : ChordLabel.Name(spec, useFlats);
    }

    /// <summary>
    /// The chord of these pitches among the kinds, with the lowest note as <see cref="ChordSpec.Bass"/>; null when none fits. The order: the lowest note as the
    /// root of a kind; else each kind on every other note (the sixth chord after Minor 7, so the order of the notes never decides); else the lowest note as
    /// the root of Major or Minor with an added ninth, or of a seventh chord without its fifth.
    /// </summary>
    internal static ChordSpec? SpecOf(IReadOnlyCollection<int> pitches, IEnumerable<ChordQuality> kinds)
    {
        var sounding = pitches.Select(ClassOf).ToHashSet();
        int bass = ClassOf(pitches.Min());
        var list = kinds.ToList();
        var rooted = list.Select(kind => new ChordSpec(bass, kind) { Bass = bass });
        var others = sounding.Where(tone => tone != bass).ToList();
        var slashed = SixthLast(list).SelectMany(kind => others.Select(root => new ChordSpec(root, kind) { Bass = bass }));
        return rooted.Concat(slashed).Concat(AddedOrLeftOut(bass)).FirstOrDefault(spec => SoundsExactly(spec, sounding));
    }

    private static List<ChordQuality> SixthLast(List<ChordQuality> kinds)
    {
        var sixth = kinds.FirstOrDefault(kind => kind.Name == "6");
        if (sixth is null)
        {
            return kinds;
        }

        var ordered = kinds.Where(kind => kind != sixth).ToList();
        ordered.Insert(ordered.FindIndex(kind => kind.Name == "Minor 7") + 1, sixth);
        return ordered;
    }

    private static IEnumerable<ChordSpec> AddedOrLeftOut(int bass)
    {
        var added = AddedNinthKinds.Select(name => new ChordSpec(bass, ChordQualities.Find(name)!) { Added = "9", Bass = bass });
        var leftOut = NoFifthKinds.Select(name => new ChordSpec(bass, ChordQualities.Find(name)!) { OmitFifth = true, Bass = bass });
        return added.Concat(leftOut);
    }

    private static bool SoundsExactly(ChordSpec spec, HashSet<int> sounding)
    {
        var offsets = spec.Quality.Offsets.Where(offset => !spec.OmitFifth || offset != PerfectFifth);
        if (ChordQualities.OffsetOf(spec.Added) is { } added)
        {
            offsets = offsets.Append(added);
        }

        return offsets.Select(offset => ClassOf(spec.Root + offset)).ToHashSet().SetEquals(sounding);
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
