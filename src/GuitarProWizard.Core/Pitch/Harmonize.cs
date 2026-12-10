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
    /// <summary>Twice the size of a third halfway between minor and major (3.5 semitones), so distances stay whole numbers.</summary>
    private const int TwiceMiddleThird = 7;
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
    /// (<see cref="DiatonicStep.Snap"/>), and the steps are counted from there. In a scale of 5 or 6 notes two scale steps are often no
    /// third (E to A in C major pentatonic), so thirds, triads and seventh chords there use real thirds (<see cref="RealThird"/>).
    /// </summary>
    public static IReadOnlyList<int> Added(int pitch, ScaleChoice scale, HarmonyKind kind, bool above, OutsideDirection outside)
    {
        if (kind == HarmonyKind.Octave)
        {
            return [pitch + (above ? MusicLimits.SemitonesPerOctave : -MusicLimits.SemitonesPerOctave)];
        }

        int direction = above || kind is HarmonyKind.Triad or HarmonyKind.Seventh ? 1 : -1;
        bool stacksThirds = kind is HarmonyKind.Third or HarmonyKind.Triad or HarmonyKind.Seventh;
        if (stacksThirds && scale.Scale.Intervals.Count is 5 or 6)
        {
            var thirds = new List<int>();
            int from = DiatonicStep.Snap(pitch, scale, outside);
            foreach (int _ in Steps[kind])
            {
                from = RealThird(from, scale, direction);
                thirds.Add(from);
            }

            return thirds;
        }

        return Steps[kind].Select(steps => DiatonicStep.Step(pitch, scale, direction * steps, outside)).ToList();
    }

    /// <summary>
    /// The third above (direction 1) or below (-1) a scale note: a minor or major third that is in the scale, the one two scale steps away
    /// when both are; when neither is, the scale note nearest to a third away (the wider one on a tie: a fourth before a second).
    /// </summary>
    private static int RealThird(int from, ScaleChoice scale, int direction)
    {
        int stepped = DiatonicStep.Step(from, scale, 2 * direction, OutsideDirection.Up);
        int[] real = [.. new[] { MinorThird, MajorThird }.Select(size => from + (direction * size)).Where(pitch => scale.Scale.Contains(scale.Root, pitch))];
        if (real.Length > 0)
        {
            return real.OrderBy(pitch => Math.Abs(pitch - stepped)).ThenByDescending(pitch => Math.Abs(pitch - from)).First();
        }

        return Enumerable.Range(1, MusicLimits.SemitonesPerOctave - 1)
            .Select(size => from + (direction * size))
            .Where(pitch => scale.Scale.Contains(scale.Root, pitch))
            .OrderBy(pitch => Math.Abs((2 * Math.Abs(pitch - from)) - TwiceMiddleThird))
            .ThenByDescending(pitch => Math.Abs(pitch - from))
            .First();
    }
}
