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
    /// (<see cref="DiatonicStep.Snap"/>), and the steps are counted from there.
    /// </summary>
    public static IReadOnlyList<int> Added(int pitch, ScaleChoice scale, HarmonyKind kind, bool above, OutsideDirection outside)
    {
        if (kind == HarmonyKind.Octave)
        {
            return [pitch + (above ? MusicLimits.SemitonesPerOctave : -MusicLimits.SemitonesPerOctave)];
        }

        int direction = above || kind is HarmonyKind.Triad or HarmonyKind.Seventh ? 1 : -1;
        return Steps[kind].Select(steps => DiatonicStep.Step(pitch, scale, direction * steps, outside)).ToList();
    }
}
