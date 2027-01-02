using System.Globalization;
using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Library;

/// <summary>
/// How names meant for people are searched and put in order in the lists on screen: case and accents do not count. Never for
/// comparing paths or for the order a run works through.
/// </summary>
public static class ShownText
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    private const string PartWord = "part";

    /// <summary>Path by path, folder by folder, so the songs of one folder stay together; 2 stands before 10.</summary>
    public static IComparer<string> Order { get; } = Comparer<string>.Create(ComparePaths);

    public static bool Contains(string text, string search) => CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, search, Loose) >= 0;

    /// <summary>The typed text is the whole name. For a search only: whether two names of the program are equal is an exact comparison.</summary>
    public static bool IsSame(string text, string search) => CultureInfo.InvariantCulture.CompareInfo.Compare(text, search, Loose) == 0;

    /// <summary>
    /// The search of a row: the whole typed text in the name or in the part's text, or every word of it in the two together, where a
    /// number must be a whole number of the text. "part 3" is one condition of its own, so it never finds part 13 or a lone 3.
    /// </summary>
    public static bool Matches(string search, string name, string partText, int partNumber)
    {
        List<string> words = [.. search.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        string both = $"{name}\n{partText}";
        bool asksForAPart = false;
        for (int index = words.Count - 2; index >= 0; index--)
        {
            // An earlier turn may have taken the pair behind this word away.
            if (index + 1 >= words.Count || !words[index].Equals(PartWord, StringComparison.OrdinalIgnoreCase) || !IsNumber(words[index + 1]))
            {
                continue;
            }

            asksForAPart = true;
            string number = words[index + 1].TrimStart('0');
            bool isThatPart = number == partNumber.ToString(CultureInfo.InvariantCulture);
            bool isWritten = Regex.IsMatch(both, $@"(?<!\p{{L}}){PartWord}[ _]*{WholeNumber(number)}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!isThatPart && !isWritten)
            {
                return false;
            }

            words.RemoveRange(index, 2);
        }

        if (!asksForAPart && (Contains(name, search) || Contains(partText, search)))
        {
            return true;
        }

        return words.All(word => HasWord(both, word));
    }

    private static bool IsNumber(string word) => word.All(char.IsAsciiDigit);

    private static bool HasWord(string text, string word) => IsNumber(word)
        ? Regex.IsMatch(text, $@"(?<!\d){WholeNumber(word)}")
        : Contains(text, word);

    /// <summary>The pattern of the number itself, leading zeros aside, so 3 is not found in 13 or 30.</summary>
    private static string WholeNumber(string digits) => $@"(?=\d)0*{digits.TrimStart('0')}(?!\d)";

    private static int ComparePaths(string first, string second)
    {
        string[] firstNames = first.Split('\\', '/');
        string[] secondNames = second.Split('\\', '/');
        for (int index = 0; index < Math.Min(firstNames.Length, secondNames.Length); index++)
        {
            int order = CultureInfo.InvariantCulture.CompareInfo.Compare(firstNames[index], secondNames[index], Loose | CompareOptions.NumericOrdering);
            if (order != 0)
            {
                return order;
            }
        }

        // Names that count as equal ("01" and "1") still have one fixed order, so no two become one key.
        int depth = firstNames.Length.CompareTo(secondNames.Length);
        return depth != 0 ? depth : StringComparer.OrdinalIgnoreCase.Compare(first, second);
    }
}
