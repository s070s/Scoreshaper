using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A scale in words, for the Fretboard pane: its degrees ("1 b2 2 b3 3 4 b5 5 b6 6 b7 7") and the names of its notes on a root ("C D E F G A B"), and the Find box that
/// narrows the scale list. A scale of seven notes is read as seven letters one after the other, so Harmonic Minor is "1 2 b3 4 5 b6 7" and Lydian "1 2 3 #4 5 6 7";
/// any other scale uses the plain degree of each semitone (b2, b3, b5, b6, b7), with #4 and #5 where the scale has no 4th or 5th to say it is the next note up.
/// </summary>
public static class ScaleText
{
    private const int NotesOfALetterScale = 7;
    private const int LargestFlat = -2;
    private const int LargestSharp = 1;
    private const int Fourth = 5;
    private const int Fifth = 7;
    private const int Tritone = 6;
    private const int MinorSixth = 8;

    /// <summary>The semitones of the major scale: the degree 1 to 7 a seven-note scale's note is counted against.</summary>
    private static readonly int[] MajorSteps = [0, 2, 4, 5, 7, 9, 11];

    private static readonly string[] PlainDegrees = ["1", "b2", "2", "b3", "3", "4", "b5", "5", "b6", "6", "b7", "7"];

    /// <summary>The degree of each note of the scale, lowest first: "1", "b2", "2" ...</summary>
    public static IReadOnlyList<string> Degrees(Scale scale)
    {
        var steps = scale.Intervals;
        if (steps.Count == NotesOfALetterScale && LetterDegrees(steps) is { } letters)
        {
            return letters;
        }

        return [.. steps.Select(step => PlainDegree(step, scale.Mask))];
    }

    /// <summary>The degrees in one line, "1 b2 2 b3 3 4 b5 5 b6 6 b7 7".</summary>
    public static string DegreesText(Scale scale) => string.Join(" ", Degrees(scale));

    /// <summary>The names of the scale's notes on its root, lowest first; sharps or flats as the scale's key would have them (a black-key root has sharps, as the root list names it).</summary>
    public static IReadOnlyList<string> NoteNames(ScaleChoice choice)
    {
        bool isBlackRoot = KeyNames.PitchClassName(choice.Root, false).Contains('#');
        bool useFlats = !isBlackRoot && ChordFit.UsesFlats(choice);
        return [.. choice.Scale.Intervals.Select(step => KeyNames.PitchClassName(choice.Root + step, useFlats))];
    }

    /// <summary>The note names in one line, "C D E F G A B".</summary>
    public static string NotesText(ScaleChoice choice) => string.Join(" ", NoteNames(choice));

    /// <summary>The names that have the text in them (any case); an empty text keeps all, in their order.</summary>
    public static IReadOnlyList<string> Matching(IEnumerable<string> names, string text)
    {
        string wanted = text.Trim();
        return [.. names.Where(name => name.Contains(wanted, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>The seven degrees by letter (the third note is a kind of 3, the fifth a kind of 5), or null when a note would need more than two flats or one sharp.</summary>
    private static string[]? LetterDegrees(IReadOnlyList<int> steps)
    {
        var degrees = new string[NotesOfALetterScale];
        for (int index = 0; index < NotesOfALetterScale; index++)
        {
            int difference = steps[index] - MajorSteps[index];
            if (difference < LargestFlat || difference > LargestSharp)
            {
                return null;
            }

            string accidental = difference switch { -2 => "bb", -1 => "b", 1 => "#", _ => "" };
            degrees[index] = accidental + (index + 1);
        }

        return degrees;
    }

    private static string PlainDegree(int step, int mask)
    {
        bool hasFourth = (mask & (1 << Fourth)) != 0;
        bool hasFifth = (mask & (1 << Fifth)) != 0;
        return step switch
        {
            Tritone when !hasFourth && !hasFifth => "#4",
            MinorSixth when !hasFifth => "#5",
            _ => PlainDegrees[step],
        };
    }
}
