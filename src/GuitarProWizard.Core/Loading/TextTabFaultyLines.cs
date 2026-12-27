using System.Text.RegularExpressions;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Finds a line that is clearly meant as a string of a tab but has a fault. Read as ordinary text it would leave the lines around it, which open as
/// another instrument (a bass, an octave or two too low), so it is refused with its line number.
/// </summary>
internal static class TextTabFaultyLines
{
    // Strings and rows of a usual instrument: so many faulty lines together are a tab too. Other sizes count only when every line has a string letter.
    private const int FewestLinesWithoutLetters = 4;
    private const int MostLinesWithoutLetters = 8;
    private const int MostFrontCharacters = 10;
    private const string TabSigns = "-0123456789xhpbr/\\~()| ";

    // A string letter before a colon or a bar line, a colon or a bar line alone, or a string letter directly before dashes.
    private static readonly Regex StringStart = new(@"^\s*(?:(?:[A-Ha-h][#b]?\s*)?[:|]|[A-Ha-h][#b]?(?=-))(?<rest>.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex StringLetter = new(@"^[A-Ha-h][#b]?", RegexOptions.CultureInvariant);
    private static readonly Regex TextInFront = new($@"^(?<front>[^|]{{1,{MostFrontCharacters}}}?)\s*(?<body>\|.*)$", RegexOptions.CultureInvariant);

    /// <summary>Throws the sentence that names the first faulty line; <paramref name="numbers"/> are the lines' numbers in the file.</summary>
    public static void Check(string[] lines, int[] numbers)
    {
        int next = 0;
        while (next < lines.Length)
        {
            int first = next;
            while (next < lines.Length && IsStringOfATab(lines, next))
            {
                next++;
            }

            if (next == first)
            {
                next++;
                continue;
            }

            CheckGroup(lines, numbers, first, next - first);
        }
    }

    /// <summary>A group with faulty lines is refused when it has good lines too, or is as long as a tab.</summary>
    private static void CheckGroup(string[] lines, int[] numbers, int first, int count)
    {
        var faulty = Enumerable.Range(first, count).Where(index => !TextTabReader.IsTabLine(lines[index])).ToList();
        bool hasGoodLines = faulty.Count < count;
        if (faulty.Count > 0 && (hasGoodLines || IsAsLongAsATab(lines[first..(first + count)])))
        {
            throw TextTabReader.Problem(numbers[faulty[0]], FaultOf(lines, faulty[0]));
        }
    }

    private static bool IsAsLongAsATab(string[] group) =>
        group.Length is >= FewestLinesWithoutLetters and <= MostLinesWithoutLetters
        || (group.Length is >= Tunings.MinimumStrings and <= Tunings.MostStrings && group.All(line => StringLetter.IsMatch(line.Trim())));

    private static bool IsStringOfATab(string[] lines, int index) =>
        TextTabReader.IsTabLine(lines[index]) || IsMostlyDashes(lines[index]) || HasTextInFront(lines, index);

    private static bool IsMostlyDashes(string line)
    {
        var match = StringStart.Match(line.TrimEnd());
        if (!match.Success)
        {
            return false;
        }

        string rest = match.Groups["rest"].Value;
        return rest.Contains('-') && rest.Count(sign => sign is '-' or '|') * 2 >= rest.Length;
    }

    /// <summary>A few words before the first bar line, where the rest is shaped like the tab line above or below.</summary>
    private static bool HasTextInFront(string[] lines, int index)
    {
        var match = TextInFront.Match(lines[index].Trim());
        if (!match.Success || TextTabReader.IsTabLine(lines[index]) || IsStringLetter(match.Groups["front"].Value))
        {
            return false;
        }

        string shape = TextTabReader.ShapeOf(match.Groups["body"].Value);
        return new[] { index - 1, index + 1 }.Any(beside => beside >= 0 && beside < lines.Length && TextTabReader.ShapeOfLine(lines[beside]) == shape);
    }

    private static bool IsStringLetter(string text) => StringLetter.Match(text).Value == text;

    private static string FaultOf(string[] lines, int index)
    {
        string line = lines[index].Trim();
        if (HasTextInFront(lines, index))
        {
            string front = TextInFront.Match(line).Groups["front"].Value;
            return $"the text \"{front}\" in front of its first bar line is not a string letter";
        }

        string afterLetter = StringLetter.Replace(line, "");
        char unknown = afterLetter.FirstOrDefault(sign => !TabSigns.Contains(sign));
        return unknown == '\0' ? "it has no bar line | behind its string letter" : $"the sign \"{unknown}\" is not known";
    }
}
