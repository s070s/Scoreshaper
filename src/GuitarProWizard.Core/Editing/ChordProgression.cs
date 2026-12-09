using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A typed chord progression read in a key and scale: Roman numerals such as "I-vi-IV-V" or "i VI III VII" (the numeral names the degree of the scale, a capital
/// letter a major chord and a small one a minor chord; a "b" or "#" in front moves the root a semitone) and chord names such as "Am7" or "F#m". Words are
/// separated by spaces, commas or bar lines; a text with no separator but dashes ("I-vi-IV-V") is split at the dashes. The scale must have seven notes, so that
/// the numerals I to VII have a degree each.
/// </summary>
public static class ChordProgression
{
    private const int DegreesNeeded = 7;
    private const char DashSeparator = '-';

    private static readonly char[] Separators = [' ', ',', '|', '\t'];

    /// <summary>The chords the text names in the key, in order, or null with the sentence that says what is wrong (the words that are no chord are listed).</summary>
    public static List<ChordSpec>? Parse(string typed, ScaleChoice key, out string problem)
    {
        if (key.Scale.Intervals.Count != DegreesNeeded)
        {
            problem = $"Roman numerals need a scale of seven notes: {key.Scale.Name} has {key.Scale.Intervals.Count}.";
            return null;
        }

        var words = Words(typed);
        if (words.Count == 0)
        {
            problem = "Type the chords of the progression, such as I-vi-IV-V.";
            return null;
        }

        var chords = new List<ChordSpec>();
        var unknown = new List<string>();
        foreach (string word in words)
        {
            var chord = BarChords.Parse(word, key.Root, key.Scale.Intervals);
            if (chord is null)
            {
                unknown.Add(word);
            }
            else
            {
                chords.Add(chord);
            }
        }

        problem = unknown.Count == 0 ? "" : $"Not a chord in {key.Scale.Name}: {string.Join(", ", unknown)}. Type Roman numerals such as I, vi, IV or V7, or chord names such as Am7.";
        return unknown.Count == 0 ? chords : null;
    }

    /// <summary>"" when every word of the text is a chord in a major key, else the sentence that names the first that is not (the scale is checked when the tool runs).</summary>
    public static string TypedProblem(string text) =>
        Words(text).Count == 0 ? "Type the chords of the progression, such as I-vi-IV-V." : BarChords.TypedProblem(string.Join(' ', Words(text)));

    private static List<string> Words(string typed)
    {
        var words = typed.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        bool isDashed = words.Length == 1 && words[0].Contains(DashSeparator);
        return [.. isDashed ? words[0].Split(DashSeparator, StringSplitOptions.RemoveEmptyEntries) : words];
    }
}
