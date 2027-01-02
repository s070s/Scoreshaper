using System.Globalization;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// A scale as the steps from each note to the next one, in semitones: "2 2 1 2 2 2 1" is the major scale. The last step leads back to the root, so the steps
/// add up to an octave.
/// </summary>
public static class ScaleSteps
{
    private const int LargestStep = MusicLimits.SemitonesPerOctave - 1;
    private static readonly char[] Separators = [' ', ',', '-', '\t'];

    /// <summary>The steps of the scale, "2 2 1 2 2 2 1".</summary>
    public static string Format(Scale scale)
    {
        var ends = scale.Intervals.Skip(1).Append(MusicLimits.SemitonesPerOctave);
        return string.Join(" ", scale.Intervals.Zip(ends, (from, to) => to - from));
    }

    /// <summary>The notes of the steps as a <see cref="Scale.Mask"/>, or 0 with the sentence that says what is wrong.</summary>
    public static (int Mask, string Problem) Parse(string text)
    {
        string[] words = text.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return (0, "Type the steps of the scale, such as 2 2 1 2 2 2 1.");
        }

        var steps = new List<int>();
        foreach (string word in words)
        {
            bool isStep = int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int step) && step is >= 1 and <= LargestStep;
            if (!isStep)
            {
                return (0, $"{word} is no step: type numbers from 1 to {LargestStep} with spaces between them.");
            }

            steps.Add(step);
        }

        int sum = steps.Sum();
        if (sum != MusicLimits.SemitonesPerOctave)
        {
            return (0, $"The steps add up to {sum}. They must add up to {MusicLimits.SemitonesPerOctave}, an octave.");
        }

        int note = 0;
        var notes = new List<int> { 0 };
        foreach (int step in steps.SkipLast(1))
        {
            note += step;
            notes.Add(note);
        }

        return (CustomScaleStore.MaskOf(notes), "");
    }
}
