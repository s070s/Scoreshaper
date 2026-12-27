using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// Leaves out the notes a soft mains hum gives in the pauses: a note is left out only when it lies below the instrument's normal lowest
/// note and is far softer than the playing. So soft endings stay, and the low notes of a tuned-down guitar, which are as loud as the rest.
/// </summary>
public static class HumFilter
{
    /// <summary>A note whose loudest moment is more than this below the loudest of all notes was not played.</summary>
    public const double MostDecibelsBelowLoudest = 35;

    private const int WindowSamples = 1024; // 46 ms at 22,050 Hz, two waves of the lowest note searched
    private const int HopSamples = 256;

    // A note's first and last moments can still hold the note before or after it.
    private const int EdgeSamples = 1024;

    /// <summary>The notes without the hum, in the same order.</summary>
    public static IReadOnlyList<FoundNote> Apply(IReadOnlyList<FoundNote> notes, float[] samples, int sampleRate, AudioKind kind)
    {
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(samples);

        int? lowestNote = PitchRanges.LowestNote(kind);
        if (lowestNote is null || notes.Count == 0)
        {
            return notes;
        }

        double[] loudness = notes.Select(note => LoudestMoment(samples, sampleRate, note)).ToArray();
        double softest = loudness.Max() * Math.Pow(10, -MostDecibelsBelowLoudest / 20);
        return notes.Where((note, index) => note.Pitch >= lowestNote || loudness[index] >= softest).ToList();
    }

    // The highest root mean square of a short window inside the note; a note too short for that is measured at its middle.
    private static double LoudestMoment(float[] samples, int sampleRate, FoundNote note)
    {
        int first = (int)(note.StartSeconds * sampleRate) + EdgeSamples;
        int last = (int)(note.EndSeconds * sampleRate) - EdgeSamples - WindowSamples;
        if (last < first)
        {
            first = (int)((note.StartSeconds + note.EndSeconds) / 2 * sampleRate) - (WindowSamples / 2);
            last = first;
        }

        double loudest = 0;
        for (int start = first; start <= last; start += HopSamples)
        {
            loudest = Math.Max(loudest, RootMeanSquare(samples, start));
        }

        return loudest;
    }

    private static double RootMeanSquare(float[] samples, int start)
    {
        int from = Math.Clamp(start, 0, samples.Length);
        int to = Math.Clamp(start + WindowSamples, from, samples.Length);
        double sum = 0;
        for (int index = from; index < to; index++)
        {
            sum += (double)samples[index] * samples[index];
        }

        return to > from ? Math.Sqrt(sum / (to - from)) : 0;
    }
}
