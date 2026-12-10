using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>What happens to a note that is not in the source scale.</summary>
public enum OutOfScaleRule
{
    /// <summary>The note first moves to the nearest note of the source scale (a tie goes down), then is mapped like it.</summary>
    Nearest,

    /// <summary>The note keeps its pitch.</summary>
    Keep,
}

/// <summary>How a note of the source scale finds its note in the target scale.</summary>
public enum NoteMatch
{
    /// <summary>Step by step when both scales have the same number of notes, else the nearest note.</summary>
    Automatic,

    /// <summary>Degree by degree: the second note of the source scale becomes the second of the target, and so on.</summary>
    StepByStep,

    /// <summary>The note moves with the root, then to the nearest note of the target scale (a tie goes down).</summary>
    NearestNote,
}

/// <summary>
/// Maps a pitch from one scale to another, degree by degree (or to the nearest note, see <see cref="NoteMatch"/>): the first note of the source scale becomes the first of the target, the
/// second the second, and so on, in the same octave. When the scales have a different number of notes, a source degree maps to the
/// target degree at the same place along the scale (degree × target notes ÷ source notes, rounded down), so the order is kept and the
/// whole range is used: a 7-note scale to a 5-note one merges some degrees, a 5-note one to a 7-note one skips some. When the roots
/// differ, the target root nearest to the source root is used, so the notes stay in the same register. The result is a plain number:
/// keeping it inside 0-127 and playable is the caller's job.
/// </summary>
public static class ScaleRemap
{
    public static int Map(int pitch, ScaleChoice source, ScaleChoice target, OutOfScaleRule rule, NoteMatch match = NoteMatch.StepByStep)
    {
        bool isInScale = source.Scale.Contains(source.Root, pitch);
        if (!isInScale && rule == OutOfScaleRule.Keep)
        {
            return pitch;
        }

        int sourcePitch = isInScale ? pitch : NearestScaleNote(pitch, source);
        bool isSameSize = source.Scale.Intervals.Count == target.Scale.Intervals.Count;
        if (match == NoteMatch.NearestNote || (match == NoteMatch.Automatic && !isSameSize))
        {
            return NearestScaleNote(sourcePitch + RootShift(source.Root, target.Root), target);
        }

        int semitonesAboveRoot = KeyNames.Modulo(sourcePitch - source.Root, MusicLimits.SemitonesPerOctave);
        int sourceDegree = DegreeOf(source.Scale, semitonesAboveRoot);
        int targetDegree = sourceDegree * target.Scale.Intervals.Count / source.Scale.Intervals.Count;

        int octaveRoot = sourcePitch - semitonesAboveRoot;
        return octaveRoot + RootShift(source.Root, target.Root) + target.Scale.Intervals[targetDegree];
    }

    /// <summary>The closest note of the scale; when the note above and the note below are equally close, the one below.</summary>
    private static int NearestScaleNote(int pitch, ScaleChoice scale)
    {
        int below = DiatonicStep.Snap(pitch, scale, OutsideDirection.Down);
        int above = DiatonicStep.Snap(pitch, scale, OutsideDirection.Up);
        return pitch - below <= above - pitch ? below : above;
    }

    private static int DegreeOf(Scale scale, int semitonesAboveRoot)
    {
        for (int degree = 0; degree < scale.Intervals.Count; degree++)
        {
            if (scale.Intervals[degree] == semitonesAboveRoot)
            {
                return degree;
            }
        }

        throw new ArgumentException("The note is not in the scale.", nameof(scale));
    }

    /// <summary>Semitones from the source root to the nearest target root (-6 to 5).</summary>
    private static int RootShift(int sourceRoot, int targetRoot)
    {
        int halfOctave = MusicLimits.SemitonesPerOctave / 2;
        return KeyNames.Modulo(targetRoot - sourceRoot + halfOctave, MusicLimits.SemitonesPerOctave) - halfOctave;
    }
}
