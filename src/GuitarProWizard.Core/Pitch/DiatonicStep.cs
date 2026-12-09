using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>Which way a note outside the scale moves to reach a scale note.</summary>
public enum OutsideDirection
{
    Up,
    Down,
}

/// <summary>A scale on a root note (pitch class 0-11, 0 = C), as a dialog offers it.</summary>
public readonly record struct ScaleChoice(Scale Scale, int Root);

/// <summary>
/// Moves MIDI pitches along the notes of a scale (a diatonic step is one scale note up or down, so its size in semitones
/// differs from note to note). The results are plain numbers: keeping them inside 0-127 and playable is the caller's job.
/// </summary>
public static class DiatonicStep
{
    private const int MajorScaleIndex = 0;

    /// <summary>
    /// The pitch moved by the given number of scale notes (positive = up, negative = down, 0 = stay). A pitch outside
    /// the scale first moves to the nearest scale note in the stated direction, then the steps are counted from there:
    /// C# in C major, Up, +1 gives E (C# to D, then one step); C#, Down, +1 gives D (C# to C, then one step).
    /// </summary>
    public static int Step(int pitch, ScaleChoice choice, int steps, OutsideDirection outside)
    {
        int result = Snap(pitch, choice, outside);
        int direction = Math.Sign(steps); // a step count of 0 runs no loop
        for (int remaining = Math.Abs(steps); remaining > 0; remaining--)
        {
            result = NextScaleNote(result, choice, direction);
        }

        return result;
    }

    /// <summary>The pitch itself when it is a scale note, else the nearest scale note above (Up) or below (Down).</summary>
    public static int Snap(int pitch, ScaleChoice choice, OutsideDirection outside)
    {
        if (choice.Scale.Contains(choice.Root, pitch))
        {
            return pitch;
        }

        return NextScaleNote(pitch, choice, outside == OutsideDirection.Up ? 1 : -1);
    }

    /// <summary>
    /// What a tool pre-selects: the major scale of the song's key (C/Am gives C major, the major key first). A tie
    /// between keys pre-selects the key the file's signature names, else the first tied key; a song without notes gives
    /// C major. It only fills the dialog: the user's own choice always wins.
    /// </summary>
    public static ScaleChoice DefaultFor(KeyResult found)
    {
        MusicalKey? key = found.Key ?? found.FileSignatureKey ?? found.Candidates.Cast<MusicalKey?>().FirstOrDefault();
        return new ScaleChoice(ScaleTable.All[MajorScaleIndex], key?.Class ?? 0);
    }

    /// <summary>The closest scale note above (direction 1) or below (direction -1) the pitch.</summary>
    private static int NextScaleNote(int pitch, ScaleChoice choice, int direction)
    {
        // Any scale with a note repeats every octave, so the next scale note is at most 12 semitones away.
        for (int moved = 1; moved <= MusicLimits.SemitonesPerOctave; moved++)
        {
            int candidate = pitch + (direction * moved);
            if (choice.Scale.Contains(choice.Root, candidate))
            {
                return candidate;
            }
        }

        throw new ArgumentException("The scale has no notes.", nameof(choice));
    }
}
