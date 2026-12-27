using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The line of a text tab's words that names a tuning or a capo the song does not have. It is only shown to the musician: nothing is set by itself, because
/// such a line can be written in many ways.
/// </summary>
internal static class TextTabSettingLine
{
    private const int MostCharacters = 60;

    private static readonly Regex TuningWord = new(@"\b(tuning|tuned)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CapoWord = new(@"\bcapo\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex NoCapoWords = new(@"\bno capo\b|\bcapo\s*:?\s*none\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // What may stand between the note names of a tuning: spaces, commas, dashes and octave numbers.
    private static readonly Regex BetweenNames = new(@"[\s,\-0-9]", RegexOptions.CultureInvariant);

    private static readonly string[] SharpNames = ["c", "c#", "d", "d#", "e", "f", "f#", "g", "g#", "a", "a#", "b"];
    private static readonly string[] FlatNames = ["c", "db", "d", "eb", "e", "f", "gb", "g", "ab", "a", "bb", "b"];

    /// <summary>The first such line, cut after 60 characters, or "". <paramref name="strings"/> are the open strings of the first track.</summary>
    /// <param name="hasOwnTuning">The letters in front of the strings gave the first track another tuning than the standard one.</param>
    public static string Find(IEnumerable<string> otherLines, IReadOnlyList<int> strings, bool hasOwnTuning)
    {
        string? found = otherLines.Select(line => line.Trim()).FirstOrDefault(line => IsLeftToSet(line, strings, hasOwnTuning));
        if (found is null)
        {
            return "";
        }

        return found.Length > MostCharacters ? found[..MostCharacters].TrimEnd() : found;
    }

    private static bool IsLeftToSet(string line, IReadOnlyList<int> strings, bool hasOwnTuning)
    {
        bool saysNoCapo = NoCapoWords.IsMatch(line);
        // A capo is never in the letters, so such a line is always named.
        if (CapoWord.IsMatch(line) && !saysNoCapo)
        {
            return true;
        }

        if (!TuningWord.IsMatch(line) || saysNoCapo || line.Contains("standard", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !hasOwnTuning && !NamesTheStrings(line, strings);
    }

    /// <summary>True when the line holds the note names of the strings in a row, from either end.</summary>
    private static bool NamesTheStrings(string line, IReadOnlyList<int> strings)
    {
        string letters = BetweenNames.Replace(line, "").ToLowerInvariant();
        var bothWays = new[] { strings.ToList(), strings.Reverse().ToList() };
        return bothWays.Any(pitches => letters.Contains(NamesOf(pitches, SharpNames), StringComparison.Ordinal)
            || letters.Contains(NamesOf(pitches, FlatNames), StringComparison.Ordinal));
    }

    private static string NamesOf(List<int> pitches, string[] names) => string.Concat(pitches.Select(pitch => names[pitch % names.Length]));
}
