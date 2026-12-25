using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>What a note is harmonized with: one note a diatonic interval away (a dyad), or the triad or seventh chord built on it.</summary>
public enum HarmonyKind
{
    Third,
    Fourth,
    Fifth,
    Sixth,
    Octave,
    Triad,
    Seventh,
}

/// <summary>The notes that harmonize a note in a scale, by scale steps (a third is two scale notes away).</summary>
public static class Harmonize
{
    private const int MinorThird = 3;
    private const int MajorThird = 4;
    private const int NotesOfACountedScale = 7;
    /// <summary>
    /// Twice the size in semitones each interval aims at, so distances stay whole numbers: a third is 3.5 (minor or major), a fourth 5, a fifth 7,
    /// a sixth 8.5 (minor or major).
    /// </summary>
    private static readonly Dictionary<HarmonyKind, int> TwiceSize = new()
    {
        [HarmonyKind.Third] = 7,
        [HarmonyKind.Fourth] = 10,
        [HarmonyKind.Fifth] = 14,
        [HarmonyKind.Sixth] = 17,
    };
    /// <summary>Scale steps to each note of a harmony, counted from the note itself (a third = 2 steps, a seventh chord = 3rd, 5th and 7th).</summary>
    private static readonly Dictionary<HarmonyKind, int[]> Steps = new()
    {
        [HarmonyKind.Third] = [2],
        [HarmonyKind.Fourth] = [3],
        [HarmonyKind.Fifth] = [4],
        [HarmonyKind.Sixth] = [5],
        [HarmonyKind.Triad] = [2, 4],
        [HarmonyKind.Seventh] = [2, 4, 6],
    };

    /// <summary>
    /// The pitches added to a note, lowest step first. A dyad goes above or below (<paramref name="above"/>); a chord is built above the note, which is its root.
    /// An octave is 12 semitones whatever the scale. A note outside the scale first moves to a scale note in the <paramref name="outside"/> direction
    /// (<see cref="DiatonicStep.Snap"/>), and the steps are counted from there. In a scale that does not have seven notes counted steps are often
    /// another interval (E to A in C major pentatonic is no third), so there the intervals go by their real size (<see cref="RealThird"/>,
    /// <see cref="NearestNote"/>). A scale of one note has no such note, so nothing is added.
    /// </summary>
    public static IReadOnlyList<int> Added(int pitch, ScaleChoice scale, HarmonyKind kind, bool above, OutsideDirection outside)
    {
        if (kind == HarmonyKind.Octave)
        {
            return [pitch + (above ? MusicLimits.SemitonesPerOctave : -MusicLimits.SemitonesPerOctave)];
        }

        int direction = above || kind is HarmonyKind.Triad or HarmonyKind.Seventh ? 1 : -1;
        bool stacksThirds = kind is HarmonyKind.Third or HarmonyKind.Triad or HarmonyKind.Seventh;
        if (scale.Scale.Intervals.Count == NotesOfACountedScale)
        {
            return Steps[kind].Select(steps => DiatonicStep.Step(pitch, scale, direction * steps, outside)).ToList();
        }

        int from = DiatonicStep.Snap(pitch, scale, outside);
        if (!stacksThirds)
        {
            return NearestNote(from, scale, direction, TwiceSize[kind]) is { } note ? [note] : [];
        }

        var thirds = new List<int>();
        foreach (int _ in Steps[kind])
        {
            if (RealThird(from, scale, direction) is not { } third)
            {
                break;
            }

            from = third;
            thirds.Add(third);
        }

        return thirds;
    }

    /// <summary>
    /// The third above (direction 1) or below (-1) a scale note: a minor or major third that is in the scale, the one two scale steps away
    /// when both are; when neither is, the scale note nearest to a third away (the wider one on a tie: a fourth before a second).
    /// </summary>
    private static int? RealThird(int from, ScaleChoice scale, int direction)
    {
        int stepped = DiatonicStep.Step(from, scale, 2 * direction, OutsideDirection.Up);
        int[] real = [.. new[] { MinorThird, MajorThird }.Select(size => from + (direction * size)).Where(pitch => scale.Scale.Contains(scale.Root, pitch))];
        if (real.Length > 0)
        {
            return real.OrderBy(pitch => Math.Abs(pitch - stepped)).ThenByDescending(pitch => Math.Abs(pitch - from)).First();
        }

        return NearestNote(from, scale, direction, TwiceSize[HarmonyKind.Third]);
    }

    /// <summary>
    /// The scale note above (direction 1) or below (-1) whose distance is nearest half of <paramref name="twiceSize"/>, the wider one on a tie; never
    /// the note itself or its octave, so null in a scale of one note.
    /// </summary>
    private static int? NearestNote(int from, ScaleChoice scale, int direction, int twiceSize) =>
        Enumerable.Range(1, MusicLimits.SemitonesPerOctave - 1)
            .Select(size => from + (direction * size))
            .Where(pitch => scale.Scale.Contains(scale.Root, pitch))
            .OrderBy(pitch => Math.Abs((2 * Math.Abs(pitch - from)) - twiceSize))
            .ThenByDescending(pitch => Math.Abs(pitch - from))
            .Select(pitch => (int?)pitch)
            .FirstOrDefault();
}
